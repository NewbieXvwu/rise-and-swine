using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace NameCheck;

/// <summary>
/// The H3c verifier (`--former-names`): where Unity data still stores a
/// serialized field under a name that only its [FormerlySerializedAs] keeps
/// readable. The attributes may be deleted only when this finds nothing and
/// reports no problem.
///
/// The code is all C# under Assets (LoadModel: game, Editor and test code,
/// as the Editor compiles it), bound with the semantic model
/// (CodeModel.SymbolCompilation), so types, base classes, partial parts,
/// using aliases and generic arguments resolve as the compiler resolves them.
/// A field is serialized as Unity decides it: an instance field that is not
/// const, readonly or [NonSerialized], and is public or has [SerializeField]
/// or [SerializeReference] (an auto-property's backing field with
/// [field: SerializeField] too); the fields of every base class count.
///
/// Every file under Assets with an extension Unity writes as a serialized
/// asset (SerializedExtensions) must be text YAML (a UTF-8 byte order mark is
/// allowed), else it is a problem; any other file that starts with `%YAML` is
/// read too, test fixtures included. In each (UnityYaml):
/// - a MonoBehaviour document's m_Script must be a script the model knows or
///   a package script (package-scripts.txt), else it is a problem (except in
///   a test fixture that breaks it on purpose). Its keys are matched to the
///   serialized fields of the script's type, by current or former name, and
///   into a field's value: an array or List&lt;T&gt; holds T, any other type
///   holds itself (a generic one with its arguments). Unity's own keys are
///   skipped at the document's root only; a key that matches no field of a
///   type the code declares is a problem unless known-unresolved.txt lists it.
///   Values of engine and library types are Unity's and not read. A field
///   whose value type the model cannot resolve (an open type parameter) is a
///   problem when its value has keys;
/// - [SerializeReference] values are read from references.RefIds with their
///   stored concrete type; a type the code does not declare, from an
///   assembly this tree defines, is a problem;
/// - a PrefabInstance's m_Modifications are resolved to the object they
///   override (Resolve) and their (unquoted) propertyPath walked field by
///   field; a target or segment that cannot be resolved is unresolved and
///   fails the run.
/// A key or a path segment that is not the field's name but one of its
/// former names is a hit.
///
/// Not covered here: AssetBundles are built from these sources (rebuild them
/// after the reserialization); animation curves bind the current names and
/// ignore the attribute (AnimationChecks).
/// </summary>
internal static class FormerNames
{
	public sealed record Hit(string Asset, int Line, string Owner, string Field, string Old, bool Override);

	/// <summary>One [FormerlySerializedAs] as written: where (file, line) and the name.</summary>
	public sealed record Attribute(string File, int Line, string Owner, string Field, string Old);

	public sealed class Result
	{
		public List<Hit> Hits { get; } = new();
		public List<string> Unresolved { get; } = new();
		public int Files { get; set; }
		public int Documents { get; set; }
		public int Modifications { get; set; }
		public int OtherScripts { get; set; }
	}

	// The extensions of the assets Unity serializes; the project forces text.
	private static readonly HashSet<string> SerializedExtensions = new(StringComparer.OrdinalIgnoreCase)
	{
		".prefab", ".unity", ".asset", ".anim", ".controller", ".overrideController", ".mat", ".playable", ".mask",
		".physicMaterial", ".physicsMaterial2D", ".preset", ".signal", ".mixer", ".lighting", ".spriteatlas", ".spriteatlasv2",
		".renderTexture", ".flare", ".guiskin", ".fontsettings", ".terrainlayer", ".brush",
	};

	// The keys at the root of a MonoBehaviour document, and the first segment
	// of a modification's path, that are Unity's, not the script's fields.
	private static readonly HashSet<string> HeaderKeys = new(StringComparer.Ordinal)
	{
		"m_ObjectHideFlags", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset", "m_PrefabParentObject",
		"m_PrefabInternal", "m_GameObject", "m_Enabled", "m_EditorHideFlags", "m_Script", "m_Name", "m_EditorClassIdentifier",
		"serializedVersion",
	};

	// Unity writes a list's or array's elements as "Array.data[i]", with a
	// non-negative integer index.
	private static readonly Regex ArrayData = new(@"^data\[[0-9]+\]$", RegexOptions.CultureInvariant);

	public static int Report(string root, TextWriter output)
	{
		var problems = new List<string>();
		var model = LoadModel(root, problems);
		var result = Find(root, model, problems);
		foreach (var problem in problems)
		{
			output.WriteLine($"problem: {problem}");
		}
		var attributes = Attributes(root, model).Select(a => (a.Owner, a.Field, a.Old)).Distinct()
			.OrderBy(a => a.Owner, StringComparer.Ordinal).ThenBy(a => a.Field, StringComparer.Ordinal).ToList();
		var byAttribute = result.Hits.ToLookup(h => (h.Owner, h.Field, h.Old));
		output.WriteLine($"# Former serialized names still in Unity data");
		output.WriteLine();
		output.WriteLine($"{attributes.Count} [FormerlySerializedAs] names on {attributes.Select(a => (a.Owner, a.Field)).Distinct().Count()} fields; "
			+ $"{result.Files} YAML files, {result.Documents} script documents, {result.Modifications} prefab modifications read; "
			+ $"{result.OtherScripts} documents of package scripts and of scripts a test fixture breaks on purpose not compared.");
		if (problems.Count > 0 || result.Unresolved.Count > 0)
		{
			output.WriteLine($"Cannot tell whether old keys remain: {problems.Count} problems and {result.Unresolved.Count} unresolved modifications (listed). "
				+ $"So far {result.Hits.Count} old keys.");
		}
		else
		{
			output.WriteLine($"{result.Hits.Count} old keys remain ({result.Hits.Count(h => h.Override)} in prefab modifications) for "
				+ $"{byAttribute.Count} names in {result.Hits.Select(h => h.Asset).Distinct().Count()} files; "
				+ $"{attributes.Count(a => !byAttribute.Contains(a))} names have none.");
		}
		output.WriteLine();
		output.WriteLine("| Field | Former name | Keys | Overrides | Files |");
		output.WriteLine("|---|---|---|---|---|");
		foreach (var attribute in attributes)
		{
			var hits = byAttribute[attribute].ToList();
			output.WriteLine($"| {attribute.Owner}.{attribute.Field} | {attribute.Old} | {hits.Count(h => !h.Override)} | {hits.Count(h => h.Override)} | {hits.Select(h => h.Asset).Distinct().Count()} |");
		}
		if (result.Unresolved.Count > 0)
		{
			output.WriteLine();
			output.WriteLine("Unresolved modifications:");
			foreach (var line in result.Unresolved)
			{
				output.WriteLine($"- {line}");
			}
		}
		if (Environment.GetEnvironmentVariable("NAMECHECK_VERBOSE") == "1")
		{
			output.WriteLine();
			foreach (var hit in result.Hits)
			{
				output.WriteLine($"- {hit.Asset}:{hit.Line}: {hit.Owner}.{hit.Field} as {hit.Old}{(hit.Override ? " (override)" : "")}");
			}
		}
		return problems.Count > 0 || result.Hits.Count > 0 || result.Unresolved.Count > 0 ? 1 : 0;
	}

	/// <summary>
	/// The serialized paths that hold a `LegacyPartType` integer
	/// (`--serialized-part-fields`), the input of I2-7b's asset rewrite
	/// (tools/analysis/part_id_assets.py): one row per script (a .cs file under
	/// Assets with a GUID) and path, `script path` then the path from the
	/// script's type to the field, then the field's declaring type and name.
	/// A path segment is a field's name and its former names joined by `|`,
	/// with `[]` after a segment whose field is an array or List&lt;T&gt;;
	/// fields of base classes count, as Unity serializes them. Rows are sorted;
	/// problems go to the error output and fail the run. A [SerializeReference]
	/// field whose value can hold a part field is such a problem: Unity writes
	/// its value in the file's references block, which the rewrite does not read.
	/// </summary>
	public static int PartFieldReport(string root, TextWriter output, TextWriter error)
	{
		var problems = new List<string>();
		var model = LoadModel(root, problems);
		var rows = PartFieldRows(root, model, problems);
		problems.ForEach(problem => error.WriteLine($"namecheck: {problem}"));
		rows.ForEach(output.WriteLine);
		return problems.Count == 0 ? 0 : 1;
	}

	public static List<string> PartFieldRows(string root, CodeModel model, List<string> problems)
	{
		var rows = new List<string>();
		if (model.SymbolCompilation is not { } compilation)
		{
			problems.Add("Assets: no C# to model");
			return rows;
		}
		var enums = SourceTypes(compilation.Assembly.GlobalNamespace)
			.Where(t => t.TypeKind == TypeKind.Enum && t.Name == PartTypeUses.EnumName).ToList();
		if (enums.Count != 1)
		{
			problems.Add($"Assets/Scripts: {enums.Count} enums named {PartTypeUses.EnumName}, expected one");
			return rows;
		}
		var partType = enums[0];
		var sourceTypes = SourceTypes(compilation.Assembly.GlobalNamespace).ToList();
		var managed = new SortedSet<string>(StringComparer.Ordinal);
		foreach (var (_, script) in model.GuidToScript.OrderBy(pair => pair.Value, StringComparer.Ordinal))
		{
			var type = model.TypeForScript(script);
			if (type == null || compilation.GetTypeByMetadataName(type.FullName) is not { } symbol)
			{
				continue;
			}
			var relative = CodeModel.Relative(root, Path.IsPathRooted(script) ? script : Path.Combine(root, script));
			Walk(symbol, "", new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default));

			void Walk(INamedTypeSymbol owner, string prefix, HashSet<ITypeSymbol> open)
			{
				if (!open.Add(owner))
				{
					return; // A type that holds itself: Unity stops there too.
				}
				for (var current = owner; current != null && Declared(current); current = current.BaseType)
				{
					foreach (var field in current.GetMembers().OfType<IFieldSymbol>().Where(Serialized))
					{
						if (Has(field, "SerializeReference"))
						{
							if (HoldsPart(field, partType, sourceTypes, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default)))
							{
								managed.Add($"{relative}: {OwnerName(field.ContainingType)}.{field.Name} is a [SerializeReference] field whose value can hold a {PartTypeUses.EnumName} field, which the part ID rewrite does not reach");
							}
							continue;
						}
						var many = !SymbolEqualityComparer.Default.Equals(ValueType(field.Type), field.Type);
						var segment = prefix + string.Join("|", FormerNamesOf(field).Prepend(field.Name)) + (many ? "[]" : "");
						var value = ValueType(field.Type);
						if (SymbolEqualityComparer.Default.Equals(value, partType))
						{
							rows.Add($"{relative} {segment} {OwnerName(field.ContainingType)}.{field.Name}");
						}
						else if (value is INamedTypeSymbol named && Inline(named))
						{
							Walk(named, segment + ".", open);
						}
					}
				}
				open.Remove(owner);
			}
		}
		problems.AddRange(managed);
		rows.Sort(StringComparer.Ordinal);
		return rows;
	}

	// Whether a value Unity writes for this field can hold a part field: its
	// type's own fields, or for a managed reference ([SerializeReference]) the
	// fields of any type of this code it may hold, a class that derives from
	// it or implements it; and what those hold in turn.
	private static bool HoldsPart(IFieldSymbol field, INamedTypeSymbol partType, List<INamedTypeSymbol> sourceTypes, HashSet<ITypeSymbol> seen)
	{
		var value = ValueType(field.Type);
		if (SymbolEqualityComparer.Default.Equals(value, partType))
		{
			return true;
		}
		var candidates = Has(field, "SerializeReference")
			? sourceTypes.Where(type => Inline(type) && Assignable(type, value))
			: value is INamedTypeSymbol named && Inline(named) ? new[] { named } : Enumerable.Empty<INamedTypeSymbol>();
		foreach (var candidate in candidates)
		{
			if (!seen.Add(candidate))
			{
				continue;
			}
			for (var current = candidate; current != null && Declared(current); current = current.BaseType)
			{
				if (current.GetMembers().OfType<IFieldSymbol>().Where(Serialized).Any(inner => HoldsPart(inner, partType, sourceTypes, seen)))
				{
					return true;
				}
			}
		}
		return false;
	}

	// Whether a managed reference of type `to` may hold a value of `type`.
	private static bool Assignable(INamedTypeSymbol type, ITypeSymbol to)
	{
		if (to.SpecialType == SpecialType.System_Object || type.AllInterfaces.Contains(to, SymbolEqualityComparer.Default))
		{
			return true;
		}
		for (var current = type; current != null; current = current.BaseType)
		{
			if (SymbolEqualityComparer.Default.Equals(current, to))
			{
				return true;
			}
		}
		return false;
	}

	// A value Unity writes inside its owner: a [Serializable] class or struct
	// of this code that is no UnityEngine.Object (its base classes end at
	// object, not at an engine type, which the model leaves unresolved). Any
	// other declared type is written as a reference ({fileID: ...}).
	private static bool Inline(INamedTypeSymbol type)
	{
		if (!Declared(type) || !type.IsSerializable)
		{
			return false;
		}
		for (var current = type.BaseType; current != null; current = current.BaseType)
		{
			if (current.TypeKind == TypeKind.Error)
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>
	/// The code the verifier models: every C# file under Assets (game, Editor
	/// and test code), read as the Editor compiles it (UNITY_EDITOR), because
	/// the Editor writes the assets and an Editor or test object can hold a
	/// game type. The checks' own problems with that wider tree (names that
	/// repeat across test code) are not this tool's; the attribute problems are
	/// reported by Find.
	/// </summary>
	public static CodeModel LoadModel(string root, List<string> problems)
	{
		var own = new List<string>();
		var model = CodeModel.Load(root, own, new[] { "UNITY_EDITOR" }, folder: "Assets");
		problems.AddRange(own.Where(p => p.StartsWith("Assets: missing", StringComparison.Ordinal)));
		return model;
	}

	/// <summary>The relative paths of the source files the model reads: the
	/// only ones whose attributes the verifier vouches for.</summary>
	public static HashSet<string> ModelledSources(string root, CodeModel model) =>
		model.Types.Select(t => CodeModel.Relative(root, Path.IsPathRooted(t.FilePath) ? t.FilePath : Path.Combine(root, t.FilePath)))
			.ToHashSet(StringComparer.Ordinal);

	/// <summary>Every [FormerlySerializedAs] the code applies to a field (an
	/// auto-property's backing field included), once per place it is written:
	/// the list the stripper must agree with.</summary>
	public static List<Attribute> Attributes(string root, CodeModel model)
	{
		var list = new List<Attribute>();
		if (model.SymbolCompilation is not { } compilation)
		{
			return list;
		}
		foreach (var type in SourceTypes(compilation.Assembly.GlobalNamespace))
		{
			foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
			{
				foreach (var attribute in field.GetAttributes().Where(IsFormerlySerializedAs))
				{
					var location = attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation().GetLineSpan();
					if (location == null || attribute.ConstructorArguments.FirstOrDefault().Value is not string old)
					{
						continue;
					}
					list.Add(new Attribute(CodeModel.Relative(root, location.Value.Path), location.Value.StartLinePosition.Line + 1,
						OwnerName(field.ContainingType), FieldName(field), old));
				}
			}
		}
		// Once per place: two variables of one declaration share an attribute.
		return list.GroupBy(a => (a.File, a.Line, a.Old)).Select(g => g.First()).ToList();
	}

	private static IEnumerable<INamedTypeSymbol> SourceTypes(INamespaceSymbol ns)
	{
		foreach (var member in ns.GetMembers())
		{
			if (member is INamespaceSymbol inner)
			{
				foreach (var type in SourceTypes(inner))
				{
					yield return type;
				}
			}
			else if (member is INamedTypeSymbol type && type.Locations.Any(l => l.IsInSource))
			{
				foreach (var nested in WithNested(type))
				{
					yield return nested;
				}
			}
		}
	}

	private static IEnumerable<INamedTypeSymbol> WithNested(INamedTypeSymbol type)
	{
		yield return type;
		foreach (var nested in type.GetTypeMembers().SelectMany(WithNested))
		{
			yield return nested;
		}
	}

	private static bool IsFormerlySerializedAs(AttributeData attribute) =>
		attribute.AttributeClass?.ToDisplayString() == CodeModel.FormerlySerializedAsType;

	private static bool Has(ISymbol symbol, string name) =>
		symbol.GetAttributes().Any(a => a.AttributeClass?.Name == name || a.AttributeClass?.Name == name + "Attribute");

	// Unity's rule for a field it serializes.
	private static bool Serialized(IFieldSymbol field) =>
		!field.IsStatic && !field.IsConst && !field.IsReadOnly && !Has(field, "NonSerialized")
		&& (field.DeclaredAccessibility == Accessibility.Public || Has(field, "SerializeField") || Has(field, "SerializeReference"));

	private static IEnumerable<string> FormerNamesOf(IFieldSymbol field) =>
		field.GetAttributes().Where(IsFormerlySerializedAs).Select(a => a.ConstructorArguments.FirstOrDefault().Value as string).OfType<string>();

	// A type without its namespace, nested types joined with '+' (Thing+Inner).
	private static string OwnerName(INamedTypeSymbol type) =>
		type.ContainingType != null ? OwnerName(type.ContainingType) + "+" + type.Name : type.Name;

	// A field's name as code reads it: an auto-property's backing field is
	// its property.
	private static string FieldName(IFieldSymbol field) => field.AssociatedSymbol?.Name ?? field.Name;

	// The serialized field of a type (or a base class) that Unity stores
	// under key: its name, or one of its former names.
	private static IFieldSymbol? Field(INamedTypeSymbol type, string key)
	{
		for (var current = type; current != null && current.TypeKind != TypeKind.Error; current = current.BaseType)
		{
			foreach (var field in current.GetMembers().OfType<IFieldSymbol>())
			{
				if (Serialized(field) && (field.Name == key || FormerNamesOf(field).Contains(key, StringComparer.Ordinal)))
				{
					return field;
				}
			}
		}
		return null;
	}

	// The type a field's value holds: T for an array or List<T>, else the
	// field's type, substituted when it is a member of a constructed generic.
	private static ITypeSymbol ValueType(ITypeSymbol type) => type switch
	{
		IArrayTypeSymbol array => array.ElementType,
		INamedTypeSymbol named when IsCollection(named) => named.TypeArguments[0],
		_ => type,
	};

	// A serialized array or List<T>, the types Unity writes "Array" paths for.
	private static bool IsCollection(ITypeSymbol type) =>
		type is IArrayTypeSymbol
		|| type is INamedTypeSymbol { IsGenericType: true } named
			&& named.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.List<T>";

	// A type whose fields this code declares (not an engine or library type,
	// not an enum).
	private static bool Declared(ITypeSymbol type) =>
		type is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } named && named.Locations.Any(l => l.IsInSource);

	/// <summary>
	/// Reads every Unity YAML file under Assets, or only those whose relative
	/// path include accepts.
	/// </summary>
	public static Result Find(string root, CodeModel model, List<string> problems, Func<string, bool>? include = null)
	{
		var result = new Result();
		problems.AddRange(model.FormerNameProblems);
		var configProblems = new List<string>();
		var config = Config.Load(root, configProblems);
		problems.AddRange(configProblems.Where(p => p.Contains("package-scripts.txt", StringComparison.Ordinal) || p.Contains("known-unresolved.txt", StringComparison.Ordinal)));
		var compilation = model.SymbolCompilation;
		if (compilation == null)
		{
			problems.Add("Assets: no C# to model");
			return result;
		}
		var assets = Path.Combine(root, "Assets");
		var files = new List<string>();
		foreach (var path in Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
		{
			if (path.EndsWith(".meta", StringComparison.Ordinal) || (include != null && !include(CodeModel.Relative(root, path))))
			{
				continue;
			}
			var yaml = IsUnityYaml(path);
			if (yaml == null)
			{
				problems.Add($"{CodeModel.Relative(root, path)}: cannot read it");
			}
			else if (yaml == true)
			{
				files.Add(path);
			}
			else if (SerializedExtensions.Contains(Path.GetExtension(path)))
			{
				problems.Add($"{CodeModel.Relative(root, path)}: not text YAML, so its keys cannot be checked");
			}
		}
		var assetPaths = AssetGuids(assets);
		// The assemblies this tree defines: Unity's predefined ones and every
		// assembly definition under Assets.
		var ownAssemblies = new HashSet<string>(StringComparer.Ordinal)
		{
			"Assembly-CSharp", "Assembly-CSharp-firstpass", "Assembly-CSharp-Editor", "Assembly-CSharp-Editor-firstpass",
		};
		foreach (var asmdef in Directory.EnumerateFiles(assets, "*.asmdef", SearchOption.AllDirectories))
		{
			try
			{
				using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(asmdef));
				if (document.RootElement.TryGetProperty("name", out var name) && name.GetString() is { } text)
				{
					ownAssemblies.Add(text);
				}
			}
			catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
			{
				problems.Add($"{CodeModel.Relative(root, asmdef)}: cannot read it: {e.Message}");
			}
		}
		var cache = new Dictionary<string, List<YamlDocument>?>(StringComparer.Ordinal);
		List<YamlDocument>? Documents(string path)
		{
			if (!cache.TryGetValue(path, out var documents))
			{
				try
				{
					documents = UnityYaml.Read(path);
				}
				catch (Exception e)
				{
					problems.Add($"{CodeModel.Relative(root, path)}: cannot parse YAML: {e.Message}");
					documents = null;
				}
				cache[path] = documents;
			}
			return documents;
		}
		INamedTypeSymbol? Script(YamlDocument document, string where)
		{
			var fixture = YamlChecks.IsTestFixture(root, Path.Combine(root, where[..where.IndexOf(':')]));
			var value = document.Child("m_Script")?.Value;
			var guid = value == null ? null : UnityYaml.ScriptGuid(value);
			if (guid == null)
			{
				// Stripped objects are skipped before this; anything else
				// without a script GUID ({fileID: 0}) lost its script.
				problems.Add($"{where}: a MonoBehaviour without a script ({value?.Trim() ?? "no m_Script"})");
				return null;
			}
			if (config.PackageScripts.ContainsKey(guid))
			{
				result.OtherScripts++;
				return null;
			}
			var known = model.GuidToScript.TryGetValue(guid, out var path);
			var type = known ? model.TypeForScript(path!) : null;
			var symbol = type == null ? null : compilation.GetTypeByMetadataName(type.FullName);
			if (symbol != null)
			{
				return symbol;
			}
			if (fixture)
			{
				// A test fixture that is broken on purpose (the NameGuards tests
				// prove a missing script is found).
				result.OtherScripts++;
				return null;
			}
			problems.Add(known
				? $"{where}: m_Script {path} declares no type the model knows"
				: $"{where}: m_Script {guid} is no script under Assets and no package script; the component's script is missing");
			return null;
		}

		// A key of a value of type owner (root: a document, where Unity's own
		// keys are skipped).
		void Visit(string relative, INamedTypeSymbol owner, YamlNode node, bool root = false)
		{
			if (node.Key.Length == 0 || root && HeaderKeys.Contains(node.Key))
			{
				return;
			}
			var field = Field(owner, node.Key);
			if (field == null)
			{
				if (!config.KnownUnresolved.ContainsKey((owner.Name, node.Key)))
				{
					problems.Add($"{relative}:{node.Line}: {OwnerName(owner)} has no serialized field {node.Key}; "
						+ "list it in tools/namecheck/known-unresolved.txt if Unity keeps a key no field reads");
				}
				return;
			}
			if (node.Key != field.Name && FormerNamesOf(field).Contains(node.Key, StringComparer.Ordinal))
			{
				result.Hits.Add(new Hit(relative, node.Line, OwnerName(field.ContainingType), FieldName(field), node.Key, Override: false));
			}
			var children = node.Items.Count > 0 ? node.Items.SelectMany(i => i.Children).ToList() : node.Children;
			if (children.Count == 0 || Has(field, "SerializeReference"))
			{
				return; // A scalar, or a managed reference's {rid}, read with references.
			}
			var value = ValueType(field.Type);
			if (value is ITypeParameterSymbol)
			{
				problems.Add($"{relative}:{node.Line}: {OwnerName(owner)}.{FieldName(field)} holds {value.Name}, a type the model cannot resolve here");
				return;
			}
			if (!Declared(value))
			{
				return; // An engine or library type: its keys are Unity's.
			}
			foreach (var child in children)
			{
				Visit(relative, (INamedTypeSymbol)value, child);
			}
		}

		// [SerializeReference] values: Unity writes each object once, under
		// references.RefIds, with its concrete type ({class: Outer/Inner, ns:
		// Ns, asm: Assembly}) and its fields under data.
		void ManagedReferences(string relative, YamlNode references)
		{
			var ids = references.Child("RefIds");
			if (ids == null)
			{
				if (references.Children.Count > 0 || references.Items.Count > 0)
				{
					problems.Add($"{relative}:{references.Line}: managed references in a format other than version 2 (RefIds)");
				}
				return;
			}
			foreach (var item in ids.Items)
			{
				var type = Flow(item.ChildValue("type") ?? "");
				var name = type.GetValueOrDefault("class", "");
				if (name.Length == 0)
				{
					continue; // A null reference.
				}
				var ns = type.GetValueOrDefault("ns", "");
				var full = (ns.Length == 0 ? "" : ns + ".") + name.Replace('/', '+');
				var assembly = type.GetValueOrDefault("asm", "");
				var owner = compilation.GetTypeByMetadataName(full);
				if (owner == null || !owner.Locations.Any(l => l.IsInSource))
				{
					if (ownAssemblies.Contains(assembly))
					{
						problems.Add($"{relative}:{item.Line}: managed reference of type {full} ({assembly}), which the model does not know");
					}
					else
					{
						result.OtherScripts++;
					}
					continue;
				}
				foreach (var node in item.Child("data")?.Children ?? new List<YamlNode>())
				{
					Visit(relative, owner, node);
				}
			}
		}

		// A propertyPath: field names, with "Array.size" and "Array.data[i]"
		// for an array's or List<T>'s size and elements, then the element's
		// fields. A segment that is no field of a type the code declares, or
		// an Array step Unity would not write, is unresolved.
		void WalkPath(string relative, int line, INamedTypeSymbol owner, string path)
		{
			var segments = path.Split('.');
			ITypeSymbol? type = owner;
			for (var i = 0; i < segments.Length; i++)
			{
				var segment = segments[i];
				if (i == 0 && HeaderKeys.Contains(segment))
				{
					return;
				}
				if (type is ITypeParameterSymbol)
				{
					result.Unresolved.Add($"{relative}:{line}: {path}: a value of a type the model cannot resolve");
					return;
				}
				if (segment == "Array")
				{
					if (!IsCollection(type!))
					{
						result.Unresolved.Add($"{relative}:{line}: {path}: Array steps into {type!.ToDisplayString()}, which is not an array or List<T>");
						return;
					}
					if (i + 1 == segments.Length)
					{
						result.Unresolved.Add($"{relative}:{line}: {path}: Array has no size or data[i] after it");
						return;
					}
					var next = segments[++i];
					if (next == "size")
					{
						if (i + 1 < segments.Length)
						{
							result.Unresolved.Add($"{relative}:{line}: {path}: Array.size ends the path");
							return;
						}
						continue;
					}
					if (!ArrayData.IsMatch(next))
					{
						result.Unresolved.Add($"{relative}:{line}: {path}: {next} after Array is no size or data[i] with a non-negative index");
						return;
					}
					type = ValueType(type!);
					continue;
				}
				if (IsCollection(type!))
				{
					result.Unresolved.Add($"{relative}:{line}: {path}: {segment} steps into {type!.ToDisplayString()}, whose elements are Array.data[i]");
					return;
				}
				if (!Declared(type!))
				{
					return; // Into an engine or library value: Unity's keys.
				}
				var field = Field((INamedTypeSymbol)type!, segment);
				if (field == null)
				{
					result.Unresolved.Add($"{relative}:{line}: {path}: {OwnerName((INamedTypeSymbol)type!)} has no serialized field {segment}");
					return;
				}
				if (segment != field.Name && FormerNamesOf(field).Contains(segment, StringComparer.Ordinal))
				{
					result.Hits.Add(new Hit(relative, line, OwnerName(field.ContainingType), FieldName(field), segment, Override: true));
				}
				type = field.Type;
			}
		}

		foreach (var file in files)
		{
			var documents = Documents(file);
			if (documents == null)
			{
				continue;
			}
			result.Files++;
			var relative = CodeModel.Relative(root, file);
			foreach (var document in documents)
			{
				if (document.TypeName == "MonoBehaviour")
				{
					if (document.Child("m_CorrespondingSourceObject")?.Value is { } source && UnityYaml.FileIdOf(source) is not null and not 0
						&& document.Child("m_Script") == null)
					{
						continue; // Stripped: an object of a prefab instance, checked through its modifications.
					}
					if (Script(document, $"{relative}:{document.Line}") is not { } type)
					{
						continue;
					}
					result.Documents++;
					foreach (var node in document.Children)
					{
						if (node.Key == "references")
						{
							ManagedReferences(relative, node);
						}
						else
						{
							Visit(relative, type, node, root: true);
						}
					}
				}
				else if (document.TypeName == "PrefabInstance")
				{
					foreach (var item in document.Child("m_Modification")?.Child("m_Modifications")?.Items ?? new List<YamlNode>())
					{
						var path = Unquote(item.ChildValue("propertyPath")?.Trim());
						var target = item.ChildValue("target") ?? "";
						if (string.IsNullOrEmpty(path))
						{
							continue;
						}
						result.Modifications++;
						var targetGuid = UnityYaml.ScriptGuid(target);
						var targetId = UnityYaml.FileIdOf(target);
						if (targetGuid == null || targetId == null)
						{
							result.Unresolved.Add($"{relative}:{item.Line}: target {target.Trim()}");
							continue;
						}
						var resolved = Resolve(targetGuid, targetId.Value, assetPaths, Documents, depth: 0);
						if (resolved == null)
						{
							result.Unresolved.Add($"{relative}:{item.Line}: target {target.Trim()} ({path})");
							continue;
						}
						if (resolved.TypeName != "MonoBehaviour")
						{
							continue; // An engine component: its keys are Unity's.
						}
						if (Script(resolved, $"{relative}:{item.Line} (the target of {path})") is { } owner)
						{
							WalkPath(relative, item.Line, owner, path);
						}
					}
				}
			}
		}
		return result;
	}

	// A YAML scalar as written: Unity quotes a propertyPath with brackets
	// ('a.Array.data[0]'); a single quote inside is doubled.
	private static string? Unquote(string? value) =>
		value is { Length: >= 2 } && value[0] == '\'' && value[^1] == '\'' ? value[1..^1].Replace("''", "'")
		: value is { Length: >= 2 } && value[0] == '"' && value[^1] == '"' ? value[1..^1]
		: value;

	// True for text YAML (after a UTF-8 byte order mark), false for anything
	// else, null when the file cannot be read.
	private static bool? IsUnityYaml(string path)
	{
		try
		{
			using var stream = File.OpenRead(path);
			var head = new byte[12];
			var read = stream.Read(head, 0, head.Length);
			var start = read >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF ? 3 : 0;
			return read - start >= 5 && System.Text.Encoding.ASCII.GetString(head, start, 5) == "%YAML";
		}
		catch (IOException)
		{
			return null;
		}
		catch (UnauthorizedAccessException)
		{
			return null;
		}
	}

	// GUID -> asset path, from every .meta file under Assets.
	private static Dictionary<string, string> AssetGuids(string assets)
	{
		var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var meta in Directory.EnumerateFiles(assets, "*.meta", SearchOption.AllDirectories))
		{
			foreach (var line in File.ReadLines(meta).Take(4))
			{
				if (line.StartsWith("guid: ", StringComparison.Ordinal))
				{
					map[line[6..].Trim()] = meta[..^5];
					break;
				}
			}
		}
		return map;
	}

	// The document a modification targets: in the source prefab, through
	// stripped objects and nested prefab instances.
	private static YamlDocument? Resolve(string guid, long fileId, Dictionary<string, string> assets,
		Func<string, List<YamlDocument>?> read, int depth)
	{
		if (depth > 16 || !assets.TryGetValue(guid, out var path) || read(path) is not { } documents)
		{
			return null;
		}
		var document = documents.FirstOrDefault(d => d.FileId == fileId);
		if (document != null)
		{
			var source = document.Child("m_CorrespondingSourceObject")?.Value ?? "";
			if (document.Child("m_Script") == null && UnityYaml.ScriptGuid(source) is { } sourceGuid && UnityYaml.FileIdOf(source) is { } sourceId and not 0)
			{
				return Resolve(sourceGuid, sourceId, assets, read, depth + 1) ?? document;
			}
			return document;
		}
		foreach (var instance in documents.Where(d => d.TypeName == "PrefabInstance"))
		{
			var source = instance.Child("m_SourcePrefab")?.Value ?? "";
			if (UnityYaml.ScriptGuid(source) is not { } sourceGuid)
			{
				continue;
			}
			// Unity's IDs are signed 64-bit; the XOR is tried as it is and
			// with the sign bit cleared.
			var raw = fileId ^ instance.FileId;
			foreach (var nested in new[] { raw, raw & long.MaxValue }.Distinct())
			{
				if (Resolve(sourceGuid, nested, assets, read, depth + 1) is { } found)
				{
					return found;
				}
			}
		}
		return null;
	}

	// A flow mapping of plain scalars ({class: Entry, ns: Data, asm: A}).
	private static Dictionary<string, string> Flow(string text)
	{
		var values = new Dictionary<string, string>(StringComparer.Ordinal);
		var body = text.Trim();
		if (body.Length < 2 || body[0] != '{' || body[^1] != '}')
		{
			return values;
		}
		foreach (var pair in body[1..^1].Split(','))
		{
			var colon = pair.IndexOf(':');
			if (colon > 0)
			{
				values[pair[..colon].Trim()] = pair[(colon + 1)..].Trim();
			}
		}
		return values;
	}
}
