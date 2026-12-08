using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Check 23: the paths first-party code gives `SerializedObject.FindProperty`
/// and `SerializedProperty.FindPropertyRelative`, and compares with a
/// `propertyPath`, name serialized fields that exist. Unity looks a field up
/// by its serialized name, which `[FormerlySerializedAs]` does not change, so
/// a rename compiles and the call returns null (12-09: #420 renamed
/// `SpriteIconData.Icon.tag` and broke `FindPropertyRelative("tag")` in an
/// EditMode test).
///
/// Every C# file under Assets is compiled together, with `UNITY_EDITOR`, and
/// a small stub of the Unity API the paths go through (SerializedObject,
/// SerializedProperty, GetComponent, Editor, SerializeField); Unity's other
/// types are error types and keep their names. A path is a constant string
/// (a literal, a constant or `nameof`); other arguments are check 11's
/// (ReflectionSites). It is resolved on what the call is known to point at:
///
/// - a first-party type, when the object is: `new SerializedObject(x)` of a
///   typed `x`, `GetComponent&lt;T&gt;()`, `GetComponent(typeof(T))`,
///   `GetComponent("T")`, `LoadAssetAtPath&lt;T&gt;`, a cast, a custom
///   editor's `serializedObject` (`[CustomEditor(typeof(T))]`). Each step
///   must name a field Unity serializes (public or `[SerializeField]` /
///   `[SerializeReference]`, not static, const, readonly or
///   `[NonSerialized]`, in the type or a base class, or an auto-property's
///   `[field: SerializeField]` backing field), and the next step goes into
///   that field's type; `Array.size` and `Array.data[i]` (or
///   `GetArrayElementAtIndex`) into an array's or `List&lt;T&gt;`'s element.
///   A property found that way, a local assigned once from one, a copy, and
///   a parameter every call passes the same thing keep their type;
/// - a Unity type, by its class name, when the project's assets serialize
///   objects of it: the keys Unity writes for that class in every prefab,
///   scene, asset, clip, material and project setting (built-in classes, and
///   package scripts from package-scripts.txt), nested and merged;
/// - nothing known (a parameter, a field, `Object`, `Component`): every step
///   must be a serialized field name of some first-party type or a key Unity
///   writes for some object in the assets, or Unity's object header.
///
/// A path that does not resolve is a problem, unless a reviewed line in
/// known-serialized-paths.txt lists the call (member, call and reason, as
/// reflection-sites.txt does); a listed call that resolves, or is gone, is a
/// problem too, so the list only shrinks.
/// </summary>
internal static class SerializedPropertyPaths
{
	public const string KnownPath = "tools/namecheck/known-serialized-paths.txt";

	/// <summary>Fields of Unity's classes that no asset of the project shows.</summary>
	public const string UnityFieldsPath = "tools/namecheck/unity-serialized-fields.txt";

	private const string StubPath = "<SerializedPropertyPaths Unity stub>";

	// What the paths go through, and the attributes Unity's serialization
	// rules read. Only these bind; the rest of Unity is error types.
	private const string Stub = """
		namespace UnityEngine
		{
			public class Object { }
			public class GameObject : Object
			{
				public T GetComponent<T>() => default;
				public Component GetComponent(string type) => null;
				public Component GetComponent(System.Type type) => null;
				public T GetComponentInChildren<T>(bool includeInactive = false) => default;
				public T GetComponentInParent<T>(bool includeInactive = false) => default;
				public T AddComponent<T>() where T : Component => default;
				public Component AddComponent(System.Type type) => null;
			}
			public class Component : Object
			{
				public GameObject gameObject => null;
				public T GetComponent<T>() => default;
				public Component GetComponent(string type) => null;
				public Component GetComponent(System.Type type) => null;
				public T GetComponentInChildren<T>(bool includeInactive = false) => default;
				public T GetComponentInParent<T>(bool includeInactive = false) => default;
			}
			public class Behaviour : Component { }
			public class MonoBehaviour : Behaviour { }
			public class ScriptableObject : Object { }
			[System.AttributeUsage(System.AttributeTargets.Field)] public sealed class SerializeField : System.Attribute { }
			[System.AttributeUsage(System.AttributeTargets.Field)] public sealed class SerializeReference : System.Attribute { }
		}
		namespace UnityEditor
		{
			public class SerializedObject : System.IDisposable
			{
				public SerializedObject(UnityEngine.Object obj) { }
				public SerializedObject(UnityEngine.Object[] objs) { }
				public SerializedObject(UnityEngine.Object obj, UnityEngine.Object context) { }
				public SerializedProperty FindProperty(string propertyPath) => null;
				public SerializedProperty GetIterator() => null;
				public void Dispose() { }
			}
			public class SerializedProperty : System.IDisposable
			{
				public string propertyPath => null;
				public SerializedProperty FindPropertyRelative(string relativePropertyPath) => null;
				public SerializedProperty GetArrayElementAtIndex(int index) => null;
				public SerializedProperty Copy() => null;
				public void Dispose() { }
			}
			public class PropertyModification { public string propertyPath; }
			public class Editor : UnityEngine.ScriptableObject
			{
				public SerializedObject serializedObject => null;
			}
			[System.AttributeUsage(System.AttributeTargets.Class)]
			public sealed class CustomEditor : System.Attribute { public CustomEditor(System.Type type) { } public CustomEditor(System.Type type, bool editorForChildClasses) { } }
			public static class AssetDatabase
			{
				public static T LoadAssetAtPath<T>(string assetPath) where T : UnityEngine.Object => default;
			}
		}
		""";

	// Unity base classes an object can be declared as: they say nothing
	// about its fields.
	private static readonly HashSet<string> GeneralObjectTypes = new(StringComparer.Ordinal)
	{
		"Object", "Component", "Behaviour", "MonoBehaviour", "ScriptableObject", "GameObject",
	};

	// Files Unity writes as YAML: what its objects' serialized names are.
	private static readonly HashSet<string> YamlExtensions = new(StringComparer.OrdinalIgnoreCase)
	{
		".prefab", ".unity", ".asset", ".anim", ".mat", ".controller", ".overrideController", ".mask", ".physicMaterial",
		".physicsMaterial2D", ".renderTexture", ".lighting", ".preset", ".playable", ".signal", ".mixer", ".guiskin",
		".fontsettings", ".flare", ".terrainlayer", ".spriteatlas", ".spriteatlasv2", ".brush",
	};

	private static readonly Regex ArrayData = new(@"^data\[\d+\]$", RegexOptions.CultureInvariant);

	private static readonly Regex MetaGuid = new(@"^guid:\s*(?<guid>[0-9a-fA-F]{32})\s*$", RegexOptions.CultureInvariant | RegexOptions.Multiline);

	/// <summary>The keys Unity writes for one class, merged over every object of it.</summary>
	internal sealed class KeyNode
	{
		public Dictionary<string, KeyNode> Children { get; } = new(StringComparer.Ordinal);
		public KeyNode? Element { get; private set; }
		public bool IsSequence { get; private set; }

		/// <summary>Adds another tree's keys, elements and sequences to this one.</summary>
		public void Merge(KeyNode other)
		{
			IsSequence |= other.IsSequence;
			foreach (var (key, child) in other.Children)
			{
				Child(key).Merge(child);
			}
			if (other.Element != null)
			{
				Element ??= new KeyNode();
				Element.Merge(other.Element);
			}
		}

		/// <summary>Every key in the tree, at any depth.</summary>
		public void AddKeys(HashSet<string> keys)
		{
			foreach (var (key, child) in Children)
			{
				keys.Add(key);
				child.AddKeys(keys);
			}
			Element?.AddKeys(keys);
		}

		public KeyNode Child(string key)
		{
			if (!Children.TryGetValue(key, out var child))
			{
				child = new KeyNode();
				Children[key] = child;
			}
			return child;
		}

		public void Absorb(YamlNode node, HashSet<string> everywhere)
		{
			foreach (var child in node.Children)
			{
				everywhere.Add(child.Key);
				Child(child.Key).Absorb(child, everywhere);
			}
			if (node.Items.Count > 0 || node.Value == "[]")
			{
				IsSequence = true;
			}
			foreach (var item in node.Items)
			{
				Element ??= new KeyNode();
				Element.Absorb(item, everywhere);
			}
			if (node.Value.StartsWith('{'))
			{
				AbsorbFlow(node.Value, everywhere);
			}
		}

		// A flow mapping, `{x: 0, y: {fileID: 0}}`: its keys at the top level,
		// and those of the flow mappings inside it.
		private void AbsorbFlow(string flow, HashSet<string> everywhere)
		{
			foreach (var (key, value) in FlowEntries(flow))
			{
				everywhere.Add(key);
				var child = Child(key);
				if (value.StartsWith('{'))
				{
					child.AbsorbFlow(value, everywhere);
				}
			}
		}
	}

	/// <summary>The key and value text of each entry of a flow mapping, split at its own level.</summary>
	internal static IEnumerable<(string Key, string Value)> FlowEntries(string flow)
	{
		var text = flow.Trim();
		if (text.Length < 2 || text[0] != '{' || text[^1] != '}')
		{
			yield break;
		}
		text = text[1..^1];
		var depth = 0;
		var start = 0;
		for (var i = 0; i <= text.Length; i++)
		{
			if (i < text.Length)
			{
				var c = text[i];
				if (c is '{' or '[')
				{
					depth++;
					continue;
				}
				if (c is '}' or ']')
				{
					depth--;
					continue;
				}
				if (c != ',' || depth != 0)
				{
					continue;
				}
			}
			var entry = text[start..i];
			start = i + 1;
			var colon = entry.IndexOf(':');
			if (colon > 0)
			{
				yield return (entry[..colon].Trim(), entry[(colon + 1)..].Trim());
			}
		}
	}

	/// <summary>What a SerializedObject or SerializedProperty is known to point at.</summary>
	private abstract record Ctx;

	/// <summary>
	/// A first-party class or struct. Polymorphic when the object may be of a
	/// derived class: a UnityEngine.Object (a component, an asset) or a
	/// [SerializeReference] value, which Unity serializes as what it is, not
	/// as what the code declares.
	/// </summary>
	private sealed record SourceCtx(INamedTypeSymbol Type, bool Polymorphic) : Ctx;

	/// <summary>A serialized array or List&lt;T&gt;.</summary>
	private sealed record ListCtx(ITypeSymbol Element, bool ByReference, string Description) : Ctx;

	/// <summary>A Unity class (or a key inside one) that the assets serialize.</summary>
	private sealed record UnityCtx(string Description, KeyNode Node) : Ctx;

	/// <summary>A value without serialized fields: a number, a string, an enum, an object reference.</summary>
	private sealed record LeafCtx(string Description) : Ctx;

	/// <summary>Not known.</summary>
	private sealed record OpaqueCtx : Ctx
	{
		public static readonly OpaqueCtx Instance = new();
	}

	private sealed record Site(string File, int Line, string Member, string Call, string Problem);

	public static void Run(string root, string? baseRef, List<string> problems)
	{
		var assets = Path.Combine(root, "Assets");
		if (!Directory.Exists(assets))
		{
			return;
		}
		var known = ReadKnown(root, problems);
		var sites = Find(root, problems);
		var listed = known.GroupBy(k => (k.Member, k.Call)).ToDictionary(g => g.Key, g => g.Count());
		var found = sites.GroupBy(s => (s.Member, s.Call)).ToDictionary(g => g.Key, g => g.ToList());
		foreach (var site in found.Values.SelectMany(group => group.Skip(listed.GetValueOrDefault((group[0].Member, group[0].Call)))))
		{
			problems.Add($"{site.File}:{site.Line}: {site.Call} {site.Problem}. FindProperty, FindPropertyRelative and propertyPath use the serialized name, "
				+ "which [FormerlySerializedAs] does not change: rename the path with the field, use nameof(Type.field) where the field is visible, "
				+ $"or add a reviewed line to {KnownPath} saying why the path is right");
		}
		foreach (var ((member, call), count) in listed)
		{
			var have = found.TryGetValue((member, call), out var unresolved) ? unresolved.Count : 0;
			if (have < count)
			{
				problems.Add($"{KnownPath}: {member}\t{call} is listed {count} time(s), but {have} such call(s) fail to resolve; remove the stale line");
			}
		}
		// The list may only shrink: no call may be listed more often than the
		// base listed it. A base without the list allowed nothing, so the
		// commit that brings the check in cannot list a call either.
		if (baseRef != null)
		{
			var baseLines = StyleChecks.ReadGitBaseline(root, baseRef, KnownPath) ?? Array.Empty<string>();
			var previous = ParseKnown(baseLines, $"{baseRef}:{KnownPath}", problems).GroupBy(k => (k.Member, k.Call)).ToDictionary(g => g.Key, g => g.Count());
			foreach (var ((member, call), count) in listed.OrderBy(entry => entry.Key.Member, StringComparer.Ordinal).ThenBy(entry => entry.Key.Call, StringComparer.Ordinal))
			{
				if (count > previous.GetValueOrDefault((member, call)))
				{
					problems.Add($"{KnownPath}: the list grew for {member}\t{call} ({previous.GetValueOrDefault((member, call))} → {count}); "
						+ "it may only shrink: fix the path instead");
				}
			}
		}
	}

	private static List<(string Member, string Call, string Reason)> ReadKnown(string root, List<string> problems)
	{
		var path = Path.Combine(root, KnownPath);
		return ParseKnown(File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>(), KnownPath, problems);
	}

	private static List<(string Member, string Call, string Reason)> ParseKnown(IEnumerable<string> lines, string source, List<string> problems)
	{
		var known = new List<(string, string, string)>();
		foreach (var raw in lines)
		{
			var line = raw.Trim();
			if (line.Length == 0 || line.StartsWith('#'))
			{
				continue;
			}
			var columns = line.Split('\t');
			if (columns.Length != 3 || columns.Any(c => c.Trim().Length == 0))
			{
				problems.Add($"{source}: a line is a member, a tab, the call, a tab and the reason: {line}");
				continue;
			}
			known.Add((columns[0].Trim(), columns[1].Trim(), columns[2].Trim()));
		}
		return known;
	}

	/// <summary>The paths that do not resolve, one site each.</summary>
	private static List<Site> Find(string root, List<string> problems)
	{
		List<string> files;
		List<(string Glob, Regex Regex)> vendored;
		try
		{
			files = GameCode.ProjectFiles(root);
			vendored = GameCode.VendoredGlobs(root).Select(glob => (glob, GameCode.Glob(glob))).ToList();
		}
		catch (InvalidDataException e)
		{
			problems.Add(e.Message);
			return new List<Site>();
		}
		var sources = files.Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.Ordinal))
			.Where(relative => File.Exists(Path.Combine(root, relative))).ToList();
		var firstParty = sources.Where(relative => GameCode.ExclusionReason(root, relative, vendored) == null).ToHashSet(StringComparer.Ordinal);
		var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: new[] { "UNITY_EDITOR" });
		var trees = sources.Select(relative => Sources.Parse(Sources.Read(Path.Combine(root, relative)), options, Path.Combine(root, relative))).ToList();
		var stub = CSharpSyntaxTree.ParseText(Stub, options, StubPath);
		var compilation = CSharpCompilation.Create("SerializedPropertyPaths", trees.Append(stub),
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		var resolver = new Resolver(root, compilation, stub, files, problems);
		var sites = new List<Site>();
		foreach (var tree in trees)
		{
			var relative = CodeModel.Relative(root, tree.FilePath);
			if (!firstParty.Contains(relative))
			{
				continue;
			}
			var text = tree.GetText().ToString();
			if (!text.Contains("FindProperty", StringComparison.Ordinal) && !text.Contains("propertyPath", StringComparison.Ordinal))
			{
				continue;
			}
			sites.AddRange(resolver.Check(tree, relative));
		}
		return sites;
	}

	private sealed class Resolver
	{
		private readonly CSharpCompilation m_compilation;
		private readonly SyntaxTree m_stub;
		private readonly Dictionary<SyntaxTree, SemanticModel> m_models = new();
		private readonly Dictionary<string, KeyNode> m_unityClasses = new(StringComparer.Ordinal);
		// The keys first-party scripts' objects have in the project's assets,
		// by class (the script file's name): only for the fields a Unity or
		// package base class serializes, which the code cannot show.
		private readonly Dictionary<string, KeyNode> m_scriptKeys = new(StringComparer.Ordinal);
		private readonly HashSet<string> m_unityKeys = new(StringComparer.Ordinal);
		private readonly HashSet<string> m_sourceFields = new(StringComparer.Ordinal);
		private readonly ILookup<string, INamedTypeSymbol> m_sourceTypes;
		private readonly Dictionary<SyntaxNode, Ctx> m_cache = new();
		private readonly HashSet<SyntaxNode> m_inProgress = new();
		private ILookup<string, InvocationExpressionSyntax>? m_invocationsByName;
		private readonly Lazy<ILookup<INamedTypeSymbol, INamedTypeSymbol>> m_derived;

		public Resolver(string root, CSharpCompilation compilation, SyntaxTree stub, List<string> projectFiles, List<string> problems)
		{
			m_compilation = compilation;
			m_stub = stub;
			var types = new List<INamedTypeSymbol>();
			Collect(compilation.Assembly.GlobalNamespace, types);
			types.RemoveAll(type => !IsSource(type));
			m_sourceTypes = types.ToLookup(type => type.Name, StringComparer.Ordinal);
			// Each first-party class and interface with every first-party class
			// derived from it or implementing it.
			m_derived = new Lazy<ILookup<INamedTypeSymbol, INamedTypeSymbol>>(() => types
				.SelectMany(type => Bases(type).Select(baseType => (Base: baseType, Derived: type)))
				.ToLookup(pair => pair.Base, pair => pair.Derived, (IEqualityComparer<INamedTypeSymbol>)SymbolEqualityComparer.Default));
			foreach (var type in types)
			{
				foreach (var field in type.GetMembers().OfType<IFieldSymbol>().Where(IsSerialized))
				{
					m_sourceFields.Add(field.Name);
				}
				foreach (var property in type.GetMembers().OfType<IPropertySymbol>().Where(HasSerializedBackingField))
				{
					m_sourceFields.Add(BackingFieldName(property.Name));
				}
			}
			ReadUnityKeys(root, projectFiles, problems);
			ReadUnityFields(root, problems);
		}

		// The reviewed fields of Unity classes the assets do not show (the
		// legacy Animation component, which no asset has any more): each a
		// class, a tab and a path of keys, as Unity writes them.
		private void ReadUnityFields(string root, List<string> problems)
		{
			var path = Path.Combine(root, UnityFieldsPath);
			foreach (var raw in File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>())
			{
				var line = raw.Trim();
				if (line.Length == 0 || line.StartsWith('#'))
				{
					continue;
				}
				var columns = line.Split('\t');
				if (columns.Length != 2 || columns.Any(c => c.Trim().Length == 0))
				{
					problems.Add($"{UnityFieldsPath}: a line is a Unity class, a tab and a serialized path: {line}");
					continue;
				}
				var (name, keys) = (columns[0].Trim(), columns[1].Trim().Split('.'));
				if (!m_unityClasses.TryGetValue(name, out var node))
				{
					node = new KeyNode();
					m_unityClasses[name] = node;
				}
				if (Descend(node, keys) != null)
				{
					problems.Add($"{UnityFieldsPath}: the project's assets already show {name}.{columns[1].Trim()}; remove the line");
					continue;
				}
				foreach (var key in keys)
				{
					m_unityKeys.Add(key);
					node = node.Child(key);
				}
			}
		}

		private static KeyNode? Descend(KeyNode node, IEnumerable<string> keys)
		{
			KeyNode? current = node;
			foreach (var key in keys)
			{
				if (current == null || !current.Children.TryGetValue(key, out current))
				{
					return null;
				}
			}
			return current;
		}

		private IEnumerable<INamedTypeSymbol> Bases(INamedTypeSymbol type)
		{
			for (var current = type.BaseType; current != null && IsSource(current); current = current.BaseType)
			{
				yield return current.OriginalDefinition;
			}
			foreach (var implemented in type.AllInterfaces.Where(IsSource))
			{
				yield return implemented.OriginalDefinition;
			}
		}

		private static void Collect(INamespaceSymbol ns, List<INamedTypeSymbol> types)
		{
			foreach (var member in ns.GetMembers())
			{
				if (member is INamespaceSymbol inner)
				{
					Collect(inner, types);
				}
				else if (member is INamedTypeSymbol type)
				{
					AddWithNested(type, types);
				}
			}
		}

		private static void AddWithNested(INamedTypeSymbol type, List<INamedTypeSymbol> types)
		{
			types.Add(type);
			foreach (var nested in type.GetTypeMembers())
			{
				AddWithNested(nested, types);
			}
		}

		// The keys Unity writes for its own objects: built-in classes by their
		// YAML type name, package scripts by their class (package-scripts.txt).
		// First-party scripts' objects are left out: their fields are the code's.
		private void ReadUnityKeys(string root, List<string> projectFiles, List<string> problems)
		{
			var firstPartyScripts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var meta in projectFiles.Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(".cs.meta", StringComparison.Ordinal)))
			{
				var full = Path.Combine(root, meta);
				if (File.Exists(full) && MetaGuid.Match(File.ReadAllText(full)) is { Success: true } match)
				{
					firstPartyScripts[match.Groups["guid"].Value] = Path.GetFileNameWithoutExtension(meta[..^".meta".Length]);
				}
			}
			var packageScripts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			var packageList = Path.Combine(root, "tools", "namecheck", "package-scripts.txt");
			foreach (var line in File.Exists(packageList) ? File.ReadAllLines(packageList) : Array.Empty<string>())
			{
				var columns = line.Split('\t');
				if (line.Length > 0 && !line.StartsWith('#') && columns.Length >= 2)
				{
					packageScripts[columns[0].Trim()] = Path.GetFileNameWithoutExtension(columns[1].Trim());
				}
			}
			var yaml = projectFiles.Where(path => (path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("ProjectSettings/", StringComparison.Ordinal))
				&& YamlExtensions.Contains(Path.GetExtension(path)));
			foreach (var relative in yaml)
			{
				var full = Path.Combine(root, relative);
				if (!File.Exists(full))
				{
					continue;
				}
				if (FileKeys(full, relative, problems) is not { } classes)
				{
					continue;
				}
				foreach (var (key, keys) in classes)
				{
					var name = key;
					if (key.StartsWith(ScriptPrefix, StringComparison.Ordinal))
					{
						var guid = key[ScriptPrefix.Length..];
						if (firstPartyScripts.TryGetValue(guid, out var own))
						{
							if (!m_scriptKeys.TryGetValue(own, out var ownNode))
							{
								ownNode = new KeyNode();
								m_scriptKeys[own] = ownNode;
							}
							ownNode.Merge(keys);
							continue;
						}
						if (!packageScripts.TryGetValue(guid, out var script))
						{
							continue;
						}
						name = script;
					}
					if (!m_unityClasses.TryGetValue(name, out var node))
					{
						node = new KeyNode();
						m_unityClasses[name] = node;
					}
					node.Merge(keys);
				}
			}
			foreach (var node in m_unityClasses.Values)
			{
				node.AddKeys(m_unityKeys);
			}
		}

		private const string ScriptPrefix = "script:";

		// One YAML file's keys by class (MonoBehaviours by script GUID), read
		// once per file version: the self-test and RenameMembers run the
		// checks many times in one process on files that mostly do not change.
		private static readonly Dictionary<string, (DateTime Written, long Length, Dictionary<string, KeyNode> Classes)> s_fileKeys = new();

		private static Dictionary<string, KeyNode>? FileKeys(string full, string relative, List<string> problems)
		{
			var info = new FileInfo(full);
			lock (s_fileKeys)
			{
				if (s_fileKeys.TryGetValue(full, out var cached) && cached.Written == info.LastWriteTimeUtc && cached.Length == info.Length)
				{
					return cached.Classes;
				}
			}
			List<YamlDocument> documents;
			try
			{
				documents = UnityYaml.Read(full);
			}
			catch (Exception e)
			{
				problems.Add($"{relative}: cannot parse YAML: {e.Message}");
				return null;
			}
			var classes = new Dictionary<string, KeyNode>(StringComparer.Ordinal);
			var unused = new HashSet<string>(StringComparer.Ordinal);
			foreach (var document in documents.Where(d => d.TypeName.Length > 0))
			{
				var key = document.TypeName;
				if (document.ClassId == 114)
				{
					if (UnityYaml.ScriptGuid(document.Child("m_Script")?.Value ?? "") is not { } guid)
					{
						continue;
					}
					key = ScriptPrefix + guid.ToLowerInvariant();
				}
				if (!classes.TryGetValue(key, out var node))
				{
					node = new KeyNode();
					classes[key] = node;
				}
				foreach (var child in document.Children)
				{
					node.Child(child.Key).Absorb(child, unused);
				}
			}
			lock (s_fileKeys)
			{
				s_fileKeys[full] = (info.LastWriteTimeUtc, info.Length, classes);
			}
			return classes;
		}

		private SemanticModel Model(SyntaxTree tree)
		{
			if (!m_models.TryGetValue(tree, out var model))
			{
				model = m_compilation.GetSemanticModel(tree);
				m_models[tree] = model;
			}
			return model;
		}

		private bool IsSource(ISymbol symbol) =>
			symbol.Locations.Any(location => location.IsInSource && location.SourceTree != m_stub);

		private bool IsStub(ISymbol? symbol) =>
			symbol != null && symbol.Locations.Any(location => location.IsInSource && location.SourceTree == m_stub);

		public IEnumerable<Site> Check(SyntaxTree tree, string relative)
		{
			var model = Model(tree);
			foreach (var node in tree.GetRoot().DescendantNodes())
			{
				switch (node)
				{
					case InvocationExpressionSyntax call when ReflectionSites.CalledName(call) is "FindProperty" or "FindPropertyRelative"
						&& call.ArgumentList.Arguments.Count == 1 && IsSerializedPropertyCall(call, model):
					{
						if (model.GetConstantValue(call.ArgumentList.Arguments[0].Expression) is not { HasValue: true, Value: string path })
						{
							// Not a constant: ReflectionSites lists it.
							break;
						}
						var receiver = Receiver(call);
						var start = ReflectionSites.CalledName(call) == "FindProperty"
							? receiver == null ? OpaqueCtx.Instance : RootOf(receiver)
							: receiver == null ? OpaqueCtx.Instance : PropertyOf(receiver);
						if (Walk(start, path) is { } problem)
						{
							var (member, text) = ReflectionSites.Key(call);
							yield return new Site(relative, LineOf(call), member, text, problem);
						}
						break;
					}
					case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.EqualsExpression) || binary.IsKind(SyntaxKind.NotEqualsExpression):
					{
						var (path, other) = IsPropertyPath(binary.Left, model) ? (binary.Left, binary.Right)
							: IsPropertyPath(binary.Right, model) ? (binary.Right, binary.Left) : (null, null);
						if (path != null && model.GetConstantValue(other!) is { HasValue: true, Value: string value }
							&& Walk(RootOfPath(path), value) is { } problem)
						{
							yield return new Site(relative, LineOf(binary), ReflectionSites.MemberOf(binary), ReflectionSites.Compact(binary.ToString()), problem);
						}
						break;
					}
					case SwitchStatementSyntax switchStatement:
					{
						var labels = switchStatement.Sections.SelectMany(section => section.Labels)
							.Select(label => label switch
							{
								CaseSwitchLabelSyntax constant => ((SyntaxNode)label, (SyntaxNode)constant.Value),
								CasePatternSwitchLabelSyntax pattern => (label, pattern.Pattern),
								_ => (label, null),
							});
						foreach (var site in SwitchSites(relative, switchStatement.Expression, labels, model))
						{
							yield return site;
						}
						break;
					}
					case SwitchExpressionSyntax switchExpression:
					{
						var arms = switchExpression.Arms.Select(arm => ((SyntaxNode)arm, (SyntaxNode?)arm.Pattern));
						foreach (var site in SwitchSites(relative, switchExpression.GoverningExpression, arms, model))
						{
							yield return site;
						}
						break;
					}
				}
			}
		}

		private static int LineOf(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

		// The string cases of a switch on a propertyPath, alone or as an
		// element of a tuple (`switch (type.Name, property.propertyPath)`).
		private IEnumerable<Site> SwitchSites(string relative, ExpressionSyntax governing, IEnumerable<(SyntaxNode Label, SyntaxNode? Value)> labels,
			SemanticModel model)
		{
			int index;
			ExpressionSyntax path;
			if (IsPropertyPath(governing, model))
			{
				(index, path) = (-1, governing);
			}
			else if (Strip(governing) is TupleExpressionSyntax tuple && tuple.Arguments.Select(a => a.Expression).ToList() is var elements
				&& elements.FindIndex(element => IsPropertyPath(element, model)) is >= 0 and var found)
			{
				(index, path) = (found, elements[found]);
			}
			else
			{
				yield break;
			}
			var root = RootOfPath(path);
			foreach (var (label, value) in labels)
			{
				var parts = index < 0 ? new[] { value } : TupleElements(value, index);
				foreach (var text in parts.SelectMany(part => Strings(part, model)))
				{
					if (Walk(root, text) is { } problem)
					{
						yield return new Site(relative, LineOf(label), ReflectionSites.MemberOf(label),
							$"switch {(governing is TupleExpressionSyntax ? "" : "(")}{ReflectionSites.Compact(governing.ToString())}{(governing is TupleExpressionSyntax ? "" : ")")} "
								+ ReflectionSites.Compact(label.ToString()), problem);
					}
				}
			}
		}

		// The element at index of each tuple pattern a case matches: a
		// positional pattern, or such patterns joined by `or`
		// (`(_, "a") or (_, "b")`) or in parentheses.
		private static IEnumerable<SyntaxNode?> TupleElements(SyntaxNode? node, int index)
		{
			switch (node)
			{
				case RecursivePatternSyntax { PositionalPatternClause.Subpatterns: var subpatterns } when index < subpatterns.Count:
					yield return subpatterns[index].Pattern;
					break;
				case BinaryPatternSyntax binary when binary.IsKind(SyntaxKind.OrPattern):
					foreach (var element in TupleElements(binary.Left, index).Concat(TupleElements(binary.Right, index)))
					{
						yield return element;
					}
					break;
				case ParenthesizedPatternSyntax parenthesized:
					foreach (var element in TupleElements(parenthesized.Pattern, index))
					{
						yield return element;
					}
					break;
			}
		}

		// The string constants a case matches: a constant, or patterns of them joined by `or`.
		private static IEnumerable<string> Strings(SyntaxNode? node, SemanticModel model)
		{
			switch (node)
			{
				case ExpressionSyntax expression when model.GetConstantValue(expression) is { HasValue: true, Value: string value }:
					yield return value;
					break;
				case ConstantPatternSyntax constant when model.GetConstantValue(constant.Expression) is { HasValue: true, Value: string value }:
					yield return value;
					break;
				case BinaryPatternSyntax binary when binary.IsKind(SyntaxKind.OrPattern):
					foreach (var value in Strings(binary.Left, model).Concat(Strings(binary.Right, model)))
					{
						yield return value;
					}
					break;
				case ParenthesizedPatternSyntax parenthesized:
					foreach (var value in Strings(parenthesized.Pattern, model))
					{
						yield return value;
					}
					break;
			}
		}

		// What a `x.propertyPath` is relative to: the object x was found in
		// (propertyPath is always the full path from it).
		private Ctx RootOfPath(ExpressionSyntax path) =>
			Strip(path) is MemberAccessExpressionSyntax access ? RootOfProperty(access.Expression) : OpaqueCtx.Instance;

		private readonly Dictionary<SyntaxNode, Ctx> m_roots = new();

		private Ctx RootOfProperty(ExpressionSyntax expression)
		{
			if (m_roots.TryGetValue(expression, out var cached))
			{
				return cached;
			}
			m_roots[expression] = OpaqueCtx.Instance;
			var stripped = Strip(expression);
			var model = Model(stripped.SyntaxTree);
			Ctx result = OpaqueCtx.Instance;
			if (stripped is InvocationExpressionSyntax call && Receiver(call) is { } receiver)
			{
				result = ReflectionSites.CalledName(call) switch
				{
					"FindProperty" or "GetIterator" => RootOf(receiver),
					"FindPropertyRelative" or "GetArrayElementAtIndex" or "Copy" => RootOfProperty(receiver),
					_ => OpaqueCtx.Instance,
				};
			}
			else if (stripped is IdentifierNameSyntax && model.GetSymbolInfo(stripped).Symbol is ILocalSymbol local && AssignedOnce(local) is { } value)
			{
				result = RootOfProperty(value);
			}
			m_roots[expression] = result;
			return result;
		}

		private bool IsSerializedPropertyCall(InvocationExpressionSyntax call, SemanticModel model)
		{
			var info = model.GetSymbolInfo(call);
			var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
			if (symbol != null)
			{
				// Bound: Unity's, not a first-party method of the same name.
				return IsStub(symbol);
			}
			// Unbound (the receiver's type is not known): a call of that name
			// on something that is not first-party.
			var receiver = Receiver(call);
			return receiver == null || model.GetTypeInfo(receiver).Type is not { } type || !IsSource(type);
		}

		private bool IsPropertyPath(ExpressionSyntax expression, SemanticModel model)
		{
			if (Strip(expression) is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "propertyPath" } access)
			{
				return false;
			}
			var symbol = model.GetSymbolInfo(access).Symbol;
			return symbol == null ? model.GetTypeInfo(access.Expression).Type is not { } type || !IsSource(type) : IsStub(symbol);
		}

		private static ExpressionSyntax? Receiver(InvocationExpressionSyntax call) => call.Expression switch
		{
			MemberAccessExpressionSyntax access => access.Expression,
			MemberBindingExpressionSyntax when call.Parent is ConditionalAccessExpressionSyntax conditional && conditional.WhenNotNull == call => conditional.Expression,
			_ => null,
		};

		private static ExpressionSyntax Strip(ExpressionSyntax expression)
		{
			while (true)
			{
				switch (expression)
				{
					case ParenthesizedExpressionSyntax parenthesized:
						expression = parenthesized.Expression;
						break;
					case PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression):
						expression = postfix.Operand;
						break;
					default:
						return expression;
				}
			}
		}

		// The problem with a path, or null when it resolves.
		private string? Walk(Ctx start, string path)
		{
			var context = start;
			var segments = path.Split('.');
			for (var i = 0; i < segments.Length; i++)
			{
				var segment = segments[i];
				if (segment.Length == 0)
				{
					return $"has an empty step in \"{path}\"";
				}
				if (segment == "Array")
				{
					if (context is not (ListCtx or OpaqueCtx or UnityCtx { Node.IsSequence: true }))
					{
						return $"steps into \"Array\" of {Describe(context)}, which is not an array";
					}
					if (i + 1 == segments.Length)
					{
						break;
					}
					var next = segments[++i];
					if (next == "size")
					{
						context = new LeafCtx("an array's size");
					}
					else if (ArrayData.IsMatch(next))
					{
						context = Element(context);
					}
					else
					{
						return $"has \"Array.{next}\" in \"{path}\", where Unity has only Array.size and Array.data[i]";
					}
					continue;
				}
				var (stepped, problem) = Step(context, segment);
				if (problem != null)
				{
					return segments.Length == 1 ? problem : $"{problem} (in \"{path}\")";
				}
				context = stepped!;
			}
			return null;
		}

		private (Ctx? Context, string? Problem) Step(Ctx context, string name)
		{
			switch (context)
			{
				case SourceCtx source:
					return Field(source.Type, name, source.Polymorphic);
				case ListCtx list:
					return (null, $"names \"{name}\" in {list.Description}, an array or list: its elements are Array.data[i] (GetArrayElementAtIndex)");
				case UnityCtx unity when unity.Node.Children.TryGetValue(name, out var child):
					return (new UnityCtx($"{unity.Description}.{name}", child), null);
				case UnityCtx unity when unity.Node.Children.Count > 0:
					return (null, $"names \"{name}\", which Unity's {unity.Description} does not serialize in any of the project's assets"
						+ $" (a field of a Unity class that no asset shows goes in {UnityFieldsPath})");
				case LeafCtx leaf:
					return (null, $"names \"{name}\" in {leaf.Description}, which has no serialized fields");
				default:
					return m_sourceFields.Contains(name) || m_unityKeys.Contains(name) || YamlChecks.RootHeaderKeys.Contains(name)
						? (OpaqueCtx.Instance, null)
						: (null, $"names \"{name}\", which is no serialized field of any first-party type and no key Unity writes in the project's assets"
							+ $" (a field of a Unity class that no asset shows goes in {UnityFieldsPath})");
			}
		}

		private (Ctx? Context, string? Problem) Field(INamedTypeSymbol type, string name, bool polymorphic)
		{
			var (context, problem) = DeclaredField(type, name);
			if (problem == null || !polymorphic || !(problem.Contains(NotDeclared, StringComparison.Ordinal) || problem.Contains(NotInBase, StringComparison.Ordinal)))
			{
				return (context, problem);
			}
			// The object may be of a derived class (a PressAction a migration
			// added by its Type): the field may be one of theirs.
			var found = m_derived.Value[type.OriginalDefinition].Select(derived => DeclaredField(derived, name)).Where(result => result.Problem == null)
				.Select(result => result.Context).Distinct().ToList();
			return found.Count switch
			{
				0 => (null, problem + " or of a class derived from it"),
				1 => (found[0], null),
				_ => (OpaqueCtx.Instance, null),
			};
		}

		private (Ctx? Context, string? Problem) DeclaredField(INamedTypeSymbol type, string name)
		{
			for (var current = type; current != null; current = current.BaseType)
			{
				if (!IsSource(current))
				{
					if (YamlChecks.RootHeaderKeys.Contains(name))
					{
						return (OpaqueCtx.Instance, null);
					}
					if (current.TypeKind == TypeKind.Error)
					{
						// A Unity or package base class the check cannot see:
						// its fields are known from the assets, as keys of the
						// class itself or of an object of a first-party class
						// between it and type (RcasRendererFeature's asset
						// shows ScriptableRendererFeature's m_Active). The key
						// found is followed, so a scalar is not an array.
						if (m_unityClasses.TryGetValue(current.Name, out var baseKeys) && baseKeys.Children.TryGetValue(name, out var baseKey))
						{
							return (new UnityCtx($"{current.Name}.{name}", baseKey), null);
						}
						for (var own = type; own != null && !SymbolEqualityComparer.Default.Equals(own, current); own = own.BaseType)
						{
							if (m_scriptKeys.TryGetValue(own.Name, out var ownKeys) && ownKeys.Children.TryGetValue(name, out var ownKey))
							{
								return (new UnityCtx($"{current.Name}.{name}", ownKey), null);
							}
						}
						return (null, $"names \"{name}\", which {Display(type)}{NotInBase}{current.Name} does not serialize in any of the project's assets");
					}
					break;
				}
				foreach (var field in current.GetMembers(name).OfType<IFieldSymbol>())
				{
					if (IsSerialized(field))
					{
						return (TypeOf(field.Type, HasAttribute(field, "SerializeReference")), null);
					}
					return (null, $"names {Display(current)}.{name}, which Unity does not serialize ({NotSerializedBecause(field)})");
				}
				foreach (var property in current.GetMembers().OfType<IPropertySymbol>().Where(HasSerializedBackingField))
				{
					if (BackingFieldName(property.Name) == name)
					{
						return (TypeOf(property.Type, IsReferenceBackingField(property)), null);
					}
				}
				if (current.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault() is { } named)
				{
					return (null, $"names the property {Display(current)}.{named.Name}; Unity serializes fields (an auto-property's [field: SerializeField] is \"{BackingFieldName(named.Name)}\")");
				}
			}
			return (null, $"names \"{name}\"{NotDeclared}{Display(type)}");
		}

		// The problems of a name the type does not have, which a derived
		// class may.
		private const string NotDeclared = ", which is no serialized field of ";
		private const string NotInBase = " does not declare and its base class ";

		private static string NotSerializedBecause(IFieldSymbol field) =>
			field.IsConst ? "const" : field.IsStatic ? "static" : field.IsReadOnly ? "readonly" : HasAttribute(field, "NonSerialized") ? "[NonSerialized]"
			: "not public and without [SerializeField] or [SerializeReference]";

		// A type as the code writes it, with the types it is nested in.
		private static readonly SymbolDisplayFormat s_display = new(
			typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
			genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
			miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

		private static string Display(ITypeSymbol type) => type.ToDisplayString(s_display);

		private static string Describe(Ctx context) => context switch
		{
			SourceCtx source => Display(source.Type),
			ListCtx list => list.Description,
			UnityCtx unity => "Unity's " + unity.Description,
			LeafCtx leaf => leaf.Description,
			_ => "a value",
		};

		private static string BackingFieldName(string property) => $"<{property}>k__BackingField";

		// Unity serializes a public field, and a private one marked
		// [SerializeField] or [SerializeReference] (a [field: SerializeReference]
		// auto-property's backing field is one: Unity's own
		// VisualElementAsset.m_SerializedData carries [SerializeReference] alone).
		private static bool IsSerialized(IFieldSymbol field) =>
			!field.IsStatic && !field.IsConst && !field.IsReadOnly && !HasAttribute(field, "NonSerialized")
			&& (field.DeclaredAccessibility == Accessibility.Public || HasAttribute(field, "SerializeField") || HasAttribute(field, "SerializeReference"));

		private static bool HasSerializedBackingField(IPropertySymbol property) =>
			!property.IsStatic && property.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax()).OfType<PropertyDeclarationSyntax>()
				.Any(declaration => declaration.AttributeLists.Any(list => list.Target?.Identifier.ValueText == "field"
					&& list.Attributes.Any(attribute => CodeModel.IsAttribute(attribute, "SerializeField") || CodeModel.IsAttribute(attribute, "SerializeReference"))));

		private static bool IsReferenceBackingField(IPropertySymbol property) =>
			property.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax()).OfType<PropertyDeclarationSyntax>()
				.Any(declaration => declaration.AttributeLists.Any(list => list.Target?.Identifier.ValueText == "field"
					&& list.Attributes.Any(attribute => CodeModel.IsAttribute(attribute, "SerializeReference"))));

		private static bool HasAttribute(ISymbol symbol, string name) =>
			symbol.GetAttributes().Any(attribute => attribute.AttributeClass?.Name is { } attributeName
				&& (attributeName == name || attributeName == name + "Attribute"));

		// What a field of this type is: its fields, its elements, or a value.
		private Ctx TypeOf(ITypeSymbol type, bool byReference)
		{
			switch (type)
			{
				case IArrayTypeSymbol array:
					return new ListCtx(array.ElementType, byReference, Display(array));
				case INamedTypeSymbol { IsGenericType: true } list when list.ConstructedFrom.ToDisplayString() == "System.Collections.Generic.List<T>":
					return new ListCtx(list.TypeArguments[0], byReference, Display(list));
				case INamedTypeSymbol named when IsSource(named):
					if (named.TypeKind == TypeKind.Enum)
					{
						return new LeafCtx($"the enum {Display(named)}");
					}
					return IsObjectReference(named) ? new LeafCtx($"a reference to a {Display(named)}") : new SourceCtx(named, byReference);
				case INamedTypeSymbol named when IsStub(named):
					return new LeafCtx($"a reference to a {named.Name}");
				case { SpecialType: SpecialType.System_Object } when byReference:
					// [SerializeReference] object: a value of any serializable class.
					return OpaqueCtx.Instance;
				case { SpecialType: not SpecialType.None }:
					return new LeafCtx($"a {Display(type)}");
				default:
					// A Unity value (Vector3, AnimationCurve, UnityEvent) or a
					// Unity object reference: not told apart without Unity.
					return OpaqueCtx.Instance;
			}
		}

		// A first-party type Unity serializes as a reference, not inline.
		private bool IsObjectReference(INamedTypeSymbol type)
		{
			for (var current = type.BaseType; current != null; current = current.BaseType)
			{
				if (!IsSource(current))
				{
					// The stub's Object, or a Unity class the check cannot see
					// (UIBehaviour, TMP_Text): a [Serializable] class derives
					// from neither.
					return current.TypeKind == TypeKind.Error || IsStub(current);
				}
			}
			return false;
		}

		// What a whole object is, from its static type.
		private Ctx ObjectType(ITypeSymbol? type)
		{
			switch (type)
			{
				case INamedTypeSymbol named when IsSource(named):
					return new SourceCtx(named, true);
				case INamedTypeSymbol named when GeneralObjectTypes.Contains(named.Name) && (IsStub(named) || named.TypeKind == TypeKind.Error):
					return OpaqueCtx.Instance;
				case INamedTypeSymbol named when (named.TypeKind == TypeKind.Error || IsStub(named)) && m_unityClasses.TryGetValue(named.Name, out var node):
					return new UnityCtx(named.Name, node);
				default:
					return OpaqueCtx.Instance;
			}
		}

		private Ctx ObjectNamed(string name)
		{
			var candidates = m_sourceTypes[name].Where(type => type.Arity == 0).ToList();
			if (candidates.Count == 1)
			{
				return new SourceCtx(candidates[0], true);
			}
			return candidates.Count == 0 && m_unityClasses.TryGetValue(name, out var node) ? new UnityCtx(name, node) : OpaqueCtx.Instance;
		}

		private Ctx Element(Ctx context) => context switch
		{
			ListCtx list => TypeOf(list.Element, list.ByReference),
			UnityCtx { Node.Element: { } element } unity => new UnityCtx(unity.Description + "[]", element),
			_ => OpaqueCtx.Instance,
		};

		private Ctx Cached(SyntaxNode node, Func<Ctx> compute)
		{
			if (m_cache.TryGetValue(node, out var cached))
			{
				return cached;
			}
			if (!m_inProgress.Add(node))
			{
				return OpaqueCtx.Instance;
			}
			try
			{
				var result = compute();
				m_cache[node] = result;
				return result;
			}
			finally
			{
				m_inProgress.Remove(node);
			}
		}

		// The object a SerializedObject expression serializes.
		private Ctx RootOf(ExpressionSyntax expression) => Cached(expression, () =>
		{
			var stripped = Strip(expression);
			var model = Model(stripped.SyntaxTree);
			switch (stripped)
			{
				case BaseObjectCreationExpressionSyntax { ArgumentList.Arguments.Count: > 0 } creation
					when IsStub(model.GetTypeInfo(creation).Type) && model.GetTypeInfo(creation).Type?.Name == "SerializedObject":
					return ObjectOf(creation.ArgumentList!.Arguments[0].Expression);
				case ConditionalExpressionSyntax conditional:
					return Same(RootOf(conditional.WhenTrue), RootOf(conditional.WhenFalse));
			}
			var symbol = model.GetSymbolInfo(stripped).Symbol;
			if (symbol is IPropertySymbol { Name: "serializedObject" } property && IsStub(property))
			{
				return EditedType(stripped);
			}
			return Followed(stripped, symbol, RootOf);
		});

		// The object an Object expression is.
		private Ctx ObjectOf(ExpressionSyntax expression) => Cached(expression, () =>
		{
			var stripped = Strip(expression);
			var model = Model(stripped.SyntaxTree);
			if (stripped is InvocationExpressionSyntax call
				&& ReflectionSites.CalledName(call) is "GetComponent" or "GetComponentInChildren" or "GetComponentInParent" or "AddComponent")
			{
				var arguments = call.ArgumentList.Arguments;
				if (arguments.Count > 0 && Strip(arguments[0].Expression) is TypeOfExpressionSyntax typeOf)
				{
					return ObjectType(model.GetTypeInfo(typeOf.Type).Type);
				}
				if (arguments.Count > 0 && model.GetConstantValue(arguments[0].Expression) is { HasValue: true, Value: string name })
				{
					return ObjectNamed(name.Contains('.') ? name[(name.LastIndexOf('.') + 1)..] : name);
				}
			}
			if (stripped is ConditionalExpressionSyntax conditional)
			{
				return Same(ObjectOf(conditional.WhenTrue), ObjectOf(conditional.WhenFalse));
			}
			var typed = ObjectType(model.GetTypeInfo(stripped).Type);
			if (typed is not OpaqueCtx)
			{
				return typed;
			}
			return Followed(stripped, model.GetSymbolInfo(stripped).Symbol, ObjectOf);
		});

		// What a SerializedProperty expression points at.
		private Ctx PropertyOf(ExpressionSyntax expression) => Cached(expression, () =>
		{
			var stripped = Strip(expression);
			var model = Model(stripped.SyntaxTree);
			if (stripped is InvocationExpressionSyntax call && Receiver(call) is { } receiver)
			{
				switch (ReflectionSites.CalledName(call))
				{
					case "FindProperty" or "FindPropertyRelative" when call.ArgumentList.Arguments.Count == 1:
						if (model.GetConstantValue(call.ArgumentList.Arguments[0].Expression) is not { HasValue: true, Value: string path })
						{
							return OpaqueCtx.Instance;
						}
						var start = ReflectionSites.CalledName(call) == "FindProperty" ? RootOf(receiver) : PropertyOf(receiver);
						return Resolve(start, path);
					case "GetArrayElementAtIndex":
						return Element(PropertyOf(receiver));
					case "Copy":
						return PropertyOf(receiver);
				}
				return OpaqueCtx.Instance;
			}
			if (stripped is ConditionalExpressionSyntax conditional)
			{
				return Same(PropertyOf(conditional.WhenTrue), PropertyOf(conditional.WhenFalse));
			}
			return Followed(stripped, model.GetSymbolInfo(stripped).Symbol, PropertyOf);
		});

		// What a path leads to, for the calls that go on from it; a path that
		// does not resolve is reported where it is written, and leads nowhere.
		private Ctx Resolve(Ctx start, string path)
		{
			var context = start;
			var segments = path.Split('.');
			for (var i = 0; i < segments.Length; i++)
			{
				if (segments[i] == "Array" && i + 1 < segments.Length)
				{
					context = ArrayData.IsMatch(segments[++i]) ? Element(context) : new LeafCtx("an array's size");
					continue;
				}
				var (stepped, problem) = Step(context, segments[i]);
				if (problem != null)
				{
					return OpaqueCtx.Instance;
				}
				context = stepped!;
			}
			return context;
		}

		private static Ctx Same(Ctx a, Ctx b) => a.Equals(b) ? a : OpaqueCtx.Instance;

		// A custom editor's serializedObject: the type its [CustomEditor] names.
		private Ctx EditedType(SyntaxNode node)
		{
			if (node.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault() is not { } declaration
				|| Model(node.SyntaxTree).GetDeclaredSymbol(declaration) is not { } editor)
			{
				return OpaqueCtx.Instance;
			}
			var targets = editor.GetAttributes()
				.Where(attribute => IsStub(attribute.AttributeClass) && attribute.AttributeClass!.Name == "CustomEditor")
				.Select(attribute => attribute.ConstructorArguments.FirstOrDefault().Value as ITypeSymbol)
				.ToList();
			return targets.Count == 1 && targets[0] != null ? ObjectType(targets[0]) : OpaqueCtx.Instance;
		}

		// A local assigned once (at its declaration), or a parameter every
		// call passes the same thing: what that is.
		private Ctx Followed(ExpressionSyntax expression, ISymbol? symbol, Func<ExpressionSyntax, Ctx> of)
		{
			if (expression is not IdentifierNameSyntax)
			{
				return OpaqueCtx.Instance;
			}
			switch (symbol)
			{
				case ILocalSymbol local when AssignedOnce(local) is { } value:
					return of(value);
				case IParameterSymbol parameter when parameter.RefKind == RefKind.None:
					return Passed(parameter, of);
				default:
					return OpaqueCtx.Instance;
			}
		}

		private ExpressionSyntax? AssignedOnce(ILocalSymbol local)
		{
			if (local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not VariableDeclaratorSyntax { Initializer.Value: { } value } declarator)
			{
				return null;
			}
			var scope = declarator.Ancestors().FirstOrDefault(a => a is BlockSyntax or ArrowExpressionClauseSyntax or SwitchSectionSyntax) ?? declarator.SyntaxTree.GetRoot();
			var model = Model(declarator.SyntaxTree);
			foreach (var name in scope.DescendantNodes().OfType<IdentifierNameSyntax>().Where(n => n.Identifier.ValueText == local.Name))
			{
				var written = name.Parent switch
				{
					AssignmentExpressionSyntax assignment => assignment.Left == name,
					ArgumentSyntax argument => !argument.RefKindKeyword.IsKind(SyntaxKind.None),
					PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax => true,
					_ => false,
				};
				if (written && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(name).Symbol, local))
				{
					return null;
				}
			}
			return value;
		}

		private Ctx Passed(IParameterSymbol parameter, Func<ExpressionSyntax, Ctx> of)
		{
			if (parameter.ContainingSymbol is not IMethodSymbol method || method.MethodKind is not (MethodKind.Ordinary or MethodKind.Constructor)
				|| !IsSource(method))
			{
				return OpaqueCtx.Instance;
			}
			m_invocationsByName ??= m_compilation.SyntaxTrees.Where(tree => tree != m_stub)
				.SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
				.ToLookup(ReflectionSites.CalledName, StringComparer.Ordinal);
			Ctx? result = null;
			foreach (var call in m_invocationsByName[method.Name])
			{
				var model = Model(call.SyntaxTree);
				if (!SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(call).Symbol?.OriginalDefinition, method.OriginalDefinition))
				{
					continue;
				}
				var argument = call.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == parameter.Name)
					?? (parameter.Ordinal < call.ArgumentList.Arguments.Count && call.ArgumentList.Arguments[parameter.Ordinal].NameColon == null
						? call.ArgumentList.Arguments[parameter.Ordinal] : null);
				if (argument == null)
				{
					return OpaqueCtx.Instance;
				}
				var passed = of(argument.Expression);
				if (passed is OpaqueCtx || (result != null && !result.Equals(passed)))
				{
					return OpaqueCtx.Instance;
				}
				result = passed;
			}
			return result ?? OpaqueCtx.Instance;
		}
	}
}
