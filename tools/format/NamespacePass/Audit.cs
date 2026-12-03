using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NameCheck;

namespace NamespacePass;

// Every site where a namespace or a file move can reach data or behaviour,
// found by structure: the semantic model of every assembly and configuration
// for code, Unity YAML for prefabs, scenes, assets and clips, the level data
// reader for .bytes, XML for UXML and link.xml, and exact paths in the other
// tracked text files. Prints one Markdown table row per site group:
// what, where, and the verdict (safe, code change first, data migration,
// review, or tool: what the pass itself rewrites).
public static class Audit
{
	private sealed record Site(string Category, string Where, string Verdict, string Detail);

	public static int Run(Workspace workspace, Layout layout, IReadOnlySet<string> editable, IReadOnlyDictionary<string, string> texts)
	{
		var problems = new List<string>();
		var before = workspace.Configurations.ToDictionary(c => c.Name, c => workspace.Compile(c, texts));
		var typeMap = Pass.TypeMap(workspace, layout, before, problems, out var declaredIn);
		foreach (var problem in problems)
			Console.Error.WriteLine("layout: " + problem);
		var sites = new List<Site>();
		var moved = typeMap.Where(t => t.Key.Name != t.Value).ToDictionary(t => t.Key, t => t.Value);
		var shortNames = moved.Keys.GroupBy(k => Short(k.Name)).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

		var (literalFixes, _) = Pass.TypeNameLiterals(workspace, before, typeMap);
		Code(workspace, before, moved, literalFixes, sites);
		// ComponentHelper keeps the first type of each short name it meets, in
		// the order the assemblies list their types, which moves change: that
		// only matters for a short name two component types share.
		foreach (var (assembly, compilation) in before["editor"])
		{
			var component = compilation.GetTypeByMetadataName("UnityEngine.Component");
			var names = AllTypes(compilation.Assembly.GlobalNamespace).Where(t => Derives(t, component)).GroupBy(t => t.Name).Where(g => g.Count() > 1);
			foreach (var duplicate in names)
				sites.Add(new Site("type enumeration", $"{assembly}: component short name {duplicate.Key}", "review (order)",
					string.Join(", ", duplicate.Select(t => t.ToDisplayString()))));
		}
		Yaml(workspace.Root, layout, moved, shortNames, sites);
		LevelData(workspace.Root, shortNames, sites);
		Xml(workspace.Root, moved, sites);
		Paths(workspace.Root, layout, sites);

		Console.WriteLine("| Category | Site | Verdict | Detail |");
		Console.WriteLine("|---|---|---|---|");
		foreach (var group in sites.GroupBy(s => (s.Category, s.Where, s.Verdict, s.Detail)).OrderBy(g => g.Key.Category, StringComparer.Ordinal)
			.ThenBy(g => g.Key.Where, StringComparer.Ordinal))
		{
			var count = group.Count() > 1 ? $" (x{group.Count()})" : "";
			Console.WriteLine($"| {group.Key.Category} | {Escape(group.Key.Where)}{count} | {group.Key.Verdict} | {Escape(group.Key.Detail)} |");
		}
		Console.Error.WriteLine($"{sites.Count} sites in {sites.Select(s => s.Category).Distinct().Count()} categories; {moved.Count} moved types.");
		return 0;
	}

	private static string Escape(string text) => text.Replace("|", "\\|").Replace("\n", " ");

	private static string Short(string fullName)
	{
		var name = fullName[(fullName.LastIndexOf('.') + 1)..];
		var tick = name.IndexOf('`');
		return tick < 0 ? name : name[..tick];
	}

	// ---- Code ----

	private static readonly string[] LogMethods = { "Log", "LogWarning", "LogError", "LogException", "LogFormat", "LogWarningFormat", "LogErrorFormat", "Assert", "AssertFormat" };

	private static void Code(Workspace workspace, Dictionary<string, Dictionary<string, CSharpCompilation>> before,
		Dictionary<(string Assembly, string Name), string> moved, Dictionary<string, SortedDictionary<int, string>> literalFixes, List<Site> sites)
	{
		// Whether the pass rewrites this literal (Pass.TypeNameLiterals).
		bool Rewritten(LiteralExpressionSyntax literal)
		{
			var file = Pass.Relative(workspace.Root, literal.SyntaxTree.FilePath);
			var start = literal.Token.SpanStart + (literal.Token.Text.StartsWith('@') ? 2 : 1);
			return literalFixes.TryGetValue(file, out var positions) && positions.ContainsKey(start);
		}
		var seen = new HashSet<(string, int, string)>();
		void Add(string category, SyntaxNode node, string verdict, string detail)
		{
			var span = node.GetLocation().GetLineSpan();
			var file = Pass.Relative(workspace.Root, span.Path);
			if (seen.Add((file, span.StartLinePosition.Line, category + detail)))
				sites.Add(new Site(category, $"{file}:{span.StartLinePosition.Line + 1}", verdict, detail));
		}
		bool IsMoved(ITypeSymbol? type)
		{
			for (var t = type as INamedTypeSymbol; t != null; t = t.ContainingType)
			{
				if (t.ContainingType == null && moved.ContainsKey((t.ContainingAssembly?.Name ?? "", Pass.FullName(t.OriginalDefinition))))
					return true;
			}
			return false;
		}
		var oldFullNames = moved.Keys.Select(k => k.Name).Where(n => n.Contains('.')).ToHashSet(StringComparer.Ordinal);
		var oldNames = moved.Keys.Select(k => k.Name).ToHashSet(StringComparer.Ordinal);

		foreach (var compilations in before.Values)
		{
			foreach (var compilation in compilations.Values)
			{
				foreach (var tree in compilation.SyntaxTrees)
				{
					var model = compilation.GetSemanticModel(tree);
					var root = tree.GetRoot();
					foreach (var node in root.DescendantNodes())
					{
						switch (node)
						{
							case InvocationExpressionSyntax invocation when model.GetSymbolInfo(invocation).Symbol is IMethodSymbol method:
								Invocation(invocation, method.ReducedFrom ?? method, model, Add, IsMoved, moved, Rewritten);
								break;
							case ObjectCreationExpressionSyntax creation when model.GetSymbolInfo(creation).Symbol is IMethodSymbol constructor:
								Creation(creation, constructor, model, Add);
								break;
							case MemberAccessExpressionSyntax access when model.GetSymbolInfo(access).Symbol is IPropertySymbol property
								&& property.ContainingType.ToDisplayString() is "System.Type" or "System.Reflection.MemberInfo"
								&& property.Name is "FullName" or "Namespace" or "AssemblyQualifiedName":
								Add("full type name", access, Log(access, model) ? "safe (log text)" : "review",
									$"reads Type.{property.Name}, which the pass changes for moved types");
								break;
							case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
								var value = literal.Token.ValueText;
								if (value.Contains("Assets/Scripts/", StringComparison.Ordinal))
									Add("path literal", literal, "code change first", $"\"{value}\"");
								else if (Rewritten(literal))
									Add("type name literal", literal, "tool (the pass writes the new name)", $"\"{value}\" names a moved type and only Type.GetType or Assembly.GetType reads it");
								else if (Pass.QualifiedTypeName(value) is { } named && moved.ContainsKey((named.Assembly, named.Outer)))
									Add("type name literal", literal, "code change first (the pass refuses it)", $"\"{value}\" names a moved type as Type.GetType reads it, but is escaped or used elsewhere");
								else if (oldFullNames.Contains(value) || value.Contains('+') && oldNames.Contains(value[..value.IndexOf('+')]))
									Add("type name literal", literal, "review", $"\"{value}\" is the full name of a moved type");
								break;
							case AttributeSyntax attribute when model.GetSymbolInfo(attribute).Symbol is IMethodSymbol attributeConstructor:
								Attribute(attribute, attributeConstructor.ContainingType, model, Add);
								break;
						}
						if (node is ExpressionSyntax expression && ImplicitText(expression, model) is { } shown && (IsMoved(shown) || shown.ToDisplayString() == "System.Type"))
							Add("full type name", expression, Log(expression, model) ? "safe (log text)" : "review",
								$"{shown.ToDisplayString()} becomes text by ToString(), which writes the full type name");
					}
				}
			}
		}
	}

	private static void Invocation(InvocationExpressionSyntax invocation, IMethodSymbol method, SemanticModel model,
		Action<string, SyntaxNode, string, string> add, Func<ITypeSymbol?, bool> isMoved, Dictionary<(string Assembly, string Name), string> moved,
		Func<LiteralExpressionSyntax, bool> rewritten)
	{
		var type = method.ContainingType.ToDisplayString();
		var name = method.Name;
		var stringArgument = method.Parameters.Length > 0 && method.Parameters[0].Type.SpecialType == SpecialType.System_String;
		string Argument() => invocation.ArgumentList.Arguments.Count > 0 && model.GetConstantValue(invocation.ArgumentList.Arguments[0].Expression) is { HasValue: true, Value: string s }
			? $"\"{s}\"" : invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression.ToString() ?? "";
		switch ((type, name))
		{
			case ("System.Type", "GetType") when stringArgument:
			case ("System.Reflection.Assembly", "GetType") when stringArgument:
			case ("System.Activator", "CreateInstance") when stringArgument:
				var argument = invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression;
				var constant = argument != null ? model.GetConstantValue(argument) : default;
				// The literal that gives the name: the argument, or a constant's value.
				var literal = argument as LiteralExpressionSyntax
					?? (argument != null && model.GetSymbolInfo(argument).Symbol is { } symbol
						? symbol.DeclaringSyntaxReferences.Select(r => r.GetSyntax()).OfType<VariableDeclaratorSyntax>()
							.Select(d => d.Initializer?.Value).OfType<LiteralExpressionSyntax>().FirstOrDefault() : null);
				var outer = constant.Value is string named ? Pass.QualifiedTypeName(named)?.Outer ?? named.Split('+')[0] : null;
				var namesMoved = outer != null && moved.Keys.Any(k => k.Name == outer);
				var verdict = constant is not { HasValue: true, Value: string } ? "review (the name is not a constant)"
					: !namesMoved ? "safe (names a type the pass does not move)"
					: literal != null && rewritten(literal) ? "tool (the pass writes the new name into the literal)"
					: "code change first (the pass refuses it)";
				add("type by name", invocation, verdict, $"{type}.{name}({Argument()}) finds a type by its full name");
				break;
			case ("UnityEngine.Component" or "UnityEngine.GameObject", "GetComponent") when stringArgument:
				add("component by name", invocation, "safe if Unity matches the class name without its namespace (prerequisite P4)",
					$"GetComponent({Argument()})");
				break;
			case ("UnityEngine.GameObject", "AddComponent") when stringArgument:
				add("component by name", invocation, "review", $"AddComponent({Argument()})");
				break;
			case ("UnityEngine.ScriptableObject", "CreateInstance") when stringArgument:
				add("component by name", invocation, "review", $"ScriptableObject.CreateInstance({Argument()})");
				break;
			case (_, "GetComponentTypeByName" or "AddComponent") when method.ContainingType.Name == "ComponentHelper" && stringArgument:
				add("component by name", invocation, "safe (ComponentHelper keys by Type.Name)", $"ComponentHelper.{name}({Argument()})");
				break;
			case ("System.Reflection.Assembly", "GetTypes" or "GetExportedTypes"):
			case ("System.AppDomain", "GetAssemblies"):
			case ("UnityEditor.TypeCache", _):
				add("type enumeration", invocation, "review (order)",
					$"{type}.{name}: Unity compiles sources sorted by path, so moves change the order types are listed in");
				break;
			case ("UnityEditor.AssetDatabase", "FindAssets") when Argument().Contains("t:", StringComparison.Ordinal):
				add("asset search", invocation, "review", $"AssetDatabase.FindAssets({Argument()})");
				break;
			case ("UnityEditor.AssetDatabase", "LoadAssetAtPath" or "LoadMainAssetAtPath" or "ImportAsset" or "GUIDFromAssetPath")
				when Argument().Contains("Assets/Scripts", StringComparison.Ordinal):
				add("path literal", invocation, "code change first", $"AssetDatabase.{name}({Argument()})");
				break;
			case ("UnityEditor.MonoScript", "FromMonoBehaviour" or "FromScriptableObject" or "GetClass"):
				add("MonoScript", invocation, "safe (by object or GUID)", $"MonoScript.{name}");
				break;
			case ("UnityEngine.JsonUtility", _):
				add("serializer", invocation, "safe (field names only)", $"JsonUtility.{name}");
				break;
			case ("System.Object" or "UnityEngine.Object" or "System.Type", "ToString") when isMoved(model.GetTypeInfo(Receiver(invocation)!).Type)
				|| type == "System.Type":
				add("full type name", invocation, Log(invocation, model) ? "safe (log text)" : "review", $"{type}.ToString() writes the full type name");
				break;
		}
	}

	private static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceSymbol ns) =>
		ns.GetTypeMembers().SelectMany(Nested).Concat(ns.GetNamespaceMembers().SelectMany(AllTypes));

	private static IEnumerable<INamedTypeSymbol> Nested(INamedTypeSymbol type) => new[] { type }.Concat(type.GetTypeMembers().SelectMany(Nested));

	private static bool Derives(INamedTypeSymbol type, INamedTypeSymbol? baseType)
	{
		for (var t = type.BaseType; t != null && baseType != null; t = t.BaseType)
		{
			if (SymbolEqualityComparer.Default.Equals(t, baseType))
				return true;
		}
		return false;
	}

	private static ExpressionSyntax? Receiver(InvocationExpressionSyntax invocation) =>
		invocation.Expression is MemberAccessExpressionSyntax access ? access.Expression : invocation.Expression;

	private static void Creation(ObjectCreationExpressionSyntax creation, IMethodSymbol constructor, SemanticModel model, Action<string, SyntaxNode, string, string> add)
	{
		var type = constructor.ContainingType.ToDisplayString();
		if (type == "System.Xml.Serialization.XmlSerializer")
		{
			var argument = creation.ArgumentList?.Arguments.FirstOrDefault()?.Expression;
			var serialized = argument is TypeOfExpressionSyntax typeOf ? model.GetTypeInfo(typeOf.Type).Type : null;
			var explicitNames = serialized?.GetAttributes().Any(a => a.AttributeClass?.Name is "XmlRootAttribute" or "XmlTypeAttribute") == true;
			add("serializer", creation, "safe (XmlSerializer writes Type.Name or the [XmlRoot] name, never the CLR namespace)",
				$"new XmlSerializer({argument}){(explicitNames ? " with [XmlRoot]/[XmlType]" : "")}");
		}
		else if (type is "System.Runtime.Serialization.Formatters.Binary.BinaryFormatter" or "System.Runtime.Serialization.DataContractSerializer"
			or "System.Runtime.Serialization.NetDataContractSerializer")
			add("serializer", creation, "data migration", $"new {type}: writes CLR type names into the data");
	}

	private static void Attribute(AttributeSyntax attribute, INamedTypeSymbol type, SemanticModel model, Action<string, SyntaxNode, string, string> add)
	{
		var target = attribute.Parent?.Parent;
		switch (type.ToDisplayString())
		{
			case "UnityEngine.SerializeReference":
				add("SerializeReference", attribute, "data migration if the YAML holds references ([MovedFrom])",
					$"{(target as FieldDeclarationSyntax)?.Declaration.Variables.FirstOrDefault()?.Identifier} stores managed references by class, namespace and assembly");
				break;
			case "UnityEngine.RuntimeInitializeOnLoadMethodAttribute":
				add("load order", attribute, "review (order)",
					$"{(target as MethodDeclarationSyntax)?.Identifier}: methods of one load type run in an order Unity does not specify; it follows the type order moves change");
				break;
			case "UnityEngine.Scripting.APIUpdating.MovedFromAttribute":
				add("MovedFrom", attribute, "review", attribute.ToString());
				break;
			case "UnityEngine.UIElements.UxmlElementAttribute":
				add("UXML", attribute, "data migration if UXML names it", "a UXML element type is written by full name in UXML files");
				break;
		}
	}

	// The type of an expression that becomes text by an implicit ToString:
	// an operand of string concatenation, a hole of an interpolated string,
	// or an argument of string.Format/Concat.
	private static ITypeSymbol? ImplicitText(ExpressionSyntax expression, SemanticModel model)
	{
		var shown = expression.Parent switch
		{
			BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } binary when model.GetTypeInfo(binary).Type?.SpecialType == SpecialType.System_String => true,
			InterpolationSyntax => true,
			ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call } when model.GetSymbolInfo(call).Symbol is IMethodSymbol { ContainingType.SpecialType: SpecialType.System_String, Name: "Format" or "Concat" } => true,
			_ => false,
		};
		if (!shown)
			return null;
		var type = model.GetTypeInfo(expression).Type;
		if (type == null || type.SpecialType != SpecialType.None)
			return null;
		// A type that writes its own text (an override of ToString, an enum's
		// member name) does not show its type name.
		if (type.TypeKind == TypeKind.Enum)
			return null;
		for (var t = type; t != null; t = t.BaseType)
		{
			if (t.GetMembers("ToString").OfType<IMethodSymbol>().Any(m => m.Parameters.Length == 0 && m.IsOverride))
			{
				var owner = t.ToDisplayString();
				return owner is "UnityEngine.Object" or "System.Type" or "System.RuntimeType" ? type : null;
			}
		}
		return type;
	}

	private static bool Log(SyntaxNode node, SemanticModel model)
	{
		foreach (var ancestor in node.Ancestors())
		{
			switch (ancestor)
			{
				case InvocationExpressionSyntax call when model.GetSymbolInfo(call).Symbol is IMethodSymbol method:
					var type = method.ContainingType.ToDisplayString();
					if (type is "UnityEngine.Debug" && LogMethods.Contains(method.Name)
						|| type is "System.Console" or "NUnit.Framework.Assert" or "UnityEngine.Assertions.Assert")
						return true;
					break;
				case ObjectCreationExpressionSyntax creation when model.GetTypeInfo(creation).Type is { } created:
					for (var t = created; t != null; t = t.BaseType)
					{
						if (t.ToDisplayString() == "System.Exception")
							return true;
					}
					break;
				case ThrowExpressionSyntax or ThrowStatementSyntax:
					return true;
				case StatementSyntax:
					return false;
			}
		}
		return false;
	}

	// ---- Unity YAML ----

	private static readonly string[] YamlExtensions = { ".prefab", ".unity", ".asset", ".anim", ".controller", ".overrideController", ".mat", ".playable", ".mask" };

	private static void Yaml(string root, Layout layout, Dictionary<(string Assembly, string Name), string> moved,
		Dictionary<string, (string Assembly, string Name)> shortNames, List<Site> sites)
	{
		// Script GUID -> file, for the scripts the layout places.
		var scripts = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var file in layout.ByFile.Keys)
		{
			var meta = Path.Combine(root, file + ".meta");
			if (File.Exists(meta) && File.ReadLines(meta).FirstOrDefault(l => l.StartsWith("guid: ", StringComparison.Ordinal)) is { } line)
				scripts[line[6..].Trim()] = file;
		}
		var oldFull = moved.Keys.Select(k => k.Name).ToHashSet(StringComparer.Ordinal);
		var files = Workspace.Git(root, "ls-files", "-z", "--", "Assets", "ProjectSettings").Split('\0', StringSplitOptions.RemoveEmptyEntries)
			.Where(f => YamlExtensions.Contains(Path.GetExtension(f), StringComparer.Ordinal)).ToList();
		var curves = 0;
		var curvesByGuid = 0;
		foreach (var file in files)
		{
			var full = Path.Combine(root, file);
			if (!File.Exists(full) || !IsText(full))
				continue;
			List<YamlDocument> documents;
			try
			{
				documents = UnityYaml.Read(full);
			}
			catch (Exception)
			{
				continue;
			}
			foreach (var document in documents)
			{
				var script = document.Child("m_Script")?.Value is { } reference ? UnityYaml.ScriptGuid(reference) : null;
				var owner = script != null && scripts.TryGetValue(script, out var scriptFile) ? Path.GetFileNameWithoutExtension(scriptFile) : document.TypeName;
				foreach (var node in document.Children.SelectMany(UnityYaml.Walk))
				{
					var value = node.Value.Trim();
					if (node.Key == "type" && value.StartsWith("{class:", StringComparison.Ordinal))
						sites.Add(new Site("SerializeReference", file, value.Contains("Assembly-CSharp", StringComparison.Ordinal) || value.Contains("RiseAndSwine", StringComparison.Ordinal)
							? "data migration ([MovedFrom] on the class)" : "safe (not first-party)", value));
					else if (node.Key == "m_EditorClassIdentifier" && value.Length > 0)
						sites.Add(new Site("m_EditorClassIdentifier", $"{Path.GetExtension(file)} files", "safe (Unity rewrites it on save; scripts bind by GUID)", "Assembly::Namespace.Class text"));
					else if (node.Key == "classID" && value == "114")
					{
						curves++;
						if (node.Children.Concat(SiblingsOf(document, node)).Any(c => c.Key == "script" && UnityYaml.ScriptGuid(c.Value) != null))
							curvesByGuid++;
					}
					else if (value.Length > 0 && node.Key is not ("m_Name" or "m_TagString" or "m_Text" or "text" or "m_text" or "path" or "attribute" or "functionName" or "m_FunctionName" or "methodToCall" or "m_methodToInvoke"))
					{
						var outer = value.Split('+')[0];
						if (oldFull.Contains(value) && value.Contains('.') || value.Contains('+') && oldFull.Contains(outer))
							sites.Add(new Site("type name in YAML", $"{owner}.{node.Key}", "safe if only written (see detail); else data migration", $"full type name \"{value}\" in {Path.GetExtension(file)}"));
						else if (shortNames.ContainsKey(value) && node.Key.Contains("omponent", StringComparison.Ordinal))
							sites.Add(new Site("component name in YAML", $"{owner}.{node.Key}", "safe if Unity matches the class name without its namespace (prerequisite P4)", $"\"{value}\" in {Path.GetExtension(file)}"));
					}
				}
			}
		}
		sites.Add(new Site("animation curves", $"{curves} MonoBehaviour curve bindings (classID 114) in YAML", curves == curvesByGuid ? "safe (bound by script GUID)" : "review",
			$"{curvesByGuid} of them name the script by GUID; the field path is unchanged by the pass"));
	}

	private static IEnumerable<YamlNode> SiblingsOf(YamlDocument document, YamlNode node)
	{
		foreach (var parent in document.Children.SelectMany(UnityYaml.Walk))
		{
			if (parent.Children.Contains(node))
				return parent.Children;
			foreach (var item in parent.Items)
			{
				if (item.Children.Contains(node))
					return item.Children;
			}
		}
		return Enumerable.Empty<YamlNode>();
	}

	private static bool IsText(string path)
	{
		using var stream = File.OpenRead(path);
		var buffer = new byte[16];
		var read = stream.Read(buffer, 0, buffer.Length);
		return System.Text.Encoding.ASCII.GetString(buffer, 0, read).StartsWith("%YAML", StringComparison.Ordinal);
	}

	// ---- Level data ----

	private static void LevelData(string root, Dictionary<string, (string Assembly, string Name)> shortNames, List<Site> sites)
	{
		var names = ObjectDataCheck.ComponentNames(root);
		foreach (var group in names.GroupBy(n => n.Component.Contains('.') ? n.Component[(n.Component.LastIndexOf('.') + 1)..] : n.Component))
		{
			if (!shortNames.ContainsKey(group.Key))
				continue;
			var qualified = group.Select(g => g.Component).Where(c => c.Contains('.')).Distinct().ToList();
			sites.Add(new Site("level data component", $"{group.Key} in {group.Select(g => g.File).Distinct().Count()} .bytes files",
				"safe if Unity matches the class name without its namespace (prerequisite P4)",
				"ObjectDeserializer strips everything before the last '.', then GetComponent(name) and ComponentHelper (Type.Name)"
				+ (qualified.Count > 0 ? $"; stored as {string.Join(", ", qualified)}" : "")));
		}
		sites.Add(new Site("level data component", $"{names.Count} component entries in level data", "see rows above", "only component class names and member names are stored; no namespace or assembly"));
	}

	// ---- XML: UXML, link.xml ----

	private static void Xml(string root, Dictionary<(string Assembly, string Name), string> moved, List<Site> sites)
	{
		var oldFull = moved.Keys.Select(k => k.Name).ToHashSet(StringComparer.Ordinal);
		foreach (var file in Workspace.Git(root, "ls-files", "-z", "--", "*.uxml", "*link.xml").Split('\0', StringSplitOptions.RemoveEmptyEntries))
		{
			XDocument document;
			try
			{
				document = XDocument.Load(Path.Combine(root, file));
			}
			catch (Exception)
			{
				continue;
			}
			if (file.EndsWith(".uxml", StringComparison.Ordinal))
			{
				foreach (var element in document.Descendants().Where(e => !e.Name.NamespaceName.StartsWith("UnityEngine", StringComparison.Ordinal)
					&& e.Name.NamespaceName.Length > 0))
					sites.Add(new Site("UXML", file, "data migration", $"custom element {element.Name}"));
				sites.Add(new Site("UXML", file, "safe", "only UnityEngine.UIElements elements"));
			}
			else
			{
				foreach (var type in document.Descendants("type"))
				{
					var name = (string?)type.Attribute("fullname") ?? "";
					sites.Add(new Site("link.xml", $"{file}: {name}", oldFull.Contains(name) ? "code change first" : "safe", "type entry"));
				}
				foreach (var assembly in document.Descendants("assembly"))
					sites.Add(new Site("link.xml", $"{file}: assembly {(string?)assembly.Attribute("fullname")}", "safe until the asmdef split adds assemblies",
						$"preserve={(string?)assembly.Attribute("preserve")}"));
			}
		}
	}

	// ---- Paths in other tracked text files ----

	private static readonly string[] TextExtensions = { ".md", ".txt", ".py", ".sh", ".yml", ".yaml", ".json", ".gitattributes", ".editorconfig", ".cs", ".ts" };

	private static void Paths(string root, Layout layout, List<Site> sites)
	{
		var moved = layout.ByFile.Where(f => f.Key != f.Value.NewPath).Select(f => f.Key).ToList();
		foreach (var file in Workspace.Git(root, "ls-files", "-z").Split('\0', StringSplitOptions.RemoveEmptyEntries))
		{
			if (file.StartsWith("Assets/", StringComparison.Ordinal) && file.EndsWith(".cs", StringComparison.Ordinal))
				continue;
			var name = Path.GetFileName(file);
			if (!TextExtensions.Contains(Path.GetExtension(file), StringComparer.Ordinal) && name is not (".gitattributes" or ".editorconfig"))
				continue;
			var full = Path.Combine(root, file);
			if (!File.Exists(full))
				continue;
			var text = File.ReadAllText(full);
			var exact = moved.Count(m => text.Contains(m, StringComparison.Ordinal));
			var prefix = text.Contains("Assets/Scripts/Assembly-CSharp/", StringComparison.Ordinal);
			if (exact == 0 && !prefix)
				continue;
			// The pass's own inputs, and the format tools' synthetic self-test fixtures.
			if (file.StartsWith("tools/format/namespaces/", StringComparison.Ordinal) || file.StartsWith("tools/format/NamespacePass/", StringComparison.Ordinal)
				|| file.StartsWith("tools/format/", StringComparison.Ordinal) && name == "SelfTest.cs")
				continue;
			var verdict = file.StartsWith(".agents/notes/", StringComparison.Ordinal) || file.StartsWith("docs/", StringComparison.Ordinal) || file.EndsWith(".md", StringComparison.Ordinal)
				? "safe (documentation links go stale; history)"
				: file.StartsWith("tools/format/renames/", StringComparison.Ordinal) ? "safe (inputs of landed rename commits; history)"
				: "code change first";
			sites.Add(new Site("path in text file", file, verdict, $"{exact} moved file paths{(prefix ? ", and the Assets/Scripts/Assembly-CSharp/ prefix" : "")}"));
		}
	}
}
