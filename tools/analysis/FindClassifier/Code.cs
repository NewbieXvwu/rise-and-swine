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

internal enum Change { Reparent, DetachChildren, Rename, Destroy, Reorder, Deactivate }

// A change to the hierarchy: the type whose code makes it, what it does,
// and the game component the changed object carries (null when it can be
// any object), or, with Child, the component its parent carries. Own: the
// object is the one the script itself is on. NewName: a rename's constant
// value, null when it is not constant. Fresh: the object is one the code
// has just created, which can be anywhere once it is parented.
internal sealed record Mutation(INamedTypeSymbol? Type, string TypeName, Change Change, INamedTypeSymbol? Carrier, bool Child, Origin Origin, bool Own, string? NewName, string Where, bool Fresh = false)
{
	public bool Equals(Mutation? other) => other != null && Where == other.Where && Change == other.Change;
	public override int GetHashCode() => HashCode.Combine(Where, Change);

	public string Describe()
	{
		var what = Own ? "its own object"
			: Fresh ? "an object it has just created"
			: Carrier != null ? (Child ? $"a child of an object with {Carrier.Name}" : $"an object with {Carrier.Name}")
			: Origin.Reach == Reach.Outside ? "an object of any type from anywhere"
			: $"an object of any type in a prefab or scene with {string.Join(" or ", Origin.Anchors.Select(a => a[(a.LastIndexOf('.') + 1)..]).OrderBy(a => a, StringComparer.Ordinal))}";
		var verb = Change switch
		{
			Change.Reparent => "re-parents",
			Change.DetachChildren => "detaches the children of",
			Change.Rename => NewName != null ? $"renames (to `{NewName}`)" : "renames",
			Change.Destroy => "destroys",
			Change.Reorder => "reorders",
			_ => "deactivates",
		};
		return $"{TypeName} {verb} {what}";
	}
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
	// AddComponent calls whose type is only known at run time (ObjectDeserializer
	// did this until I3 step (d) deleted it).
	public SortedSet<string> AddedByRunTimeType { get; } = new(StringComparer.Ordinal);
	// Fields and properties set through reflection (FieldInfo/PropertyInfo.SetValue):
	// such a field can hold any object, whatever a prefab or scene put in it.
	public SortedSet<string> SetByReflection { get; } = new(StringComparer.Ordinal);
	// Every change run-time code makes to the hierarchy (CollectMutations).
	public List<Mutation> Mutations { get; } = new();
	// The script file GUID of each MonoBehaviour class Unity can bind (the
	// class named like its file).
	public Dictionary<INamedTypeSymbol, string> ScriptGuids { get; } = new(SymbolEqualityComparer.Default);

	private readonly CSharpCompilation _player;
	private readonly CSharpCompilation _editor;
	// The source types of both compilations (a type only the Editor compiles,
	// such as test support, still runs in Play mode).
	private readonly List<INamedTypeSymbol> _sourceTypes = new();

	private Code(CSharpCompilation player, CSharpCompilation editor) => (_player, _editor) = (player, editor);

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
		var code = new Code(player, editor);
		code.CollectTypes(root, player);
		code.CollectTypes(root, editor);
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
		var origins = new Origins(new[] { player, editor });
		code.CollectMutations(player, origins);
		code.CollectMutations(editor, origins);
		return code;
	}

	private static CSharpCompilation Compile(Dictionary<string, string> texts, string[] defines)
	{
		var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: defines);
		var trees = texts.Select(kv => CSharpSyntaxTree.ParseText(kv.Value, options, kv.Key)).ToList();
		trees.Add(CSharpSyntaxTree.ParseText(NameCheck.StyleUnityApi.Source, options, "<UnityStub>"));
		// UI Toolkit elements and render graph textures have a `name` too; it is
		// not an object's name. UI Toolkit font assets are assets, not objects.
		trees.Add(CSharpSyntaxTree.ParseText(
			"namespace UnityEngine.UIElements { public class VisualElement { public string name { get; set; } } public class TextElement : VisualElement { } public class Label : TextElement { } }"
			+ " namespace UnityEngine.Rendering.RenderGraphModule { public struct TextureDesc { public string name; } }"
			+ " namespace UnityEngine.TextCore.Text { public class FontAsset : UnityEngine.ScriptableObject { } }",
			options, "<PackageStub>"));
		return CSharpCompilation.Create(
			"FindClassifier",
			trees,
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
	}

	internal static string MetadataName(INamedTypeSymbol type)
	{
		var name = type.MetadataName;
		for (var outer = type.ContainingType; outer != null; outer = outer.ContainingType)
			name = outer.MetadataName + "+" + name;
		var ns = type.ContainingNamespace;
		return ns == null || ns.IsGlobalNamespace ? name : ns.ToDisplayString() + "." + name;
	}

	public static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

	private void CollectTypes(string root, CSharpCompilation compilation)
	{
		foreach (var tree in compilation.SyntaxTrees)
		{
			if (tree.FilePath.StartsWith('<'))
				continue;
			var model = compilation.GetSemanticModel(tree);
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

	internal static INamedTypeSymbol? ContainingType(SemanticModel model, SyntaxNode node)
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

	internal static ExpressionSyntax Strip(ExpressionSyntax expression)
	{
		while (expression is ParenthesizedExpressionSyntax p)
			expression = p.Expression;
		return expression;
	}

	public IEnumerable<INamedTypeSymbol> SelfAndSubtypes(INamedTypeSymbol type) =>
		_sourceTypes.Where(t => Derives(t, type));

	// The type as the player and as the Editor compile it.
	public IEnumerable<INamedTypeSymbol> Equivalents(INamedTypeSymbol type) => Equivalents(MetadataName(type));

	public IEnumerable<INamedTypeSymbol> Equivalents(string name)
	{
		foreach (var compilation in new[] { _player, _editor })
		{
			if (compilation.GetTypeByMetadataName(name) is { } found)
				yield return found;
		}
	}

	public static bool Derives(INamedTypeSymbol type, INamedTypeSymbol baseType)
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
					case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "SetValue" } } reflection
						when model.GetSymbolInfo(reflection).Symbol?.ContainingType?.ToDisplayString() is "System.Reflection.FieldInfo" or "System.Reflection.PropertyInfo":
						var at = reflection.GetLocation().GetLineSpan().StartLinePosition;
						SetByReflection.Add($"{tree.FilePath}:{at.Line + 1}:{at.Character + 1}");
						break;
					case InvocationExpressionSyntax invocation when IsAddComponent(invocation):
						switch (AddedComponent(model, invocation))
						{
							case INamedTypeSymbol { TypeKind: not TypeKind.Error } added:
								AddedAtRunTime.UnionWith(Equivalents(added));
								break;
							// A type the stub does not know is an engine or package type, not a game script.
							case INamedTypeSymbol { TypeKind: TypeKind.Error }:
								break;
							// `AddComponent<T>()` in a generic method: any game type T's constraints allow.
							case ITypeParameterSymbol parameter when parameter.ConstraintTypes.OfType<INamedTypeSymbol>().ToList() is { Count: > 0 } bounds &&
								bounds.Any(b => b.TypeKind != TypeKind.Error && b.ToDisplayString() is not ("UnityEngine.Component" or "UnityEngine.Behaviour" or "UnityEngine.MonoBehaviour" or "UnityEngine.Object")):
								AddedAtRunTime.UnionWith(_sourceTypes.Where(t => bounds.All(b => Derives(t, b))));
								break;
							default:
								var start = invocation.GetLocation().GetLineSpan().StartLinePosition;
								AddedByRunTimeType.Add($"{tree.FilePath}:{start.Line + 1}:{start.Character + 1}");
								break;
						}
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

	private static bool IsAddComponent(InvocationExpressionSyntax invocation) =>
		invocation.Expression switch
		{
			MemberAccessExpressionSyntax m => m.Name,
			SimpleNameSyntax s => s,
			_ => null,
		} is { Identifier.ValueText: "AddComponent" };

	private static ITypeSymbol? AddedComponent(SemanticModel model, InvocationExpressionSyntax invocation)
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
			return model.GetTypeInfo(generic.TypeArgumentList.Arguments[0]).Type;
		if (invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression is TypeOfExpressionSyntax typeOf)
			return model.GetTypeInfo(typeOf.Type).Type;
		return null;
	}

	// Every change to the hierarchy in run-time code, in every type (not just
	// the type of a Find site: a script elsewhere in the prefab, a level
	// loader or a menu can move a lookup's target too). Each change is
	// bounded by what it can reach: an object that carries a component of a
	// game type (the script's own object, a typed field, a GetComponent<T>
	// result) can only be an object that has that script in some prefab or
	// scene; anything else (a Transform, a GameObject, a parameter, a loop
	// over children) is unbounded. Objects the code has just created are
	// appended to their parent after the edit-time children, so moving,
	// destroying or deactivating them never changes what a lookup of an
	// edit-time target returns; they are skipped. Moving one before its
	// siblings can put it ahead of an edit-time namesake for Transform.Find,
	// and giving it a name not known until run time can make it the object
	// GameObject.Find returns, so those two changes are kept, unbounded: once
	// parented, a new object can be anywhere.
	private void CollectMutations(CSharpCompilation compilation, Origins origins)
	{
		foreach (var tree in compilation.SyntaxTrees.Where(t => !t.FilePath.StartsWith('<')))
		{
			var model = compilation.GetSemanticModel(tree);
			foreach (var node in tree.GetRoot().DescendantNodes())
			{
				ExpressionSyntax? subject = null;
				Change change;
				string? newName = null;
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
						switch (name)
						{
							case "SetParent" when receiver != null && IsUnityMember(model, invocation, "UnityEngine.Transform"):
								(subject, change) = (receiver, Change.Reparent);
								break;
							case "DetachChildren" when receiver != null && IsUnityMember(model, invocation, "UnityEngine.Transform"):
								(subject, change) = (receiver, Change.DetachChildren);
								break;
							case "SetSiblingIndex" or "SetAsFirstSibling" or "SetAsLastSibling" when receiver != null && IsUnityMember(model, invocation, "UnityEngine.Transform"):
								(subject, change) = (receiver, Change.Reorder);
								break;
							case "SetActive" when receiver != null && IsUnityMember(model, invocation, "UnityEngine.GameObject") &&
								!(argument != null && model.GetConstantValue(argument) is { HasValue: true, Value: true }):
								(subject, change) = (receiver, Change.Deactivate);
								break;
							case "Destroy" or "DestroyImmediate" or "DestroyObject" when argument != null && IsUnityMember(model, invocation, "UnityEngine.Object") &&
								!IsComponentValue(model, argument):
								(subject, change) = (argument, Change.Destroy);
								break;
							default:
								continue;
						}
						break;
					// `new X { name = ... }` names the object it creates.
					case AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) && assignment.Parent is not InitializerExpressionSyntax:
						if (assignment.Left is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "parent" } parent &&
							IsUnityMember(model, parent, "UnityEngine.Transform"))
						{
							(subject, change) = (parent.Expression, Change.Reparent);
						}
						else if (AssignsName(model, assignment.Left))
						{
							// `name = ...` inside a component renames its own object.
							subject = assignment.Left is MemberAccessExpressionSyntax member ? member.Expression : SyntaxFactory.ThisExpression();
							change = Change.Rename;
							var value = model.GetConstantValue(assignment.Right);
							newName = value.HasValue ? value.Value as string ?? "" : null;
						}
						else
							continue;
						break;
					default:
						continue;
				}
				var container = ContainingType(model, node) is { } declared ? _player.GetTypeByMetadataName(MetadataName(declared)) ?? declared : null;
				var own = subject is ThisExpressionSyntax || IsOwn(model, subject);
				var origin = own
					? (container != null && IsComponent(container, out _) ? Origin.In(MetadataName(container)) : Origin.Outside)
					: origins.Of(model, subject);
				var (hierarchy, carrier, child) = own
					? (true, container != null && IsComponent(container, out _) ? container : null, false)
					: Carrier(model, subject, container);
				if (!hierarchy)
					continue;
				var fresh = origin.Reach == Reach.Fresh;
				if (fresh)
				{
					if (!(change == Change.Reorder || change == Change.Rename && newName == null))
						continue;
					(origin, carrier, child) = (Origin.Outside, null, false);
				}
				var start = node.GetLocation().GetLineSpan().StartLinePosition;
				var mutation = new Mutation(container, container?.Name ?? Path.GetFileNameWithoutExtension(tree.FilePath), change, carrier, child, origin, own, newName, $"{tree.FilePath}:{start.Line + 1}:{start.Character + 1}", fresh);
				if (!Mutations.Contains(mutation))
					Mutations.Add(mutation);
			}
		}
	}

	// A Unity member, or a member the stub does not know (most likely Unity's);
	// not a game method of the same name.
	private static bool IsUnityMember(SemanticModel model, SyntaxNode node, string owner)
	{
		var symbol = model.GetSymbolInfo(node).Symbol;
		if (symbol == null)
			return model.GetSymbolInfo(node).CandidateSymbols.All(c => c.ContainingType?.ContainingNamespace?.ToDisplayString() == "UnityEngine");
		for (var type = symbol.ContainingType; type != null; type = type.BaseType)
		{
			if (type.ToDisplayString() == owner)
				return true;
		}
		return symbol.ContainingType?.ContainingNamespace?.ToDisplayString() == "UnityEngine" && owner == "UnityEngine.Object";
	}

	// What the changed object can be: whether it is in the hierarchy at all
	// (not a mesh, a texture or a material), and the game component it
	// carries, or with Child the one its parent carries: its static type,
	// seen through `.transform` and `.gameObject`, a child of the script's
	// own object (`transform.GetChild(i)`, a foreach over `transform`). The
	// carrier is null when the object can be any object (a Transform, a
	// GameObject, a parameter).
	private (bool Hierarchy, INamedTypeSymbol? Carrier, bool Child) Carrier(SemanticModel model, ExpressionSyntax expression, INamedTypeSymbol? container, int depth = 0)
	{
		(bool, INamedTypeSymbol?, bool) any = (true, null, false);
		if (depth > 8)
			return any;
		expression = Strip(expression);
		while (expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "transform" or "gameObject" } member)
			expression = Strip(member.Expression);
		if (IsOwn(model, expression))
			return container != null && IsComponent(container, out _) ? (true, container, false) : any;
		// A child of an object with a known component.
		if (expression is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetChild" } getChild })
			return Carrier(model, getChild.Expression, container, depth + 1) is (true, { } parent, false) ? (true, parent, true) : any;
		if (expression is IdentifierNameSyntax id && model.GetSymbolInfo(id).Symbol is ILocalSymbol local)
		{
			var declaration = local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
			// `foreach (Transform child in x.transform)`: a child of x. Over a
			// collection, the element type below bounds it.
			if (declaration is ForEachStatementSyntax loop)
			{
				if (model.GetTypeInfo(loop.Expression).Type?.ToDisplayString() is "UnityEngine.Transform" or null)
					return Carrier(model, loop.Expression, container, depth + 1) is (true, { } parent, false) ? (true, parent, true) : any;
			}
			// A local whose every value has the same bound.
			else if (LocalValues(model, id, local) is { Count: > 0 } values)
			{
				var bounds = values.Select(v => Carrier(model, v, container, depth + 1)).Distinct().ToList();
				if (bounds.Count == 1 && bounds[0].Carrier != null)
					return bounds[0];
			}
		}
		var type = model.GetTypeInfo(expression).Type as INamedTypeSymbol;
		// A member the stub does not know of a package's asset (a TextMeshPro
		// font asset's material): an asset holds assets, not scene objects.
		if (type?.TypeKind is null or TypeKind.Error && expression is MemberAccessExpressionSyntax access && model.GetSymbolInfo(access).Symbol == null &&
			model.GetTypeInfo(access.Expression).Type is INamedTypeSymbol { TypeKind: TypeKind.Class } owner &&
			owner.DeclaringSyntaxReferences.All(r => r.SyntaxTree.FilePath.StartsWith('<')) && IsUnityObject(owner) && !IsHierarchyType(owner))
			return (false, null, false);
		if (type == null || type.TypeKind == TypeKind.Error)
			return any;
		if (!IsHierarchyType(type))
			return (false, null, false);
		if (type.TypeKind != TypeKind.Class || type.DeclaringSyntaxReferences.All(r => r.SyntaxTree.FilePath.StartsWith('<')) || !IsComponent(type, out _))
			return any;
		return (true, type, false);
	}

	// Every value a local is given in its method; null when it is passed by reference.
	internal static List<ExpressionSyntax>? LocalValues(SemanticModel model, SyntaxNode use, ISymbol local)
	{
		// `out var x`, `is T x`, foreach and catch variables get values no assignment shows.
		if (local.DeclaringSyntaxReferences.Any(r => r.GetSyntax() is not VariableDeclaratorSyntax and not ParameterSyntax))
			return null;
		var method = use.Ancestors().FirstOrDefault(a => a is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or LocalFunctionStatementSyntax);
		if (method == null)
			return null;
		var values = new List<ExpressionSyntax>();
		foreach (var node in method.DescendantNodes())
		{
			if (node is VariableDeclaratorSyntax declarator && SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(declarator), local))
			{
				if (declarator.Initializer != null)
					values.Add(declarator.Initializer.Value);
			}
			else if (node is AssignmentExpressionSyntax assignment && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(assignment.Left).Symbol, local))
			{
				if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
					return null;
				values.Add(assignment.Right);
			}
			else if (node is ArgumentSyntax { RefKindKeyword.RawKind: not 0 } byRef && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(byRef.Expression).Symbol, local))
				return null;
		}
		return values;
	}

	// A GameObject, a component, or a type that may be one (UnityEngine.Object,
	// an interface, object); not an asset such as a Mesh or a Texture.
	private static bool IsHierarchyType(INamedTypeSymbol type)
	{
		if (type.TypeKind == TypeKind.Interface || type.SpecialType == SpecialType.System_Object)
			return true;
		var isUnityObject = false;
		for (var current = type; current != null; current = current.BaseType)
		{
			var name = current.ToDisplayString();
			if (current.TypeKind == TypeKind.Error || name is "UnityEngine.GameObject" or "UnityEngine.Component")
				return true;
			if (name == "UnityEngine.Object")
				isUnityObject = true;
		}
		// UnityEngine.Object itself can be anything; its other subclasses are assets.
		return type.ToDisplayString() == "UnityEngine.Object" || !isUnityObject && type.TypeKind != TypeKind.Struct;
	}

	private static bool IsUnityObject(INamedTypeSymbol type)
	{
		for (var current = type; current != null; current = current.BaseType)
		{
			if (current.ToDisplayString() == "UnityEngine.Object")
				return true;
		}
		return false;
	}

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
	internal static bool IsFresh(SemanticModel model, ExpressionSyntax expression, int depth = 0)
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
				if (name == "GetComponent")
					return invocation.Expression is MemberAccessExpressionSyntax owner && IsFresh(model, owner.Expression, depth + 1);
				// A game method that only ever returns fresh objects.
				return model.GetSymbolInfo(invocation).Symbol is IMethodSymbol method && ReturnsFresh(model.Compilation, method, depth);
			case IdentifierNameSyntax id when model.GetSymbolInfo(id).Symbol is ILocalSymbol or IParameterSymbol { RefKind: RefKind.Out }:
				var values = LocalValues(model, id, model.GetSymbolInfo(id).Symbol!);
				return values is { Count: > 0 } && values.All(v => v.IsKind(SyntaxKind.NullLiteralExpression) || IsFresh(model, v, depth + 1));
			case IdentifierNameSyntax id when model.GetSymbolInfo(id).Symbol is IFieldSymbol field:
				return IsFreshField(model.Compilation, field, depth);
			case MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } member when model.GetSymbolInfo(member).Symbol is IFieldSymbol field:
				return IsFreshField(model.Compilation, field, depth);
			default:
				return false;
		}
	}

	private static bool ReturnsFresh(Compilation compilation, IMethodSymbol method, int depth)
	{
		var values = new List<(SemanticModel Model, ExpressionSyntax Value)>();
		foreach (var reference in method.OriginalDefinition.DeclaringSyntaxReferences)
		{
			if (reference.SyntaxTree.FilePath.StartsWith('<') || reference.GetSyntax() is not BaseMethodDeclarationSyntax declaration)
				return false;
			var model = compilation.GetSemanticModel(reference.SyntaxTree);
			if (declaration.ExpressionBody != null)
				values.Add((model, declaration.ExpressionBody.Expression));
			foreach (var statement in declaration.Body?.DescendantNodes().OfType<ReturnStatementSyntax>() ?? Enumerable.Empty<ReturnStatementSyntax>())
			{
				// Returns of nested lambdas and local functions are theirs.
				if (statement.Ancestors().First(a => a is BaseMethodDeclarationSyntax or AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax) != declaration)
					continue;
				if (statement.Expression == null)
					return false;
				values.Add((model, statement.Expression));
			}
		}
		return values.Count > 0 && values.All(v => v.Value.IsKind(SyntaxKind.NullLiteralExpression) || IsFresh(v.Model, v.Value, depth + 1));
	}

	// A private field Unity does not serialize (so no prefab or scene sets
	// it) whose every assignment, in its type's code, is a fresh object.
	private static bool IsFreshField(Compilation compilation, IFieldSymbol field, int depth)
	{
		if (field.DeclaredAccessibility != Accessibility.Private || field.IsConst ||
			!field.IsStatic && field.GetAttributes().Any(a => a.AttributeClass?.Name is "SerializeField" or "SerializeFieldAttribute" or "SerializeReference" or "SerializeReferenceAttribute"))
			return false;
		var values = new List<(SemanticModel Model, ExpressionSyntax Value)>();
		foreach (var reference in field.ContainingType.DeclaringSyntaxReferences)
		{
			var model = compilation.GetSemanticModel(reference.SyntaxTree);
			foreach (var node in reference.GetSyntax().DescendantNodes())
			{
				switch (node)
				{
					case VariableDeclaratorSyntax declarator when declarator.Initializer != null &&
						SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(declarator), field):
						values.Add((model, declarator.Initializer.Value));
						break;
					case AssignmentExpressionSyntax assignment when SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(assignment.Left).Symbol, field):
						if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
							return false;
						values.Add((model, assignment.Right));
						break;
					case ArgumentSyntax { RefKindKeyword.RawKind: not 0 } byRef when SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(byRef.Expression).Symbol, field):
						return false;
				}
			}
		}
		return values.Count > 0 && values.All(v => v.Value.IsKind(SyntaxKind.NullLiteralExpression) || IsFresh(v.Model, v.Value, depth + 1));
	}
}
