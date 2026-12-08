using System.Globalization;

namespace NameCheck;

/// <summary>
/// The H3c verifier (`--former-names`): where Unity data still stores a
/// serialized field under a name that only its [FormerlySerializedAs] keeps
/// readable. The attributes may be deleted only when this finds nothing and
/// reports no problem.
///
/// Every file under Assets with an extension Unity writes as a serialized
/// asset (`.prefab`, `.unity`, `.asset`, `.anim`, `.mat` and the others in
/// SerializedExtensions) must be text YAML (a UTF-8 byte order mark is
/// allowed), else it is a problem; any other file that starts with `%YAML` is
/// read too. Test fixtures are read as well. Each is read structurally
/// (UnityYaml):
/// - a MonoBehaviour document's m_Script must be a first-party script the
///   model knows, a script outside Assets/Scripts (tests, Editor code: their
///   attributes are not the stripper's), or a package script
///   (package-scripts.txt); a GUID that is none of these, or no GUID, is a
///   problem. Its keys are matched to the fields of the script's type, in
///   every partial part and base class, and into nested serializable classes,
///   structs and lists of them, by the field's declared element type, as
///   YamlChecks does;
/// - a PrefabInstance's m_Modifications are resolved to the type of the
///   object they override: the target's fileID in the source prefab (its
///   GUID through the .meta files), through stripped objects
///   (m_CorrespondingSourceObject) and objects of prefabs nested in the source
///   (Unity's fileID of an object in a nested prefab instance is the
///   instance's fileID XOR the object's fileID in that prefab; tried with and
///   without the sign bit), and the propertyPath is walked field by field
///   (`a.b.Array.data[2].c`).
/// A key or a path segment that is not the field's name but one of its
/// former names is a hit. A modification whose target or path cannot be
/// resolved is unresolved, and fails the run. A key that matches no field is
/// counted but does not fail: YamlChecks reports it in every run.
///
/// Not covered here: AssetBundles are built from these sources (rebuild them
/// after the reserialization); animation curves bind the current names and
/// ignore the attribute (AnimationChecks); level data uses [LevelDataName].
/// </summary>
internal static class FormerNames
{
	public sealed record Hit(string Asset, int Line, string Owner, string Field, string Old, bool Override);

	public sealed class Result
	{
		public List<Hit> Hits { get; } = new();
		public List<string> Unresolved { get; } = new();
		public int Files { get; set; }
		public int Documents { get; set; }
		public int Modifications { get; set; }
		public int UnmatchedKeys { get; set; }
		public int OtherScripts { get; set; }
	}

	// The extensions of the assets Unity serializes; the project forces text.
	private static readonly HashSet<string> SerializedExtensions = new(StringComparer.OrdinalIgnoreCase)
	{
		".prefab", ".unity", ".asset", ".anim", ".controller", ".overrideController", ".mat", ".playable", ".mask",
		".physicMaterial", ".physicsMaterial2D", ".preset", ".signal", ".mixer", ".lighting", ".spriteatlas", ".spriteatlasv2",
		".renderTexture", ".flare", ".guiskin", ".fontsettings", ".terrainlayer", ".brush",
	};

	// The keys of a MonoBehaviour document and the paths of a modification
	// that are Unity's, not the script's fields.
	private static readonly HashSet<string> HeaderKeys = new(StringComparer.Ordinal)
	{
		"m_ObjectHideFlags", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset", "m_PrefabParentObject",
		"m_PrefabInternal", "m_GameObject", "m_Enabled", "m_EditorHideFlags", "m_Script", "m_Name", "m_EditorClassIdentifier",
		"serializedVersion",
	};

	public static int Report(string root, TextWriter output)
	{
		var problems = new List<string>();
		var model = CodeModel.Load(root, problems);
		var result = Find(root, model, problems);
		foreach (var problem in problems)
		{
			output.WriteLine($"problem: {problem}");
		}
		var attributes = model.Types.SelectMany(t => t.Fields).Where(f => f.FormerNames.Count > 0)
			.SelectMany(f => f.FormerNames.Select(old => (Owner: f.DeclaringType!.NameWithoutNamespace, Field: f.Name, Old: old)))
			.Distinct()
			.OrderBy(a => a.Owner, StringComparer.Ordinal).ThenBy(a => a.Field, StringComparer.Ordinal).ToList();
		var byAttribute = result.Hits.ToLookup(h => (h.Owner, h.Field, h.Old));
		output.WriteLine($"# Former serialized names still in Unity data");
		output.WriteLine();
		output.WriteLine($"{attributes.Count} [FormerlySerializedAs] names on {attributes.Select(a => (a.Owner, a.Field)).Distinct().Count()} fields; "
			+ $"{result.Files} YAML files, {result.Documents} script documents, {result.Modifications} prefab modifications read; "
			+ $"{result.OtherScripts} documents of package, test or Editor scripts and {result.UnmatchedKeys} keys that match no field not compared.");
		if (problems.Count > 0)
		{
			output.WriteLine($"Cannot tell whether old keys remain: {problems.Count} problems (above). "
				+ $"So far {result.Hits.Count} old keys, {result.Unresolved.Count} modifications unresolved.");
		}
		else
		{
			output.WriteLine($"{result.Hits.Count} old keys remain ({result.Hits.Count(h => h.Override)} in prefab modifications) for "
				+ $"{byAttribute.Count} names in {result.Hits.Select(h => h.Asset).Distinct().Count()} files; "
				+ $"{attributes.Count(a => !byAttribute.Contains(a))} names have none; {result.Unresolved.Count} modifications unresolved.");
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

	/// <summary>The relative paths of the source files the model reads: the
	/// only ones whose attributes the verifier vouches for.</summary>
	public static HashSet<string> ModelledSources(string root, CodeModel model) =>
		model.Types.Select(t => CodeModel.Relative(root, Path.IsPathRooted(t.FilePath) ? t.FilePath : Path.Combine(root, t.FilePath)))
			.ToHashSet(StringComparer.Ordinal);

	public static Result Find(string root, CodeModel model, List<string> problems)
	{
		var result = new Result();
		problems.AddRange(model.FormerNameProblems);
		var configProblems = new List<string>();
		var packageScripts = Config.Load(root, configProblems).PackageScripts;
		problems.AddRange(configProblems.Where(p => p.Contains("package-scripts.txt", StringComparison.Ordinal)));
		var assets = Path.Combine(root, "Assets");
		var files = new List<string>();
		foreach (var path in Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
		{
			if (path.EndsWith(".meta", StringComparison.Ordinal))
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
		ModelType? Script(YamlDocument document, string where)
		{
			var value = document.Child("m_Script")?.Value;
			var guid = value == null ? null : UnityYaml.ScriptGuid(value);
			if (guid == null)
			{
				// Stripped objects are skipped before this; anything else
				// without a script GUID ({fileID: 0}) lost its script.
				problems.Add($"{where}: a MonoBehaviour without a script ({value?.Trim() ?? "no m_Script"})");
				return null;
			}
			if (packageScripts.ContainsKey(guid))
			{
				result.OtherScripts++;
				return null;
			}
			if (!model.GuidToScript.TryGetValue(guid, out var path) && YamlChecks.IsTestFixture(root, Path.Combine(root, where[..where.IndexOf(':')])))
			{
				// A test fixture that is broken on purpose (the NameGuards tests
				// prove a missing script is found).
				result.OtherScripts++;
				return null;
			}
			if (path == null)
			{
				problems.Add($"{where}: m_Script {guid} is no script under Assets and no package script; the component's script is missing");
				return null;
			}
			if (!path.StartsWith("Assets/Scripts/", StringComparison.Ordinal))
			{
				result.OtherScripts++;
				return null;
			}
			var type = model.TypeForScript(path);
			if (type == null)
			{
				problems.Add($"{where}: m_Script {path} declares no type the model knows");
			}
			return type;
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
						Visit(relative, model, type, node, result);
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
							WalkPath(relative, item.Line, model, owner, path, result);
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

	// A serialized field of a type, in every partial part of it (and their
	// base classes): Unity serializes the fields of all the parts.
	private static ModelField? Field(CodeModel model, ModelType type, string name) =>
		model.Types.Where(t => t.FullName == type.FullName).Select(part => model.FindSerializedField(part, name)).FirstOrDefault(f => f != null);

	private static void Visit(string relative, CodeModel model, ModelType owner, YamlNode node, Result result)
	{
		if (node.Key.Length == 0 || HeaderKeys.Contains(node.Key))
		{
			return;
		}
		var field = Field(model, owner, node.Key);
		if (field == null)
		{
			result.UnmatchedKeys++;
			return;
		}
		if (node.Key != field.Name && field.FormerNames.Contains(node.Key, StringComparer.Ordinal))
		{
			result.Hits.Add(new Hit(relative, node.Line, field.DeclaringType!.NameWithoutNamespace, field.Name, node.Key, Override: false));
		}
		var element = model.ResolveTypeName(model.ElementTypeName(field.TypeName), field.DeclaringType);
		if (element == null)
		{
			return;
		}
		foreach (var child in node.Items.Count > 0 ? node.Items.SelectMany(i => i.Children) : node.Children)
		{
			Visit(relative, model, element, child, result);
		}
	}

	// A propertyPath: field names, with "Array" "size" and "Array" "data[i]"
	// for list elements. A segment that is no field of a first-party type the
	// path reached is unresolved.
	private static void WalkPath(string relative, int line, CodeModel model, ModelType owner, string path, Result result)
	{
		var segments = path.Split('.');
		ModelType? type = owner;
		for (var i = 0; i < segments.Length && type != null; i++)
		{
			var segment = segments[i];
			if (segment == "Array")
			{
				i++; // "size" or "data[i]": the element type is already current.
				continue;
			}
			if (i == 0 && HeaderKeys.Contains(segment))
			{
				return;
			}
			var field = Field(model, type, segment);
			if (field == null)
			{
				result.Unresolved.Add($"{relative}:{line}: {path}: {type.NameWithoutNamespace} has no serialized field {segment}");
				return;
			}
			if (segment != field.Name && field.FormerNames.Contains(segment, StringComparer.Ordinal))
			{
				result.Hits.Add(new Hit(relative, line, field.DeclaringType!.NameWithoutNamespace, field.Name, segment, Override: true));
			}
			type = model.ResolveTypeName(model.ElementTypeName(field.TypeName), field.DeclaringType);
		}
	}
}
