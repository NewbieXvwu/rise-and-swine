using System.Globalization;

namespace NameCheck;

/// <summary>
/// The H3c verifier (`--former-names`): where Unity data still stores a
/// serialized field under a name that only its [FormerlySerializedAs] keeps
/// readable. The attributes may be deleted only when this finds nothing.
///
/// Every Unity YAML file under Assets (prefabs, scenes, ScriptableObject
/// assets and anything else that starts with `%YAML`, test fixtures left
/// out) is read structurally (UnityYaml):
/// - a MonoBehaviour document's keys are matched to the fields of the type
///   its m_Script GUID names, base classes included, and into nested
///   serializable classes, structs and lists of them, by the field's
///   declared element type, as YamlChecks does;
/// - a PrefabInstance's m_Modifications are resolved to the type of the
///   object they override: the target's fileID in the source prefab (its
///   GUID through the .meta files), through stripped objects
///   (m_CorrespondingSourceObject) and objects of prefabs nested in the source
///   (Unity's fileID of an object in a nested prefab instance is the
///   instance's fileID XOR the object's fileID in that prefab), and the
///   propertyPath is walked field by field (`a.b.Array.data[2].c`).
/// A key or a path segment that is not the field's name but one of its
/// former names is a hit. A modification whose target cannot be resolved is
/// counted as unresolved: the verifier does not pass while it cannot see
/// everything.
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
	}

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
			.OrderBy(a => a.Owner, StringComparer.Ordinal).ThenBy(a => a.Field, StringComparer.Ordinal).ToList();
		var byAttribute = result.Hits.ToLookup(h => (h.Owner, h.Field, h.Old));
		output.WriteLine($"# Former serialized names still in Unity data");
		output.WriteLine();
		output.WriteLine($"{attributes.Count} [FormerlySerializedAs] names on {attributes.Select(a => (a.Owner, a.Field)).Distinct().Count()} fields; "
			+ $"{result.Files} YAML files, {result.Documents} script documents, {result.Modifications} prefab modifications read.");
		output.WriteLine($"{result.Hits.Count} old keys remain ({result.Hits.Count(h => h.Override)} in prefab modifications) for "
			+ $"{byAttribute.Count} names in {result.Hits.Select(h => h.Asset).Distinct().Count()} files; "
			+ $"{attributes.Count(a => !byAttribute.Contains(a))} names have none; {result.Unresolved.Count} modifications unresolved.");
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

	public static Result Find(string root, CodeModel model, List<string> problems)
	{
		var result = new Result();
		var assets = Path.Combine(root, "Assets");
		var files = Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories)
			.Where(p => !p.EndsWith(".meta", StringComparison.Ordinal) && !YamlChecks.IsTestFixture(root, p) && IsUnityYaml(p))
			.OrderBy(p => p, StringComparer.Ordinal)
			.ToList();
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
				if (document.TypeName == "MonoBehaviour" && ScriptType(model, document) is { } type)
				{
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
						var path = item.ChildValue("propertyPath")?.Trim();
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
						if (ScriptType(model, resolved) is { } owner)
						{
							WalkPath(relative, item.Line, model, owner, path, result);
						}
					}
				}
			}
		}
		return result;
	}

	private static bool IsUnityYaml(string path)
	{
		try
		{
			using var stream = File.OpenRead(path);
			var head = new byte[9];
			return stream.Read(head, 0, head.Length) == head.Length && System.Text.Encoding.ASCII.GetString(head) == "%YAML 1.1";
		}
		catch (IOException)
		{
			return false;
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

	private static ModelType? ScriptType(CodeModel model, YamlDocument document)
	{
		var guid = document.Child("m_Script") is { } script ? UnityYaml.ScriptGuid(script.Value) : null;
		return guid != null && model.GuidToScript.TryGetValue(guid, out var path) ? model.TypeForScript(path) : null;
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
			var nested = (fileId ^ instance.FileId) & long.MaxValue;
			if (Resolve(sourceGuid, nested, assets, read, depth + 1) is { } found)
			{
				return found;
			}
		}
		return null;
	}

	private static void Visit(string relative, CodeModel model, ModelType owner, YamlNode node, Result result)
	{
		if (node.Key.Length == 0 || node.Key is "m_Script" or "m_Name" or "m_EditorClassIdentifier" or "serializedVersion")
		{
			return;
		}
		var field = model.FindSerializedField(owner, node.Key);
		if (field == null)
		{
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
	// for list elements.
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
			var field = model.FindSerializedField(type, segment);
			if (field == null)
			{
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
