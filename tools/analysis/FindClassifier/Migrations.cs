using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FindClassifier;

/// <summary>
/// `FindClassifier check-migrations`, run by tools/check.py: what the Unity
/// side of an H5 3a migration (Assets/Editor/FindMigration.cs and its name
/// guard) cannot see, read from the code and the scene and prefab YAML.
///
/// - The fields marked [FormerFindPath] are exactly the lines of the
///   manifest (Assets/Tests/NameGuards/FindMigrations.txt), which `rewrite`
///   writes with them and the name guard compares too, so a guard that finds
///   no field passes only while none is listed. Each is a `[SerializeField]
///   private` Transform or GameObject instance field of a MonoBehaviour with
///   a constant path of non-empty segments.
/// - Every object with a migrated script, in every scene and prefab, is
///   checked where it is: the path names one object under it. A scene object
///   with the script is an error, since FindMigration neither writes nor
///   checks scenes. On a component that comes from a prefab instance (in a
///   scene, a nesting prefab or a variant), the instance must not override
///   the field, and the path must still lead to the instance of the object
///   the source prefab's field points at: an instance that renames, removes
///   or adds an object on the path is an error. An instance the classifier
///   cannot resolve (a source that nests instances itself) is an error too,
///   since nothing about it is proven.
/// </summary>
internal static class Migrations
{
	public const string ManifestPath = "Assets/Tests/NameGuards/FindMigrations.txt";
	public const string AttributeName = "RiseAndSwine.Core.FormerFindPathAttribute";

	public sealed record Field(INamedTypeSymbol Type, IFieldSymbol Symbol, string Path)
	{
		// The manifest line, as FindMigration writes it from the FieldInfo
		// (Type.FullName: namespace, nested types after '+').
		public string Line => $"{Code.MetadataName(Type)}\t{Symbol.Name}\t{Path}";
		public string Name => $"{Type.Name}.{Symbol.Name}";
	}

	public static int Run(string root)
	{
		var problems = Check(root);
		foreach (var problem in problems)
			Console.WriteLine(problem);
		if (problems.Count > 0)
		{
			Console.Error.WriteLine($"\n{problems.Count} problem(s) found.");
			return 1;
		}
		Console.WriteLine("Find migrations checked.");
		return 0;
	}

	public static List<string> Check(string root)
	{
		var problems = new List<string>();
		var manifest = ReadManifest(root, problems);
		var texts = Code.Texts(root);
		// Most of the time there is no migrated field and nothing listed: a
		// syntax pass proves it without compiling the scripts.
		if (manifest.Count == 0 && !texts.Any(pair => MayMark(pair.Value)))
			return problems;

		var code = Code.LoadTypes(root, texts);
		var fields = Fields(code, problems);
		foreach (var field in fields.Where(f => !manifest.Contains(f.Line)))
			problems.Add($"{Where(field)}: {field.Name} is marked [FormerFindPath] but {ManifestPath} does not list \"{Escape(field.Line)}\" (`rewrite` writes both)");
		foreach (var line in manifest.Where(l => !fields.Any(f => f.Line == l)))
			problems.Add($"{ManifestPath}: lists \"{Escape(line)}\", but no field of that type and name is marked [FormerFindPath] with that path");
		if (fields.Count == 0)
			return problems;

		// The fields each script GUID carries: its own type's and its base types'.
		var byGuid = new Dictionary<string, List<Field>>(StringComparer.Ordinal);
		foreach (var field in fields)
		{
			foreach (var type in code.SelfAndSubtypes(field.Type))
			{
				if (code.ScriptGuids.TryGetValue(type, out var guid))
				{
					if (!byGuid.TryGetValue(guid, out var list))
						byGuid[guid] = list = new List<Field>();
					list.Add(field);
				}
			}
		}
		var assets = Assets.Load(root);
		problems.AddRange(assets.Problems.Distinct().Select(p => $"{p} (an asset the check cannot read may hide a migrated script)"));
		foreach (var file in assets.Files)
		{
			foreach (var node in file.Nodes())
			{
				foreach (var (component, guid) in node.Scripts)
				{
					if (!byGuid.TryGetValue(guid, out var carried))
						continue;
					foreach (var field in carried)
					{
						if (Problem(file, node, component, field) is { } problem)
							problems.Add($"{file.Path}: {node.HierarchyPath()} {field.Name} (Find \"{field.Path}\"): {problem}");
					}
				}
			}
		}
		return problems;
	}

	private static string? Problem(AssetFile file, Node node, long component, Field field)
	{
		if (node.Unresolved)
			return "inside a nested prefab instance the check cannot resolve (its source nests instances), so neither the field nor its path is proven there";
		var inherited = node.Original != null && node.Original.Scripts.Any(s => s.Component == component);
		if (file.IsScene && !inherited)
			return "a scene object has the script; FindMigration does not write or check scenes";
		var target = Resolve(node, field.Path, out var problem);
		if (target == null)
			return problem;
		if (!inherited)
			return null;
		var instance = node.Instance!;
		if (instance.Modifications.Any(m => m.Guid == instance.SourceGuid && m.Id == component && Overrides(m.PropertyPath, field.Symbol.Name)))
			return $"the prefab instance overrides the field; it must inherit it from {instance.Source!.Path}";
		var expected = Resolve(node.Original!, field.Path, out _);
		if (expected == null)
			return null; // Reported where the source prefab is checked.
		if (target.Original != expected || target.Instance != instance)
			return $"Find returns {target.HierarchyPath()} here, but the field inherits the instance of {expected.HierarchyPath()} from {instance.Source!.Path} (the instance renames, removes or adds an object on the path)";
		return null;
	}

	private static bool Overrides(string propertyPath, string field) =>
		propertyPath == field || propertyPath.StartsWith(field + ".", StringComparison.Ordinal);

	// Transform.Find(path) from the node, when every segment names exactly one child.
	private static Node? Resolve(Node from, string path, out string? problem)
	{
		problem = null;
		var current = from;
		foreach (var segment in path.Split('/'))
		{
			if (current.ChildrenUnknown || current.Children.Any(c => c.Name == null || c.Unresolved))
			{
				problem = $"the children of {current.HierarchyPath()} are not all known";
				return null;
			}
			var matches = current.Children.Where(c => c.Name == segment).ToList();
			if (matches.Count != 1)
			{
				problem = (matches.Count == 0 ? "no child " : $"{matches.Count} children named ") + $"\"{segment}\" under {current.HierarchyPath()}";
				return null;
			}
			current = matches[0];
		}
		return current;
	}

	// Whether a file may mark a field: an attribute named FormerFindPath(Attribute),
	// or a using alias, which could name it anything.
	private static bool MayMark(string text)
	{
		if (!text.Contains("FormerFindPath", StringComparison.Ordinal))
			return false;
		var root = CSharpSyntaxTree.ParseText(text).GetRoot();
		return root.DescendantNodes().Any(n =>
			n is AttributeSyntax attribute && LastName(attribute.Name) is "FormerFindPath" or "FormerFindPathAttribute" ||
			n is UsingDirectiveSyntax { Alias: not null } alias && alias.Name?.ToString().Contains("FormerFindPath", StringComparison.Ordinal) == true);
	}

	private static string LastName(NameSyntax name) => name switch
	{
		QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
		AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
		SimpleNameSyntax simple => simple.Identifier.ValueText,
		_ => name.ToString(),
	};

	// Every field marked [FormerFindPath], in file order; one that breaks the
	// contract is a problem, and is still returned for the manifest.
	public static List<Field> Fields(Code code, List<string> problems)
	{
		var fields = new List<Field>();
		var player = code.Player;
		var monoBehaviour = player.GetTypeByMetadataName("UnityEngine.MonoBehaviour");
		foreach (var tree in player.SyntaxTrees.Where(t => !t.FilePath.StartsWith('<')).OrderBy(t => t.FilePath, StringComparer.Ordinal))
		{
			var model = player.GetSemanticModel(tree);
			foreach (var declaration in tree.GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>())
			{
				foreach (var variable in declaration.Declaration.Variables)
				{
					if (model.GetDeclaredSymbol(variable) is not IFieldSymbol symbol)
						continue;
					var attribute = symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass != null && Code.MetadataName(a.AttributeClass) == AttributeName);
					if (attribute == null)
						continue;
					var where = $"{tree.FilePath}:{variable.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
					var path = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as string : null;
					if (path == null)
					{
						problems.Add($"{where}: [FormerFindPath] on {symbol.ContainingType.Name}.{symbol.Name} has no constant path");
						continue;
					}
					var field = new Field(symbol.ContainingType, symbol, path);
					fields.Add(field);
					if (Contract(symbol, path, monoBehaviour) is { } broken)
						problems.Add($"{where}: {field.Name}: {broken}");
				}
			}
		}
		return fields;
	}

	// The field `rewrite` writes, and the only kind FindMigration handles.
	private static string? Contract(IFieldSymbol field, string path, INamedTypeSymbol? monoBehaviour)
	{
		if (monoBehaviour == null || !Code.Derives(field.ContainingType, monoBehaviour))
			return $"declared in {field.ContainingType.Name}, which is not a MonoBehaviour";
		if (field.IsStatic || field.IsConst || field.IsReadOnly)
			return "a migrated field is a writable instance field, not static, const or readonly";
		if (field.DeclaredAccessibility != Accessibility.Private ||
			!field.GetAttributes().Any(a => a.AttributeClass?.Name is "SerializeField" or "SerializeFieldAttribute"))
			return "a migrated field is [SerializeField] private";
		if (field.Type.ToDisplayString() is not ("UnityEngine.Transform" or "UnityEngine.GameObject"))
			return $"a migrated field holds a Transform or a GameObject, not {field.Type.ToDisplayString()}";
		if (path.Length == 0 || path.Split('/').Any(segment => segment.Length == 0))
			return "the path has an empty segment";
		return null;
	}

	public static HashSet<string> ReadManifest(string root, List<string> problems)
	{
		var lines = new HashSet<string>(StringComparer.Ordinal);
		var path = Path.Combine(root, ManifestPath);
		if (!File.Exists(path))
		{
			problems.Add($"{ManifestPath}: missing (an empty list says no field is migrated)");
			return lines;
		}
		foreach (var line in File.ReadAllLines(path))
		{
			if (line.Length == 0 || line.StartsWith('#'))
				continue;
			if (line.Split('\t').Length != 3 || !lines.Add(line))
				problems.Add($"{ManifestPath}: \"{Escape(line)}\" is not a unique `type<TAB>field<TAB>path` line");
		}
		return lines;
	}

	/// <summary>The manifest with lines added, sorted, its comment kept; null when missing.</summary>
	public static string? WithLines(string root, IEnumerable<string> added)
	{
		var path = Path.Combine(root, ManifestPath);
		if (!File.Exists(path))
			return null;
		var text = File.ReadAllLines(path);
		var header = text.TakeWhile(l => l.StartsWith('#')).ToList();
		var lines = text.Skip(header.Count).Where(l => l.Length > 0).Concat(added).Distinct().OrderBy(l => l, StringComparer.Ordinal);
		return string.Concat(header.Concat(lines).Select(l => l + "\n"));
	}

	private static string Where(Field field)
	{
		var location = field.Symbol.Locations.FirstOrDefault();
		return location == null ? field.Name : $"{location.SourceTree?.FilePath}:{location.GetLineSpan().StartLinePosition.Line + 1}";
	}

	private static string Escape(string line) => line.Replace("\t", "\\t", StringComparison.Ordinal);
}
