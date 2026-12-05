using System.Text.Json;
using NamespacePass;

namespace AssemblySplit;

// The planned asmdefs (plan.json next to this file), lowest first. The
// references are the asmdef's whole `references` list: first-party assemblies
// and the package assemblies Unity compiles from asmdefs. A planned assembly
// gets nothing else from that kind; engine modules, the class library and
// auto-referenced precompiled DLLs it gets like any asmdef.
//
// Once a tracked .asmdef of a planned name exists (the asmdef PR), its own
// references are used, so the compile gate tests the files that ship; a
// difference from plan.json is printed, and the file must sit in the planned
// folder.
public sealed record PlannedAssembly(string Name, string Folder, IReadOnlyList<string> References, string Source);

public static class Plan
{
	public static List<PlannedAssembly> Load(string root, string path)
	{
		var data = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }).RootElement;
		var asmdefs = new Dictionary<string, (string Path, JsonElement Data)>(StringComparer.Ordinal);
		foreach (var file in Workspace.Git(root, "ls-files", "-z", "--", "*.asmdef").Split('\0', StringSplitOptions.RemoveEmptyEntries))
		{
			var asmdef = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, file))).RootElement;
			asmdefs[asmdef.GetProperty("name").GetString()!] = (file, asmdef);
		}
		var plan = new List<PlannedAssembly>();
		foreach (var entry in data.GetProperty("assemblies").EnumerateArray())
		{
			var name = entry.GetProperty("name").GetString()!;
			var folder = entry.GetProperty("folder").GetString()!;
			var references = Strings(entry, "references");
			var source = Path.GetRelativePath(root, path);
			if (asmdefs.TryGetValue(name, out var found))
			{
				var directory = Path.GetDirectoryName(found.Path)!.Replace('\\', '/');
				if (directory != folder)
					throw new InvalidDataException($"{found.Path} is not in the planned folder {folder}");
				var declared = Strings(found.Data, "references");
				if (declared.Any(r => r.StartsWith("GUID:", StringComparison.Ordinal)))
					throw new InvalidDataException($"{found.Path} names a reference by GUID; this tool reads names");
				if (!declared.OrderBy(r => r, StringComparer.Ordinal).SequenceEqual(references.OrderBy(r => r, StringComparer.Ordinal)))
					Console.WriteLine($"note: {found.Path} references [{string.Join(", ", declared)}], plan.json [{string.Join(", ", references)}]");
				references = declared;
				source = found.Path;
			}
			plan.Add(new PlannedAssembly(name, folder, references, source));
		}
		return plan;
	}

	private static List<string> Strings(JsonElement data, string key) =>
		data.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Array
			? value.EnumerateArray().Select(v => v.GetString() ?? "").ToList() : new List<string>();
}
