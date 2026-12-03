using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;

namespace NamespacePass;

// The folder and namespace of every first-party file: the one hand-written
// input of the pass (tools/format/namespaces/layout.json).
//
//   { "namespaces": [ { "namespace": "RiseAndSwine.Parts", "folder": "Assets/Scripts/Game/Parts",
//                        "files": [ "Assets/Scripts/Assembly-CSharp/BasePart.cs", ... ] }, ... ],
//     "namespaceRenames": { "CakeRace": "RiseAndSwine.CakeRace" },
//     "uncertain": [ ... ] }
//
// Files are named by their current path; a file keeps its name and goes to
// the folder of its entry. "namespaceRenames" lists the namespaces that files
// already declare and that the pass renames ("CakeRace"); every `using` of
// such a namespace is renamed with it. "uncertain" is for the reviewer and is
// not read.
public sealed class Layout
{
	public sealed record Entry(string Namespace, string Folder, List<string> Files);

	public List<Entry> Namespaces { get; init; } = new();
	public Dictionary<string, string> NamespaceRenames { get; init; } = new(StringComparer.Ordinal);

	// file -> (namespace, new path)
	public Dictionary<string, (string Namespace, string NewPath)> ByFile { get; } = new(StringComparer.Ordinal);

	private static readonly JsonSerializerOptions Options = new()
	{
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
	};

	public static Layout Load(string path) => Parse(File.ReadAllText(path), path);

	public static Layout Parse(string json, string name)
	{
		var layout = JsonSerializer.Deserialize<Layout>(json, Options) ?? throw new InvalidDataException($"{name}: not a layout");
		foreach (var entry in layout.Namespaces)
		{
			if (!IsNamespace(entry.Namespace))
				throw new InvalidDataException($"{name}: \"{entry.Namespace}\" is not a namespace name");
			if (entry.Folder.Length == 0 || entry.Folder.EndsWith('/') || entry.Folder.Contains('\\') || !entry.Folder.StartsWith("Assets/", StringComparison.Ordinal))
				throw new InvalidDataException($"{name}: folder \"{entry.Folder}\" must be a path under Assets/ without a trailing slash");
			foreach (var file in entry.Files)
			{
				if (!file.EndsWith(".cs", StringComparison.Ordinal))
					throw new InvalidDataException($"{name}: {file} is not a C# file");
				var newPath = entry.Folder + "/" + Path.GetFileName(file);
				if (!layout.ByFile.TryAdd(file, (entry.Namespace, newPath)))
					throw new InvalidDataException($"{name}: {file} is listed twice");
			}
		}
		foreach (var (from, to) in layout.NamespaceRenames)
		{
			if (!IsNamespace(from) || !IsNamespace(to))
				throw new InvalidDataException($"{name}: namespace rename {from} -> {to} is not between two namespace names");
		}
		var targets = layout.ByFile.GroupBy(f => f.Value.NewPath, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
		if (targets != null)
			throw new InvalidDataException($"{name}: {string.Join(" and ", targets.Select(t => t.Key))} would both become {targets.Key}");
		return layout;
	}

	public static bool IsNamespace(string name) =>
		name.Length > 0 && name.Split('.').All(part => SyntaxFacts.IsValidIdentifier(part) && !part.StartsWith('@')
			&& SyntaxFacts.GetKeywordKind(part) == SyntaxKind.None);

	public string NewPath(string file) => ByFile.TryGetValue(file, out var target) ? target.NewPath : file;

	// The namespace a namespace name the sources use is called after the pass.
	public string RenamedNamespace(string name)
	{
		foreach (var (from, to) in NamespaceRenames)
		{
			if (name == from)
				return to;
			if (name.StartsWith(from + ".", StringComparison.Ordinal))
				return to + name[from.Length..];
		}
		return name;
	}
}
