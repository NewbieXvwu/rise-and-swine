using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FindClassifier;

internal enum FindKind { Transform, GameObject }

// What a Transform.Find starts from.
internal enum Anchor
{
	// The script's own transform (`transform`, `base.transform`, `gameObject.transform`).
	Self,
	// The result of another Transform.Find site (Inner).
	Chain,
	// The result of a GameObject.Find site.
	GlobalChain,
	// Anything else: a field, a local, a parameter, another object's transform.
	Other,
}

internal sealed class Site
{
	public string File { get; init; } = "";
	public int Line { get; init; }
	public int Column { get; init; }
	public int Position { get; init; }
	public string Type { get; init; } = "";
	public string Method { get; init; } = "";
	public FindKind Kind { get; init; }
	// The argument's constant value, or null when it is not a constant.
	public string? Argument { get; init; }
	public string ArgumentText { get; init; } = "";
	public Anchor Anchor { get; set; }
	public string Receiver { get; init; } = "";
	public Site? Inner { get; set; }
	public string Use { get; init; } = "";
	public bool EditorOnly { get; set; }
	public bool StaticContext { get; init; }
	// The type whose instances run the call, when it is a Unity component.
	public INamedTypeSymbol? Script { get; set; }
	// Why the containing type is not a usable component, when it is not.
	public string? NotComponent { get; set; }

	internal InvocationExpressionSyntax? Syntax { get; init; }
	// The script's own transform, or the Find call the receiver is the result of.
	internal bool OwnReceiver { get; init; }
	internal InvocationExpressionSyntax? InnerSyntax { get; init; }

	// The path from the anchor of the whole chain, or null when a link is not constant.
	public string? FullPath => Anchor == Anchor.Chain
		? Inner?.FullPath is { } inner && Argument != null ? inner + "/" + Argument : null
		: Argument;

	// The anchor of the first link of the chain.
	public Anchor RootAnchor => Anchor == Anchor.Chain && Inner != null ? Inner.RootAnchor : Anchor;
}

/// <summary>
/// The source side: every Transform.Find and GameObject.Find call in game
/// code, bound with Roslyn against the name checker's Unity stub, and the
/// facts about the rest of the code that decide whether a site can become a
/// serialized reference.
/// </summary>
internal sealed class Code
{
	public const string GameFolder = "Assets/Scripts/Game/";

	public List<Site> Sites { get; } = new();
	// Names code gives objects at run time: constants, and the constant
	// prefixes of names it builds (`"Slot" + i`, `string.Format("Step{0}", n)`).
	public HashSet<string> CreatedNames { get; } = new(StringComparer.Ordinal);
	public HashSet<string> CreatedPrefixes { get; } = new(StringComparer.Ordinal);
	// Component types code adds with AddComponent.
	public HashSet<INamedTypeSymbol> AddedAtRunTime { get; } = new(SymbolEqualityComparer.Default);
	// The script file GUID of each MonoBehaviour class Unity can bind (the
	// class named like its file).
	public Dictionary<INamedTypeSymbol, string> ScriptGuids { get; } = new(SymbolEqualityComparer.Default);

	private readonly CSharpCompilation _player;
	private readonly List<INamedTypeSymbol> _sourceTypes = new();

	private Code(CSharpCompilation player) => _player = player;

	public static Code Load(string root)
	{
		var scripts = Path.Combine(root, "Assets", "Scripts");
		var files = Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
			.Select(p => Relative(root, p))
			.Where(p => !p.Split('/').Contains("Editor"))
			.OrderBy(p => p, StringComparer.Ordinal)
			.ToList();
		var texts = files.ToDictionary(f => f, f => File.ReadAllText(Path.Combine(root, f)), StringComparer.Ordinal);
		var player = Compile(texts, Array.Empty<string>());
		var editor = Compile(texts, new[] { "UNITY_EDITOR" });
		var code = new Code(player);
		code.CollectTypes(root);
		var sites = new Dictionary<(string, int), Site>();
		foreach (var tree in player.SyntaxTrees.Where(t => t.FilePath.StartsWith(GameFolder, StringComparison.Ordinal)))
		{
			foreach (var site in FindSites(player, tree))
				sites[(site.File, site.Position)] = site;
		}
		foreach (var tree in editor.SyntaxTrees.Where(t => t.FilePath.StartsWith(GameFolder, StringComparison.Ordinal)))
		{
			foreach (var site in FindSites(editor, tree))
			{
				if (!sites.ContainsKey((site.File, site.Position)))
				{
					site.EditorOnly = true;
					// Everything else is answered from the player's view of the code.
					if (site.Script != null)
					{
						site.Script = player.GetTypeByMetadataName(MetadataName(site.Script));
						if (site.Script == null)
							site.NotComponent = "the type is only compiled in the Editor";
					}
					sites[(site.File, site.Position)] = site;
				}
			}
		}
		code.Sites.AddRange(sites.Values.OrderBy(s => s.File, StringComparer.Ordinal).ThenBy(s => s.Position));
		code.LinkChains();
		// Code that only the Editor compiles still runs in Play mode.
		code.CollectRunTimeFacts(player);
		code.CollectRunTimeFacts(editor);
		return code;
	}

	public SemanticModel Model(SyntaxTree tree) => _player.GetSemanticModel(tree);

	// The player compilation before and after replacing some files' text,
	// for the rewrite's check that it binds as before. The stub has no
	// SerializeField, which every rewritten field uses; both sides get one.
	public (CSharpCompilation Before, CSharpCompilation After) CompileWith(Dictionary<string, string> texts)
	{
		var before = _player;
		var options = (CSharpParseOptions)_player.SyntaxTrees.First().Options;
		if (before.GetTypeByMetadataName("UnityEngine.SerializeField") == null)
			before = before.AddSyntaxTrees(CSharpSyntaxTree.ParseText("namespace UnityEngine { public sealed class SerializeField : System.Attribute { } }", options, "<RewriteStub>"));
		var after = before;
		foreach (var (file, text) in texts)
		{
			var old = after.SyntaxTrees.First(t => t.FilePath == file);
			after = after.ReplaceSyntaxTree(old, CSharpSyntaxTree.ParseText(text, options, file));
		}
		return (before, after);
	}

	private static CSharpCompilation Compile(Dictionary<string, string> texts, string[] defines)
	{
		var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: defines);
		var trees = texts.Select(kv => CSharpSyntaxTree.ParseText(kv.Value, options, kv.Key)).ToList();
		trees.Add(CSharpSyntaxTree.ParseText(NameCheck.StyleUnityApi.Source, options, "<UnityStub>"));
		return CSharpCompilation.Create(
			"FindClassifier",
			trees,
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
	}

	private static string MetadataName(INamedTypeSymbol type)
	{
		var name = type.MetadataName;
		for (var outer = type.ContainingType; outer != null; outer = outer.ContainingType)
			name = outer.MetadataName + "+" + name;
		var ns = type.ContainingNamespace;
		return ns == null || ns.IsGlobalNamespace ? name : ns.ToDisplayString() + "." + name;
	}

	public static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

	private void CollectTypes(string root)
	{
		foreach (var tree in _player.SyntaxTrees)
		{
			if (tree.FilePath.StartsWith('<'))
				continue;
			var model = _player.GetSemanticModel(tree);
			var stem = Path.GetFileNameWithoutExtension(tree.FilePath);
			string? guid = null;
			foreach (var declaration in tree.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
			{
				if (model.GetDeclaredSymbol(declaration) is not INamedTypeSymbol type)
					continue;
				if (!_sourceTypes.Contains(type, SymbolEqualityComparer.Default))
					_sourceTypes.Add(type);
				// Unity binds a MonoBehaviour script to the top-level class named like its file.
				if (type.ContainingType == null && type.Name == stem && type.Arity == 0)
				{
					guid ??= MetaGuid(Path.Combine(root, tree.FilePath + ".meta"));
					if (guid != null)
						ScriptGuids[type] = guid;
				}
			}
		}
	}

	// A .meta file is a YAML mapping; its GUID is the top-level `guid` key.
	public static string? MetaGuid(string path)
	{
		if (!File.Exists(path))
			return null;
		foreach (var line in File.ReadLines(path))
		{
			if (line.StartsWith("guid:", StringComparison.Ordinal))
				return line["guid:".Length..].Trim();
		}
		return null;
	}

	private static IEnumerable<Site> FindSites(CSharpCompilation compilation, SyntaxTree tree)
	{
		var model = compilation.GetSemanticModel(tree);
		foreach (var invocation in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
		{
			if (Kind(model, invocation) is not { } kind)
				continue;
			var access = (MemberAccessExpressionSyntax)invocation.Expression;
			var argument = invocation.ArgumentList.Arguments[0].Expression;
			var constant = model.GetConstantValue(argument);
			var (type, method, isStatic) = Container(invocation);
			var typeSymbol = ContainingType(model, invocation);
			string? notComponent = null;
			if (typeSymbol == null)
				notComponent = "no containing type";
			else if (!IsComponent(typeSymbol, out var unknownBase))
				notComponent = unknownBase ? "its Unity base class is not known to the classifier" : "it is not a Unity component";
			yield return new Site
			{
				File = tree.FilePath,
				// The `Find` name: a chain's calls all start where its first one does.
				Line = access.Name.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
				Column = access.Name.GetLocation().GetLineSpan().StartLinePosition.Character + 1,
				Position = access.Name.SpanStart,
				Type = type,
				Method = method,
				Kind = kind,
				Argument = constant.HasValue && constant.Value is string s ? s : null,
				ArgumentText = argument.ToString(),
				Receiver = access.Expression.ToString(),
				Use = Use(invocation, kind),
				StaticContext = isStatic,
				Script = notComponent == null ? typeSymbol : null,
				NotComponent = notComponent,
				Syntax = invocation,
				OwnReceiver = IsOwn(model, access.Expression),
				InnerSyntax = InnerCall(access.Expression),
			};
		}
	}

	// Transform.Find(string) or the static GameObject.Find(string), bound
	// against the stub. A receiver whose type the stub does not know is
	// still a Transform when it is a `.transform` member or an error type
	// named Transform.
	private static FindKind? Kind(SemanticModel model, InvocationExpressionSyntax invocation)
	{
		if (invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Find" } access ||
			invocation.ArgumentList.Arguments.Count != 1)
			return null;
		var info = model.GetSymbolInfo(invocation);
		var symbol = info.Symbol as IMethodSymbol ?? (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] as IMethodSymbol : null);
		if (symbol != null)
		{
			var owner = symbol.ContainingType.ToDisplayString();
			if (owner is "UnityEngine.Transform")
				return FindKind.Transform;
			if (owner is "UnityEngine.GameObject" && symbol.IsStatic)
				return FindKind.GameObject;
			return null;
		}
		var receiverType = model.GetTypeInfo(access.Expression).Type;
		if (receiverType is { TypeKind: TypeKind.Error, Name: "Transform" or "RectTransform" })
			return FindKind.Transform;
		if (receiverType == null || receiverType.TypeKind == TypeKind.Error)
		{
			var name = access.Expression switch
			{
				IdentifierNameSyntax id => id.Identifier.ValueText,
				MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
				_ => "",
			};
			if (name == "transform")
				return FindKind.Transform;
		}
		return null;
	}

	private static (string Type, string Method, bool Static) Container(SyntaxNode node)
	{
		string method = "";
		var isStatic = false;
		for (var current = node.Parent; current != null; current = current.Parent)
		{
			switch (current)
			{
				case MethodDeclarationSyntax m when method.Length == 0:
					method = m.Identifier.ValueText;
					isStatic = m.Modifiers.Any(SyntaxKind.StaticKeyword);
					break;
				case ConstructorDeclarationSyntax c when method.Length == 0:
					method = ".ctor";
					isStatic = c.Modifiers.Any(SyntaxKind.StaticKeyword);
					break;
				case AccessorDeclarationSyntax a when method.Length == 0 && a.Parent?.Parent is BasePropertyDeclarationSyntax p:
					method = (p is PropertyDeclarationSyntax prop ? prop.Identifier.ValueText : "this[]") + "." + a.Keyword.ValueText;
					isStatic = p.Modifiers.Any(SyntaxKind.StaticKeyword);
					break;
				case PropertyDeclarationSyntax p when method.Length == 0:
					method = p.Identifier.ValueText;
					isStatic = p.Modifiers.Any(SyntaxKind.StaticKeyword);
					break;
				case FieldDeclarationSyntax f when method.Length == 0:
					method = string.Join(",", f.Declaration.Variables.Select(v => v.Identifier.ValueText));
					isStatic = f.Modifiers.Any(SyntaxKind.StaticKeyword);
					break;
				case TypeDeclarationSyntax t:
					var names = new List<string> { t.Identifier.ValueText };
					for (var outer = t.Parent as TypeDeclarationSyntax; outer != null; outer = outer.Parent as TypeDeclarationSyntax)
						names.Insert(0, outer.Identifier.ValueText);
					return (string.Join("+", names), method, isStatic);
			}
		}
		return ("", method, isStatic);
	}

	private static INamedTypeSymbol? ContainingType(SemanticModel model, SyntaxNode node)
	{
		var declaration = node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
		return declaration == null ? null : model.GetDeclaredSymbol(declaration);
	}

	public static bool IsComponent(INamedTypeSymbol type, out bool unknownBase)
	{
		unknownBase = false;
		for (var current = type; current != null; current = current.BaseType)
		{
			if (current.TypeKind == TypeKind.Error)
			{
				unknownBase = true;
				return false;
			}
			if (current.ToDisplayString() == "UnityEngine.Component")
				return true;
		}
		return false;
	}

	// What the caller does with the result, for the field type a migration
	// would use.
	private static string Use(InvocationExpressionSyntax invocation, FindKind kind)
	{
		SyntaxNode node = invocation;
		while (node.Parent is ParenthesizedExpressionSyntax)
			node = node.Parent;
		if (node.Parent is MemberAccessExpressionSyntax access && access.Expression == node)
		{
			var name = access.Name.Identifier.ValueText;
			if (name == "GetComponent" && access.Name is GenericNameSyntax generic && access.Parent is InvocationExpressionSyntax)
				return $"GetComponent<{generic.TypeArgumentList.Arguments}>";
			if (name is "gameObject" or "transform")
				return name == "gameObject" ? "GameObject" : "Transform";
			if (name == "Find")
				return "receiver of Find";
			return kind == FindKind.Transform ? $"Transform.{name}" : $"GameObject.{name}";
		}
		return kind == FindKind.Transform ? "Transform" : "GameObject";
	}

	// Anchors: what each Transform.Find starts from.
	private void LinkChains()
	{
		var byNode = Sites.Where(s => s.Syntax != null).ToDictionary(s => s.Syntax!, s => s);
		foreach (var site in Sites)
		{
			if (site.Kind == FindKind.GameObject)
				site.Anchor = Anchor.Other;
			else if (site.OwnReceiver && !site.StaticContext)
				site.Anchor = Anchor.Self;
			else if (site.InnerSyntax != null && byNode.TryGetValue(site.InnerSyntax, out var inner))
			{
				site.Inner = inner;
				site.Anchor = inner.Kind == FindKind.GameObject ? Anchor.GlobalChain : Anchor.Chain;
			}
			else
				site.Anchor = Anchor.Other;
		}
		// A chain on a GameObject.Find result is global all the way down.
		foreach (var site in Sites.Where(s => s.Anchor == Anchor.Chain && s.RootAnchor == Anchor.GlobalChain))
			site.Anchor = Anchor.GlobalChain;
	}

	// The script's own GameObject or Transform: `this`, `transform`,
	// `gameObject`, `base.transform`, `gameObject.transform`, ... bound to
	// Component's members, so a local the decompiler named `gameObject` is
	// not taken for it.
	public static bool IsOwn(SemanticModel model, ExpressionSyntax expression)
	{
		expression = Strip(expression);
		switch (expression)
		{
			case ThisExpressionSyntax or BaseExpressionSyntax:
				return true;
			case IdentifierNameSyntax { Identifier.ValueText: "transform" or "gameObject" } id:
				return IsComponentMember(model.GetSymbolInfo(id).Symbol);
			case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "transform" or "gameObject" } member:
				return IsOwn(model, member.Expression) &&
					(member.Expression is ThisExpressionSyntax or BaseExpressionSyntax ? IsComponentMember(model.GetSymbolInfo(member).Symbol) : true);
			default:
				return false;
		}
	}

	private static bool IsComponentMember(ISymbol? symbol) =>
		symbol is IPropertySymbol { Name: "transform" or "gameObject" } property &&
		property.ContainingType.ToDisplayString() is "UnityEngine.Component" or "UnityEngine.GameObject";

	// The Find call whose result the receiver is: `Find(..)`, `Find(..).transform`, `Find(..).gameObject.transform`.
	private static InvocationExpressionSyntax? InnerCall(ExpressionSyntax receiver)
	{
		receiver = Strip(receiver);
		while (receiver is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "transform" or "gameObject" } member)
			receiver = Strip(member.Expression);
		return receiver as InvocationExpressionSyntax;
	}

	private static ExpressionSyntax Strip(ExpressionSyntax expression)
	{
		while (expression is ParenthesizedExpressionSyntax p)
			expression = p.Expression;
		return expression;
	}

	public IEnumerable<INamedTypeSymbol> SelfAndSubtypes(INamedTypeSymbol type) =>
		_sourceTypes.Where(t => Derives(t, type));

	private static bool Derives(INamedTypeSymbol type, INamedTypeSymbol baseType)
	{
		for (var current = type; current != null; current = current.BaseType)
		{
			if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, baseType))
				return true;
		}
		return false;
	}

	// Names given to objects at run time, and component types added at run time.
	private void CollectRunTimeFacts(CSharpCompilation compilation)
	{
		foreach (var tree in compilation.SyntaxTrees.Where(t => !t.FilePath.StartsWith('<')))
		{
			var model = compilation.GetSemanticModel(tree);
			foreach (var node in tree.GetRoot().DescendantNodes())
			{
				switch (node)
				{
					case ObjectCreationExpressionSyntax creation when creation.ArgumentList?.Arguments.Count > 0 &&
						model.GetTypeInfo(creation).Type?.ToDisplayString() == "UnityEngine.GameObject":
						AddName(model, creation.ArgumentList.Arguments[0].Expression);
						break;
					case AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) && AssignsName(model, assignment.Left):
						AddName(model, assignment.Right);
						break;
					case InvocationExpressionSyntax invocation when AddedComponent(model, invocation) is { } added:
						if (_player.GetTypeByMetadataName(MetadataName(added)) is { } type)
							AddedAtRunTime.Add(type);
						break;
				}
			}
		}
	}

	// `x.name = ...` or `name = ...` on a Unity object.
	private static bool AssignsName(SemanticModel model, ExpressionSyntax left)
	{
		var name = left switch
		{
			MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
			IdentifierNameSyntax id => id.Identifier.ValueText,
			_ => "",
		};
		if (name != "name")
			return false;
		var symbol = model.GetSymbolInfo(left).Symbol;
		// Unbound (a Unity type the stub does not know) counts: it is most likely Object.name.
		return symbol == null || symbol.ContainingType?.ToDisplayString() == "UnityEngine.Object";
	}

	private void AddName(SemanticModel model, ExpressionSyntax value)
	{
		var constant = model.GetConstantValue(value);
		if (constant.HasValue)
		{
			if (constant.Value is string text)
				CreatedNames.Add(text);
			return;
		}
		if (Prefix(model, value) is { Length: > 0 } prefix)
			CreatedPrefixes.Add(prefix);
	}

	// The constant start of a built name.
	private static string? Prefix(SemanticModel model, ExpressionSyntax value)
	{
		value = Strip(value);
		switch (value)
		{
			case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
				var left = model.GetConstantValue(binary.Left);
				return left.HasValue && left.Value is string s ? s : Prefix(model, binary.Left);
			case InterpolatedStringExpressionSyntax interpolated:
				return interpolated.Contents.FirstOrDefault() is InterpolatedStringTextSyntax text ? text.TextToken.ValueText : null;
			case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Format" or "Concat" } } call
				when call.ArgumentList.Arguments.Count > 0:
				var first = model.GetConstantValue(call.ArgumentList.Arguments[0].Expression);
				if (first.HasValue && first.Value is string format)
				{
					var brace = format.IndexOf('{');
					return brace < 0 ? format : format[..brace];
				}
				return null;
		}
		return null;
	}

	private static INamedTypeSymbol? AddedComponent(SemanticModel model, InvocationExpressionSyntax invocation)
	{
		var name = invocation.Expression switch
		{
			MemberAccessExpressionSyntax m => m.Name,
			SimpleNameSyntax s => s,
			_ => null,
		};
		if (name?.Identifier.ValueText != "AddComponent")
			return null;
		if (name is GenericNameSyntax generic && generic.TypeArgumentList.Arguments.Count == 1)
			return model.GetTypeInfo(generic.TypeArgumentList.Arguments[0]).Type as INamedTypeSymbol;
		if (invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression is TypeOfExpressionSyntax typeOf)
			return model.GetTypeInfo(typeOf.Type).Type as INamedTypeSymbol;
		return null;
	}

	// What the containing type (all its parts and its base classes in game
	// code) does at run time that could move a lookup's target: re-parent,
	// rename or destroy an object that is neither its own nor one it has just
	// created, or change sibling order. Objects it creates are appended to
	// their parent, after the edit-time children, so Transform.Find still
	// returns the edit-time object; renaming or parenting them is harmless.
	public List<string> Mutations(INamedTypeSymbol type)
	{
		var found = new SortedSet<string>(StringComparer.Ordinal);
		for (var current = type; current != null && current.DeclaringSyntaxReferences.Any(r => !r.SyntaxTree.FilePath.StartsWith('<')); current = current.BaseType)
		{
			foreach (var reference in current.DeclaringSyntaxReferences)
			{
				var syntax = reference.GetSyntax();
				var model = _player.GetSemanticModel(syntax.SyntaxTree);
				foreach (var node in syntax.DescendantNodes())
				{
					switch (node)
					{
						case InvocationExpressionSyntax invocation:
							var (receiver, name) = invocation.Expression switch
							{
								MemberAccessExpressionSyntax m => (m.Expression, m.Name.Identifier.ValueText),
								IdentifierNameSyntax id => ((ExpressionSyntax?)null, id.Identifier.ValueText),
								_ => (null, ""),
							};
							var argument = invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression;
							if (name == "SetParent" && receiver != null && !Harmless(model, receiver))
								found.Add($"{current.Name} re-parents an object it did not create");
							else if (name is "SetSiblingIndex" or "SetAsFirstSibling" && receiver != null && !IsFresh(model, receiver))
								found.Add($"{current.Name} reorders siblings");
							else if (name is "Destroy" or "DestroyImmediate" && argument != null && !Harmless(model, argument) && !IsComponentValue(model, argument))
								found.Add($"{current.Name} destroys an object it did not create");
							break;
						case AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax left } assignment when assignment.IsKind(SyntaxKind.SimpleAssignmentExpression):
							var target = left.Name.Identifier.ValueText;
							if (target == "parent" && !Harmless(model, left.Expression))
								found.Add($"{current.Name} re-parents an object it did not create");
							else if (AssignsName(model, left) && !Harmless(model, left.Expression) && !model.GetConstantValue(assignment.Right).HasValue)
								found.Add($"{current.Name} renames an object it did not create");
							break;
					}
				}
			}
		}
		return found.ToList();
	}

	private static bool Harmless(SemanticModel model, ExpressionSyntax expression) => IsOwn(model, expression) || IsFresh(model, expression);

	// A component other than a Transform: destroying it leaves the hierarchy alone.
	private static bool IsComponentValue(SemanticModel model, ExpressionSyntax expression)
	{
		var type = model.GetTypeInfo(expression).Type as INamedTypeSymbol;
		if (type == null || type.TypeKind == TypeKind.Error)
			return false;
		var isComponent = false;
		for (var current = type; current != null; current = current.BaseType)
		{
			var name = current.ToDisplayString();
			if (name == "UnityEngine.Transform" || current.TypeKind == TypeKind.Error)
				return false;
			if (name == "UnityEngine.Component")
				isComponent = true;
		}
		return isComponent;
	}

	// An object the code has just created: an Instantiate or `new GameObject`
	// call, or a local only ever assigned one, seen through `.transform`,
	// `.gameObject` and GetComponent.
	private static bool IsFresh(SemanticModel model, ExpressionSyntax expression, int depth = 0)
	{
		if (depth > 8)
			return false;
		expression = Strip(expression);
		switch (expression)
		{
			case CastExpressionSyntax cast:
				return IsFresh(model, cast.Expression, depth + 1);
			case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AsExpression):
				return IsFresh(model, binary.Left, depth + 1);
			case ConditionalExpressionSyntax conditional:
				return IsFresh(model, conditional.WhenTrue, depth + 1) && IsFresh(model, conditional.WhenFalse, depth + 1);
			case ObjectCreationExpressionSyntax creation:
				return model.GetTypeInfo(creation).Type?.ToDisplayString() == "UnityEngine.GameObject";
			case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "transform" or "gameObject" } member:
				return IsFresh(model, member.Expression, depth + 1);
			case InvocationExpressionSyntax invocation:
				var name = invocation.Expression switch
				{
					MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
					SimpleNameSyntax n => n.Identifier.ValueText,
					_ => "",
				};
				if (name == "Instantiate")
					return true;
				return name == "GetComponent" && invocation.Expression is MemberAccessExpressionSyntax owner && IsFresh(model, owner.Expression, depth + 1);
			case IdentifierNameSyntax id when model.GetSymbolInfo(id).Symbol is ILocalSymbol local:
				var method = id.Ancestors().FirstOrDefault(a => a is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or LocalFunctionStatementSyntax);
				if (method == null)
					return false;
				var values = new List<ExpressionSyntax>();
				foreach (var node in method.DescendantNodes())
				{
					if (node is VariableDeclaratorSyntax declarator && SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(declarator), local))
					{
						if (declarator.Initializer == null)
							continue;
						values.Add(declarator.Initializer.Value);
					}
					else if (node is AssignmentExpressionSyntax assignment && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(assignment.Left).Symbol, local))
						values.Add(assignment.Right);
					else if (node is ArgumentSyntax { RefKindKeyword.RawKind: not 0 } byRef && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(byRef.Expression).Symbol, local))
						return false;
				}
				return values.Count > 0 && values.All(v => IsFresh(model, v, depth + 1));
			default:
				return false;
		}
	}
}
