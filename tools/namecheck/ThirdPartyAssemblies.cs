using System.Text.Json;

namespace NameCheck;

/// <summary>
/// The read-only third-party code compiles into its own assemblies (H4f):
/// RiseAndSwine.ThirdParty.E2d (the e2d terrain) and
/// RiseAndSwine.ThirdParty.MentalTools. The game references them and they
/// reference no first-party assembly, so game code put inside one either
/// fails to compile against the game or, worse, compiles and changes
/// assembly. Three rules: each is defined by exactly one .asmdef; it
/// references no first-party assembly (Assembly-CSharp cannot be referenced
/// at all); and every script it compiles is vendored code, what a section of
/// the root .editorconfig with `generated_code = true` matches.
///
/// Which assembly compiles a script is read the way Unity decides it, from
/// the assembly definitions and references (ScriptAssemblies), not from
/// folder names.
/// </summary>
internal static class ThirdPartyAssemblies
{
	public static readonly string[] Names = { "RiseAndSwine.ThirdParty.E2d", "RiseAndSwine.ThirdParty.MentalTools" };

	public static void Run(string root, List<string> problems)
	{
		List<string> files;
		List<(string Glob, System.Text.RegularExpressions.Regex Regex)> vendored;
		try
		{
			files = GameCode.ProjectFiles(root);
			vendored = GameCode.VendoredGlobs(root).Select(g => (g, GameCode.Glob(g))).ToList();
		}
		catch (InvalidDataException e)
		{
			problems.Add(e.Message);
			return;
		}
		var assemblies = ScriptAssemblies.Load(root, files, problems);
		foreach (var name in Names)
		{
			var definitions = assemblies.Definitions.Where(d => d.Name == name).ToList();
			if (definitions.Count != 1)
			{
				problems.Add($"Assets: {definitions.Count} assembly definitions are named {name}; the third-party code needs exactly one");
				continue;
			}
			foreach (var reference in definitions[0].References)
			{
				var target = assemblies.Resolve(reference);
				if (target != null && !Names.Contains(target, StringComparer.Ordinal))
				{
					problems.Add($"{definitions[0].Path}: references {target}; third-party code must not depend on first-party code");
				}
			}
			var compiled = files.Where(f => f.EndsWith(".cs", StringComparison.Ordinal) && assemblies.Of(f) == name).ToList();
			if (compiled.Count == 0)
			{
				problems.Add($"{definitions[0].Path}: compiles no script; the third-party assembly check checks nothing");
			}
			foreach (var file in compiled)
			{
				var reason = GameCode.ExclusionReason(root, file, vendored);
				if (reason == null || !reason.StartsWith("vendored", StringComparison.Ordinal))
				{
					problems.Add($"{file}: {name} compiles it, but it is not vendored code (.editorconfig generated_code); "
						+ "game code goes outside the third-party assemblies");
				}
			}
		}
	}
}

/// <summary>
/// The assembly Unity compiles each script under Assets into: the nearest
/// folder at or above the script with an .asmdef or .asmref decides (an
/// .asmref names its assembly or the .asmdef's GUID), and a script with
/// neither goes into the predefined Assembly-CSharp (Editor folders, which
/// go into Assembly-CSharp-Editor, are not told apart).
/// </summary>
internal sealed class ScriptAssemblies
{
	public const string Predefined = "Assembly-CSharp";

	private readonly Dictionary<string, string> _byFolder = new(StringComparer.Ordinal);
	private readonly Dictionary<string, string> _byGuid = new(StringComparer.OrdinalIgnoreCase);

	public List<(string Path, string Name, List<string> References)> Definitions { get; } = new();

	/// <summary>From repository-relative paths, as GameCode.ProjectFiles lists them.</summary>
	public static ScriptAssemblies Load(string root, IEnumerable<string> files, List<string> problems)
	{
		var result = new ScriptAssemblies();
		var references = new List<(string Folder, string Reference)>();
		foreach (var file in files.Where(f => f.StartsWith("Assets/", StringComparison.Ordinal)))
		{
			var asmdef = file.EndsWith(".asmdef", StringComparison.Ordinal);
			if (!asmdef && !file.EndsWith(".asmref", StringComparison.Ordinal))
			{
				continue;
			}
			var folder = Folder(file);
			JsonElement json;
			try
			{
				using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, file)),
					new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
				json = document.RootElement.Clone();
			}
			catch (Exception e) when (e is JsonException or IOException)
			{
				problems.Add($"{file}: cannot read: {e.Message}");
				continue;
			}
			if (!asmdef)
			{
				references.Add((folder, String(json, "reference") ?? ""));
				continue;
			}
			var name = String(json, "name");
			if (name == null)
			{
				problems.Add($"{file}: has no name");
				continue;
			}
			result._byFolder[folder] = name;
			var guid = Guid(Path.Combine(root, file + ".meta"));
			if (guid != null)
			{
				result._byGuid[guid] = name;
			}
			var listed = json.TryGetProperty("references", out var array) && array.ValueKind == JsonValueKind.Array
				? array.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
				: new List<string>();
			result.Definitions.Add((file, name, listed));
		}
		foreach (var (folder, reference) in references)
		{
			// An unresolved reference still claims its folder: Unity reports it,
			// and the scripts are not Assembly-CSharp's.
			result._byFolder[folder] = result.Resolve(reference) ?? reference;
		}
		return result;
	}

	/// <summary>The assembly an asmdef or asmref reference names: a name, or
	/// GUID: and an .asmdef's GUID. Null for a GUID of no .asmdef here.</summary>
	public string? Resolve(string reference)
	{
		if (reference.StartsWith("GUID:", StringComparison.OrdinalIgnoreCase))
		{
			return _byGuid.TryGetValue(reference[5..], out var name) ? name : null;
		}
		return reference;
	}

	/// <summary>The assembly that compiles a repository-relative script.</summary>
	public string Of(string relative)
	{
		for (var folder = Folder(relative); folder.Length > 0; folder = Folder(folder.TrimEnd('/')))
		{
			if (_byFolder.TryGetValue(folder, out var name))
			{
				return name;
			}
		}
		return Predefined;
	}

	// "a/b/c.cs" → "a/b/"; "a" → "".
	private static string Folder(string relative)
	{
		var slash = relative.LastIndexOf('/');
		return slash < 0 ? "" : relative[..(slash + 1)];
	}

	private static string? String(JsonElement json, string property) =>
		json.ValueKind == JsonValueKind.Object && json.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	private static string? Guid(string meta) =>
		File.Exists(meta) ? File.ReadLines(meta).FirstOrDefault(line => line.StartsWith("guid: ", StringComparison.Ordinal))?[6..].Trim() : null;
}
