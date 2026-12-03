using System.Text;

namespace NamespacePass;

// Writes a pass to the checkout: new folders with their .meta, `git mv` of each
// file and its .meta (the GUID moves with the script, so every prefab, scene
// and asset still finds it), the rewritten texts with the encoding mark each
// file had, and the removal of the folders the moves empty, with their .meta.
public static class Moves
{
	// With a commit message, the moves (and the new and removed folder .meta
	// files) are committed before the texts are written, so that Git sees each
	// file as renamed with no change and `git log --follow` and `git blame`
	// follow it; the rewrite is the next commit.
	public static void Apply(string root, Pass.Result result, IReadOnlySet<string> boms, string? commitMoves = null)
	{
		foreach (var folder in result.Moves.Values.Select(p => Path.GetDirectoryName(p)!.Replace('\\', '/')).Distinct().OrderBy(f => f, StringComparer.Ordinal))
			CreateFolder(root, folder);
		foreach (var (from, to) in result.Moves.OrderBy(m => m.Key, StringComparer.Ordinal))
		{
			Workspace.Git(root, "mv", from, to);
			Workspace.Git(root, "mv", from + ".meta", to + ".meta");
		}
		foreach (var folder in result.Moves.Keys.Select(p => Path.GetDirectoryName(p)!.Replace('\\', '/')).Distinct().OrderByDescending(f => f.Length))
			RemoveIfEmpty(root, folder);
		if (commitMoves != null)
			Workspace.Git(root, "commit", "-q", "-m", commitMoves);
		foreach (var (file, text) in result.Outputs)
		{
			var path = Path.Combine(root, result.Moves.TryGetValue(file, out var moved) ? moved : file);
			var bytes = Encoding.UTF8.GetBytes(text);
			File.WriteAllBytes(path, boms.Contains(file) ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(bytes).ToArray() : bytes);
		}
	}

	// A folder under Assets and its .meta, and the same for each missing parent.
	private static void CreateFolder(string root, string folder)
	{
		if (Directory.Exists(Path.Combine(root, folder)))
			return;
		var parent = Path.GetDirectoryName(folder)!.Replace('\\', '/');
		if (parent.Length > 0 && parent != "Assets")
			CreateFolder(root, parent);
		Directory.CreateDirectory(Path.Combine(root, folder));
		File.WriteAllText(Path.Combine(root, folder + ".meta"), FolderMeta(Guid.NewGuid().ToString("N")));
		Workspace.Git(root, "add", folder + ".meta");
	}

	public static string FolderMeta(string guid) =>
		"fileFormatVersion: 2\nguid: " + guid + "\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n";

	private static void RemoveIfEmpty(string root, string folder)
	{
		var full = Path.Combine(root, folder);
		if (!Directory.Exists(full) || Directory.EnumerateFileSystemEntries(full).Any() || folder == "Assets")
			return;
		Directory.Delete(full);
		if (File.Exists(full + ".meta"))
			Workspace.Git(root, "rm", "-q", folder + ".meta");
		var parent = Path.GetDirectoryName(folder)!.Replace('\\', '/');
		if (parent.Length > 0)
			RemoveIfEmpty(root, parent);
	}
}
