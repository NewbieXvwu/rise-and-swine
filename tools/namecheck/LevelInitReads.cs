using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// A baked level (Assets/Editor/LevelBake) stores the level's values in a
/// record's prefab, so its components already have them when they initialize.
/// The binary loader copies the template, places it, and only then sets the
/// level's values (ObjectDeserializer), so the same components initialize with
/// the template's values. Every read of a member the level data sets, in code
/// Unity runs before that point, is a place where the two loaders can differ.
/// They are listed in a reviewed snapshot (expected/level-init-reads.txt);
/// the level baker note says why each one is safe or what it needs.
///
/// Code that runs before the level's values: Awake, OnEnable, OnDisable (a
/// value the data sets can disable a component), OnDestroy,
/// OnAfterDeserialize and OnTransformParentChanged of every component on a
/// level template or named by the level data (the declaration Unity calls,
/// the most derived one), followed into the game's methods, property
/// accessors and constructors they call: a base.X() call into the base
/// class's body, a virtual call on the component itself into the override
/// its type runs, and one on another object into every override there is.
/// Lambdas and anonymous methods are followed as if they ran then, since the
/// checker cannot tell one that runs at once from one stored for later; a
/// method group passed as a delegate is not. Constructors and field
/// initializers run before Unity deserializes the object, so they see neither
/// value. Both loaders set LevelLoader's loading flag while they create a
/// level, so a branch that runs only when LevelLoader.IsLoadingLevel() is
/// false is not followed. A read through `this` reads the component's own
/// value; a read through another reference reads another component, either of
/// the same record (the same difference) or of a record loaded before (no
/// difference), and is marked "other". A name the checker cannot bind (a
/// receiver from Unity's API it does not model) is listed when it is the name
/// of a member the data sets, marked "unbound".
///
/// A property the level data sets runs its setter in the binary loader, and
/// only in the bake for a baked level; the setters that do more than an auto
/// property are listed too, with the fields they write on their object, also
/// through the methods and setters they call there, which then count as set
/// by the level data.
/// </summary>
internal static class LevelInitReads
{
	public const string Category = "level-init-reads";

	private static readonly string[] EntryMethods = { "Awake", "OnEnable", "OnDisable", "OnDestroy", "OnAfterDeserialize", "OnTransformParentChanged" };

	// Package scripts on level templates, by m_Script GUID. The checker cannot
	// read package source, so each one says why its initializers cannot see a
	// value the level data sets; any other script it cannot follow is a
	// problem.
	private static readonly Dictionary<string, string> ExemptPackageScripts = new(StringComparer.Ordinal)
	{
		// com.unity.render-pipelines.universal/Runtime/UniversalAdditionalCameraData.cs
		["a79441f348de89743a2939f4d699eac1"] = "URP's UniversalAdditionalCameraData, on the camera since the URP migration: its initializers " +
			"(OnAfterDeserialize, OnDestroy) read only its own fields and the Camera's type; the level data, older than URP, sets none of its " +
			"fields, and the Camera values it sets are engine values both loaders set after the camera woke",
	};

	private const string UnityStub = @"
namespace UnityEngine
{
	public class Object
	{
		public string name;
		public static T FindObjectOfType<T>() { return default(T); }
		public static T FindAnyObjectByType<T>() { return default(T); }
		public static T FindFirstObjectByType<T>() { return default(T); }
		public static T[] FindObjectsOfType<T>() { return null; }
		public static T[] FindObjectsByType<T>() { return null; }
		public static T Instantiate<T>(T original) { return original; }
	}
	public class Component : Object
	{
		public Transform transform { get { return null; } }
		public GameObject gameObject { get { return null; } }
		public T GetComponent<T>() { return default(T); }
		public T GetComponentInChildren<T>() { return default(T); }
		public T GetComponentInChildren<T>(bool includeInactive) { return default(T); }
		public T GetComponentInParent<T>() { return default(T); }
		public T[] GetComponents<T>() { return null; }
		public T[] GetComponentsInChildren<T>() { return null; }
		public T[] GetComponentsInChildren<T>(bool includeInactive) { return null; }
		public bool TryGetComponent<T>(out T component) { component = default(T); return false; }
	}
	public class Behaviour : Component { public bool enabled; }
	public class MonoBehaviour : Behaviour { }
	public class Transform : Component
	{
		public Transform parent;
		public Transform root;
		public Transform Find(string name) { return null; }
		public Transform GetChild(int index) { return null; }
	}
	public class GameObject : Object
	{
		public Transform transform { get { return null; } }
		public T GetComponent<T>() { return default(T); }
		public T GetComponentInChildren<T>() { return default(T); }
		public T GetComponentInChildren<T>(bool includeInactive) { return default(T); }
		public T[] GetComponentsInChildren<T>() { return null; }
		public T[] GetComponentsInChildren<T>(bool includeInactive) { return null; }
	}
}";

	// Types are named without their namespace, as the rest of the name
	// checker does: a component moved into a namespace keeps its reviewed
	// snapshot lines.
	private static readonly SymbolDisplayFormat TypeFormat = new(
		typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
		genericsOptions: SymbolDisplayGenericsOptions.None);

	public static void Run(string root, CodeModel model, Config config, ObjectDataCheck data, List<string> problems, bool updateSnapshots, TextWriter? report)
	{
		// Every namespace the game declares is imported everywhere, so a
		// reference to a type that moved into a namespace still binds when the
		// file that uses it has no using for it yet (Unity resolves the moved
		// type the same way once the using is added). A file's own namespace
		// and the global namespace still come first.
		var usings = string.Concat(model.Types.Select(t => t.Namespace).Where(ns => ns.Length > 0).Distinct()
			.OrderBy(ns => ns, StringComparer.Ordinal).Select(ns => "global using " + ns + ";\n"));
		var compilation = CSharpCompilation.Create(
			"LevelInitReads",
			model.SyntaxTrees
				.Append(CSharpSyntaxTree.ParseText(UnityStub, path: "<LevelInitReadsStub>"))
				.Append(CSharpSyntaxTree.ParseText(usings, path: "<LevelInitReadsUsings>")),
			new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		// What the level data sets, by declaring type and name, plus the fields
		// the setters of the properties it sets write.
		var set = data.SetMembers.Values.Select(m => (Normalize(m.Declaring.NameWithoutNamespace), m.Name)).ToHashSet();
		var lines = new SortedDictionary<string, (string Path, int Line)>(StringComparer.Ordinal);
		var walker = new Walker(compilation, set, data.SetMembers.Keys.Select(key => key.Name).ToHashSet(StringComparer.Ordinal));
		foreach (var member in data.SetMembers.Values.Where(m => m.IsProperty).OrderBy(m => m.Declaring.FullName, StringComparer.Ordinal).ThenBy(m => m.Name, StringComparer.Ordinal))
		{
			var type = compilation.GetTypeByMetadataName(MetadataName(member.Declaring));
			var property = type?.GetMembers(member.Name).OfType<IPropertySymbol>().FirstOrDefault();
			var setter = property?.SetMethod;
			if (setter == null || setter.DeclaringSyntaxReferences.Length == 0 || IsAuto(property!))
			{
				continue;
			}
			var effects = walker.SetterEffects(setter);
			foreach (var field in effects.Fields)
			{
				set.Add((Normalize(field.ContainingType.ToDisplayString(TypeFormat)), field.Name));
			}
			var location = setter.Locations[0].GetLineSpan();
			lines[$"set {Display(type!)}.{member.Name}: {(effects.Summary.Count == 0 ? "no effect" : string.Join(", ", effects.Summary))}"] =
				(CodeModel.Relative(root, location.Path), location.StartLinePosition.Line + 1);
		}

		var types = EntryTypes(root, model, data, problems, out var exempt);
		var table = new List<(string Type, string Source, string Members, string Entries, int Reads)>();
		foreach (var (modelType, source) in types.OrderBy(t => t.Key.FullName, StringComparer.Ordinal).Select(t => (t.Key, t.Value)))
		{
			var type = compilation.GetTypeByMetadataName(MetadataName(modelType));
			if (type == null)
			{
				problems.Add($"{modelType.FilePath}: {Category}: Roslyn cannot find {modelType.FullName}");
				continue;
			}
			var unseen = type.BaseType;
			while (unseen != null && unseen.TypeKind != TypeKind.Error)
			{
				unseen = unseen.BaseType;
			}
			if (unseen != null)
			{
				problems.Add($"{modelType.FilePath}: {Category}: {Display(type)} derives from {unseen.Name}, which the checker cannot see, so it cannot tell what Unity runs when the component initializes");
				continue;
			}
			var entries = new List<string>();
			int reads = 0;
			foreach (var name in EntryMethods)
			{
				var entry = MostDerived(type, name);
				if (entry == null)
				{
					continue;
				}
				if (entry.DeclaringSyntaxReferences.Length == 0)
				{
					problems.Add($"{modelType.FilePath}: {Category}: {Display(type)}.{name} is declared in {Display(entry.ContainingType)}, which has no source the checker can read");
					continue;
				}
				entries.Add(name);
				foreach (var hit in walker.Reads(type, entry))
				{
					reads++;
					lines[$"read {Display(type)}.{name}: {hit.Member} ({hit.Receiver}) in {hit.Method}"] = (hit.Path, hit.Line);
				}
			}
			var members = data.SetMembers.Values.Where(m => m.Components.Contains(modelType.FullName)).Select(m => m.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
			table.Add((modelType.FullName, source, members.Count == 0 ? "-" : string.Join(", ", members), entries.Count == 0 ? "-" : string.Join(", ", entries), reads));
		}

		if (report != null)
		{
			report.WriteLine("| Component | In level data as | Members the data sets | Initializers | Reads of set members |");
			report.WriteLine("|---|---|---|---|---|");
			foreach (var row in table)
			{
				report.WriteLine($"| {row.Type} | {row.Source} | {row.Members} | {row.Entries} | {row.Reads} |");
			}
			report.WriteLine();
			foreach (var guid in exempt.OrderBy(g => g, StringComparer.Ordinal))
			{
				report.WriteLine($"Exempt package script {guid}: {ExemptPackageScripts[guid]}.");
			}
			report.WriteLine();
			foreach (var line in lines.Keys)
			{
				report.WriteLine(line);
			}
		}

		var path = config.ExpectedPath(Category);
		if (updateSnapshots)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			var header = "# Generated by `dotnet run --project tools/namecheck -- --update-snapshots`.\n" +
						 "# Initializer reads of members the level data sets, and the setters it runs (LevelInitReads).\n" +
						 "# A baked level's components see these values earlier than the binary loader's; each is reviewed\n" +
						 "# in .agents/notes/implemented/architecture/2026-12-04-level-baker-pilot.md. Keep sorted.\n";
			File.WriteAllText(path, header + string.Concat(lines.Keys.Select(line => line + "\n")), new System.Text.UTF8Encoding(false));
			return;
		}
		var expected = config.Expected(Category);
		foreach (var (line, where) in lines)
		{
			if (!expected.Contains(line))
			{
				problems.Add($"{where.Path}: {Category}: \"{line}\" is new; review it for baked levels and add it to tools/namecheck/expected/{Category}.txt (line {where.Line})");
			}
		}
		foreach (var line in expected.OrderBy(l => l, StringComparer.Ordinal))
		{
			if (!lines.ContainsKey(line))
			{
				problems.Add($"tools/namecheck/expected/{Category}.txt: \"{line}\" is listed but no longer found");
			}
		}
	}

	// The game's component types a level can create: every MonoBehaviour on
	// the templates of the level loaders (and the prefabs nested in them),
	// and every component type the level data names (it adds the ones a
	// template lacks). A script on a template that is no game type is a
	// problem unless it is an exempt package script (exempt).
	private static Dictionary<ModelType, string> EntryTypes(string root, CodeModel model, ObjectDataCheck data, List<string> problems, out SortedSet<string> exempt)
	{
		var types = new Dictionary<ModelType, string>();
		var found = new SortedSet<string>(StringComparer.Ordinal);
		exempt = found;
		var prefabs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var meta in Directory.EnumerateFiles(Path.Combine(root, "Assets"), "*.prefab.meta", SearchOption.AllDirectories))
		{
			foreach (var line in File.ReadLines(meta))
			{
				if (line.StartsWith("guid: ", StringComparison.Ordinal))
				{
					prefabs[line[6..].Trim()] = meta[..^5];
					break;
				}
			}
		}
		var visited = new HashSet<string>(StringComparer.Ordinal);
		void Visit(string prefab)
		{
			if (!visited.Add(prefab))
			{
				return;
			}
			foreach (var document in UnityYaml.Read(prefab))
			{
				if (document.ClassId == 114 && document.Child("m_Script")?.Value is { } script)
				{
					var scriptGuid = UnityYaml.ScriptGuid(script);
					if (scriptGuid != null && model.GuidToScript.TryGetValue(scriptGuid, out var scriptPath) && model.TypeForScript(scriptPath) is { } type)
					{
						types.TryAdd(type, "template");
					}
					else if (scriptGuid != null && ExemptPackageScripts.ContainsKey(scriptGuid))
					{
						found.Add(scriptGuid);
					}
					else
					{
						problems.Add($"{CodeModel.Relative(root, prefab)}: {Category}: a component of this level template has a script ({scriptGuid ?? "none"}) that is no game type the checker can follow; exempt a package script in LevelInitReads.ExemptPackageScripts with the reason its initializers cannot see the level's values (line {document.Line})");
					}
				}
				else if (document.ClassId == 1001 && document.Child("m_SourcePrefab")?.Value is { } source &&
					UnityYaml.ScriptGuid(source) is { } sourceGuid && prefabs.TryGetValue(sourceGuid, out var sourcePath))
				{
					Visit(sourcePath);
				}
			}
		}
		var levels = Path.Combine(root, "Assets", "Resources", "levels");
		var loaders = Directory.Exists(levels) ? Directory.EnumerateFiles(levels, "*_loader.prefab", SearchOption.AllDirectories) : Enumerable.Empty<string>();
		foreach (var loader in loaders.OrderBy(p => p, StringComparer.Ordinal))
		{
			var list = UnityYaml.Read(loader).Select(d => d.Child("m_prefabs")).FirstOrDefault(n => n != null);
			if (list == null)
			{
				problems.Add($"{CodeModel.Relative(root, loader)}: {Category}: no m_prefabs list");
				continue;
			}
			foreach (var item in list.Items)
			{
				if (UnityYaml.ScriptGuid(item.Value) is not { } guid)
				{
					continue;
				}
				if (prefabs.TryGetValue(guid, out var prefab))
				{
					Visit(prefab);
				}
				else
				{
					problems.Add($"{CodeModel.Relative(root, loader)}: {Category}: template {guid} is no prefab under Assets, so the checker cannot read its components (line {item.Line})");
				}
			}
		}
		foreach (var type in data.NamedComponents.Keys)
		{
			if (!types.ContainsKey(type))
			{
				types[type] = "added by the data";
			}
		}
		return types;
	}

	// The method Unity calls for this message on the type: the most derived
	// parameterless declaration (an override counts as the type's own), with
	// or without source.
	private static IMethodSymbol? MostDerived(INamedTypeSymbol type, string name)
	{
		for (var current = type; current != null; current = current.BaseType)
		{
			var method = current.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(m => !m.IsStatic && m.Parameters.Length == 0);
			if (method != null)
			{
				return method;
			}
		}
		return null;
	}

	private static bool IsAuto(IPropertySymbol property) =>
		property.DeclaringSyntaxReferences.Select(r => r.GetSyntax()).OfType<PropertyDeclarationSyntax>()
			.All(p => p.AccessorList != null && p.AccessorList.Accessors.All(a => a.Body == null && a.ExpressionBody == null));

	private static string Normalize(string fullName) => fullName.Replace('+', '.');

	private static string MetadataName(ModelType type) => type.FullName;

	private static string Display(INamedTypeSymbol type) => type.ToDisplayString(TypeFormat);

	private sealed record Hit(string Member, string Receiver, string Method, string Path, int Line);

	private sealed class Walker
	{
		private readonly CSharpCompilation m_compilation;
		private readonly HashSet<(string Type, string Name)> m_set;
		private readonly HashSet<string> m_names;
		private readonly Dictionary<SyntaxTree, SemanticModel> m_models = new();
		private Dictionary<IMethodSymbol, List<IMethodSymbol>>? m_overrides;

		public Walker(CSharpCompilation compilation, HashSet<(string Type, string Name)> set, HashSet<string> names)
		{
			m_compilation = compilation;
			m_set = set;
			m_names = names;
		}

		public List<Hit> Reads(INamedTypeSymbol type, IMethodSymbol entry)
		{
			var hits = new List<Hit>();
			var visited = new HashSet<(IMethodSymbol, bool)>(new MethodContextComparer());
			Walk(type, entry, own: true, hits, visited, depth: 0);
			return hits;
		}

		// The fields a setter writes on its own object, also through the
		// methods and setters it calls on it, and what else it does.
		public (List<IFieldSymbol> Fields, List<string> Summary) SetterEffects(IMethodSymbol setter)
		{
			var fields = new List<IFieldSymbol>();
			var summary = new SortedSet<string>(StringComparer.Ordinal);
			var visited = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
			void Follow(IMethodSymbol method, int depth)
			{
				if (depth > 8 || !visited.Add(method.OriginalDefinition))
				{
					return;
				}
				foreach (var body in Bodies(method))
				{
					var semantic = Model(body.SyntaxTree);
					foreach (var node in Nodes(body, semantic))
					{
						if (node is SimpleNameSyntax name && semantic.GetSymbolInfo(name).Symbol is { } symbol)
						{
							var (receiverIsThis, write, invoked) = Access(name);
							if (symbol is IFieldSymbol field && !field.IsStatic && write && receiverIsThis)
							{
								fields.Add(field);
								summary.Add("writes " + field.Name);
							}
							else if (symbol is IMethodSymbol called && invoked && called.DeclaringSyntaxReferences.Length > 0)
							{
								summary.Add("calls " + called.ContainingType.Name + "." + called.Name);
								if (receiverIsThis && !called.IsStatic)
								{
									Follow(called, depth + 1);
								}
							}
							else if (symbol is IPropertySymbol property && property.DeclaringSyntaxReferences.Length > 0 && write)
							{
								summary.Add("sets " + property.ContainingType.Name + "." + property.Name);
								if (receiverIsThis && !property.IsStatic && property.SetMethod != null)
								{
									Follow(property.SetMethod, depth + 1);
								}
							}
						}
					}
				}
			}
			Follow(setter, 0);
			return (fields, summary.ToList());
		}

		// Every method in the game that overrides this one, directly or
		// through another override.
		private IEnumerable<IMethodSymbol> Overrides(IMethodSymbol method)
		{
			if (m_overrides == null)
			{
				m_overrides = new Dictionary<IMethodSymbol, List<IMethodSymbol>>(SymbolEqualityComparer.Default);
				var namespaces = new Stack<INamespaceSymbol>();
				namespaces.Push(m_compilation.Assembly.GlobalNamespace);
				var types = new Stack<INamedTypeSymbol>();
				while (namespaces.Count > 0)
				{
					var current = namespaces.Pop();
					foreach (var child in current.GetNamespaceMembers())
					{
						namespaces.Push(child);
					}
					foreach (var type in current.GetTypeMembers())
					{
						types.Push(type);
					}
				}
				while (types.Count > 0)
				{
					var type = types.Pop();
					foreach (var nested in type.GetTypeMembers())
					{
						types.Push(nested);
					}
					foreach (var candidate in type.GetMembers().OfType<IMethodSymbol>().Where(m => m.IsOverride))
					{
						for (var overridden = candidate.OverriddenMethod; overridden != null; overridden = overridden.OverriddenMethod)
						{
							if (!m_overrides.TryGetValue(overridden.OriginalDefinition, out var list))
							{
								m_overrides[overridden.OriginalDefinition] = list = new List<IMethodSymbol>();
							}
							list.Add(candidate);
						}
					}
				}
			}
			return m_overrides.TryGetValue(method.OriginalDefinition, out var found) ? found : Enumerable.Empty<IMethodSymbol>();
		}

		private static bool IsVirtual(IMethodSymbol method) => !method.IsStatic && (method.IsVirtual || method.IsAbstract || method.IsOverride);

		// A call on another object can run any override of what it calls.
		private void WalkOverrides(INamedTypeSymbol entryType, IMethodSymbol method, List<Hit> hits, HashSet<(IMethodSymbol, bool)> visited, int depth)
		{
			if (!IsVirtual(method))
			{
				return;
			}
			foreach (var candidate in Overrides(method))
			{
				Walk(entryType, candidate, own: false, hits, visited, depth + 1);
			}
		}

		private void Walk(INamedTypeSymbol entryType, IMethodSymbol method, bool own, List<Hit> hits, HashSet<(IMethodSymbol, bool)> visited, int depth)
		{
			if (depth > 12 || !visited.Add((method.OriginalDefinition, own)))
			{
				return;
			}
			foreach (var body in Bodies(method))
			{
				var semantic = Model(body.SyntaxTree);
				foreach (var node in Nodes(body, semantic))
				{
					IMethodSymbol? callee = null;
					bool calleeOwn = false;
					if (node is SimpleNameSyntax name)
					{
						var info = semantic.GetSymbolInfo(name);
						var symbol = info.Symbol;
						if (symbol == null && info.CandidateSymbols.IsEmpty && m_names.Contains(name.Identifier.ValueText) &&
							name.Parent is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax && Access(name) is { Invoked: false } unbound &&
							(!unbound.Write || IsReadWrite(name)))
						{
							var location = name.GetLocation().GetLineSpan();
							hits.Add(new Hit("?." + name.Identifier.ValueText, "unbound", $"{Display(method.ContainingType)}.{MethodName(method)}", location.Path, location.StartLinePosition.Line + 1));
							continue;
						}
						if (symbol == null || symbol.IsStatic && symbol is not IMethodSymbol)
						{
							continue;
						}
						var (receiverIsThis, write, invoked) = Access(name);
						bool throughBase = IsThroughBase(name);
						bool memberOwn = own && receiverIsThis;
						switch (symbol)
						{
							case IFieldSymbol field when !field.IsConst:
								if (!write || IsReadWrite(name))
								{
									Record(field, memberOwn, method, name, hits);
								}
								break;
							case IPropertySymbol property:
								foreach (var accessor in new[] { !write || IsReadWrite(name) ? property.GetMethod : null, write ? property.SetMethod : null })
								{
									if (accessor == null)
									{
										continue;
									}
									if (SymbolEqualityComparer.Default.Equals(accessor, property.GetMethod))
									{
										Record(property, memberOwn, method, name, hits);
									}
									// base.P runs the base class's accessor, not the override.
									Walk(entryType, throughBase ? accessor : Resolve(entryType, accessor, memberOwn), memberOwn, hits, visited, depth + 1);
									if (!memberOwn)
									{
										WalkOverrides(entryType, accessor, hits, visited, depth);
									}
								}
								break;
							case IMethodSymbol invokedMethod when invoked:
								calleeOwn = own && receiverIsThis && !invokedMethod.IsStatic;
								// base.M() runs the base class's body, not the override.
								callee = throughBase ? invokedMethod : Resolve(entryType, invokedMethod, calleeOwn);
								if (!calleeOwn)
								{
									WalkOverrides(entryType, invokedMethod, hits, visited, depth);
								}
								break;
						}
					}
					else if (node is BaseObjectCreationExpressionSyntax creation && semantic.GetSymbolInfo(creation).Symbol is IMethodSymbol constructor)
					{
						callee = constructor;
					}
					if (callee != null && callee.DeclaringSyntaxReferences.Length > 0)
					{
						Walk(entryType, callee, calleeOwn, hits, visited, depth + 1);
					}
				}
			}
		}

		// A virtual call on the component itself runs the most derived override
		// on the component's type.
		private static IMethodSymbol Resolve(INamedTypeSymbol entryType, IMethodSymbol method, bool own)
		{
			if (!own || !(method.IsVirtual || method.IsAbstract || method.IsOverride))
			{
				return method;
			}
			for (var current = entryType; current != null; current = current.BaseType)
			{
				foreach (var candidate in current.GetMembers(method.Name).OfType<IMethodSymbol>())
				{
					for (var overridden = candidate; overridden != null; overridden = overridden.OverriddenMethod)
					{
						if (SymbolEqualityComparer.Default.Equals(overridden.OriginalDefinition, method.OriginalDefinition))
						{
							return candidate;
						}
					}
				}
				foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
				{
					foreach (var accessor in new[] { property.GetMethod, property.SetMethod })
					{
						for (var overridden = accessor; overridden != null; overridden = overridden.OverriddenMethod)
						{
							if (SymbolEqualityComparer.Default.Equals(overridden.OriginalDefinition, method.OriginalDefinition))
							{
								return accessor!;
							}
						}
					}
				}
			}
			return method;
		}

		private void Record(ISymbol member, bool own, IMethodSymbol method, SyntaxNode where, List<Hit> hits)
		{
			var type = member.ContainingType;
			if (type == null || !m_set.Contains((Normalize(type.ToDisplayString(TypeFormat)), member.Name)))
			{
				return;
			}
			var location = where.GetLocation().GetLineSpan();
			hits.Add(new Hit($"{Display(type)}.{member.Name}", own ? "own" : "other", $"{Display(method.ContainingType)}.{MethodName(method)}", location.Path, location.StartLinePosition.Line + 1));
		}

		private static string MethodName(IMethodSymbol method) => method.AssociatedSymbol is IPropertySymbol property
			? property.Name + (method.MethodKind == MethodKind.PropertySet ? ".set" : ".get")
			: method.MethodKind == MethodKind.Constructor ? "ctor" : method.Name;

		private SemanticModel Model(SyntaxTree tree)
		{
			if (!m_models.TryGetValue(tree, out var semantic))
			{
				m_models[tree] = semantic = m_compilation.GetSemanticModel(tree);
			}
			return semantic;
		}

		// The code of a method or accessor that runs when it is called.
		private static IEnumerable<SyntaxNode> Bodies(IMethodSymbol method)
		{
			foreach (var reference in method.DeclaringSyntaxReferences)
			{
				switch (reference.GetSyntax())
				{
					case BaseMethodDeclarationSyntax declaration:
						if (declaration is ConstructorDeclarationSyntax { Initializer: { } initializer })
						{
							yield return initializer;
						}
						if (declaration.Body != null)
						{
							yield return declaration.Body;
						}
						if (declaration.ExpressionBody != null)
						{
							yield return declaration.ExpressionBody;
						}
						break;
					case AccessorDeclarationSyntax accessor:
						if (accessor.Body != null)
						{
							yield return accessor.Body;
						}
						if (accessor.ExpressionBody != null)
						{
							yield return accessor.ExpressionBody;
						}
						break;
					case ArrowExpressionClauseSyntax arrow:
						yield return arrow;
						break;
					case LocalFunctionStatementSyntax local:
						if (local.Body != null)
						{
							yield return local.Body;
						}
						if (local.ExpressionBody != null)
						{
							yield return local.ExpressionBody;
						}
						break;
				}
			}
		}

		// The nodes of a body that can run with it while a level loads: those of
		// its lambdas and anonymous methods too (they may run at once), not the
		// bodies of local functions (followed where they are called), nor a
		// branch that needs the loading flag clear.
		private static IEnumerable<SyntaxNode> Nodes(SyntaxNode body, SemanticModel semantic)
		{
			var stack = new Stack<SyntaxNode>();
			stack.Push(body);
			while (stack.Count > 0)
			{
				var node = stack.Pop();
				if (node != body)
				{
					yield return node;
					if (node is LocalFunctionStatementSyntax)
					{
						continue;
					}
				}
				var branch = node as IfStatementSyntax;
				var loading = branch != null ? WhileLoading(branch.Condition, semantic) : null;
				foreach (var child in node.ChildNodes().Reverse())
				{
					if (loading == false && child == branch!.Statement || loading == true && child == branch!.Else)
					{
						continue;
					}
					stack.Push(child);
				}
			}
		}

		// The value of a condition while a level loads, when it is
		// LevelLoader.IsLoadingLevel() or its negation; otherwise null.
		private static bool? WhileLoading(ExpressionSyntax condition, SemanticModel semantic) => condition switch
		{
			ParenthesizedExpressionSyntax parenthesized => WhileLoading(parenthesized.Expression, semantic),
			PrefixUnaryExpressionSyntax not when not.IsKind(SyntaxKind.LogicalNotExpression) => !WhileLoading(not.Operand, semantic),
			InvocationExpressionSyntax invocation when semantic.GetSymbolInfo(invocation).Symbol is IMethodSymbol { Name: "IsLoadingLevel" } method &&
				method.ContainingType.Name == "LevelLoader" => true,
			_ => null,
		};

		// Whether a name is reached through the object itself (no receiver,
		// this or base), written (the left of an assignment, an out argument),
		// and invoked.
		private static (bool ReceiverIsThis, bool Write, bool Invoked) Access(SimpleNameSyntax name)
		{
			ExpressionSyntax access = name;
			bool receiverIsThis = true;
			if (name.Parent is MemberAccessExpressionSyntax member && member.Name == name)
			{
				access = member;
				receiverIsThis = member.Expression is ThisExpressionSyntax or BaseExpressionSyntax;
			}
			else if (name.Parent is MemberBindingExpressionSyntax binding && binding.Name == name)
			{
				access = binding;
				receiverIsThis = false;
			}
			bool write = access.Parent switch
			{
				AssignmentExpressionSyntax assignment => assignment.Left == access,
				ArgumentSyntax argument => argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) || argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword),
				PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax => true,
				_ => false,
			};
			bool invoked = access.Parent is InvocationExpressionSyntax invocation && invocation.Expression == access;
			return (receiverIsThis, write, invoked);
		}

		// Whether a name is reached through base: base.M() and base.P run the
		// base class's member, whatever overrides it.
		private static bool IsThroughBase(SimpleNameSyntax name) =>
			name.Parent is MemberAccessExpressionSyntax member && member.Name == name && member.Expression is BaseExpressionSyntax;

		// A compound assignment, ++/-- or a ref argument reads the old value.
		private static bool IsReadWrite(SimpleNameSyntax name)
		{
			SyntaxNode access = name.Parent is MemberAccessExpressionSyntax member && member.Name == name ? member : name;
			return access.Parent switch
			{
				AssignmentExpressionSyntax assignment => !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression),
				ArgumentSyntax argument => argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword),
				PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax => true,
				_ => false,
			};
		}
	}

	private sealed class MethodContextComparer : IEqualityComparer<(IMethodSymbol Method, bool Own)>
	{
		public bool Equals((IMethodSymbol Method, bool Own) a, (IMethodSymbol Method, bool Own) b) =>
			a.Own == b.Own && SymbolEqualityComparer.Default.Equals(a.Method, b.Method);

		public int GetHashCode((IMethodSymbol Method, bool Own) value) =>
			HashCode.Combine(SymbolEqualityComparer.Default.GetHashCode(value.Method), value.Own);
	}
}
