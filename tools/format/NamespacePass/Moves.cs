using System.Text;

namespace NamespacePass;

// Writes a pass to the checkout: new folders with their .meta, `git mv` of each
// file and its .meta (the GUID moves with the script, so every prefab, scene
// and asset still finds it), the rewritten texts with the encoding mark each
// file had, and the removal of the folders the moves empty, with their .meta.
//
// The moves are all or nothing. Before anything changes, every file must be
// tracked with a tracked .meta next to it, and neither its new path nor the
// new path's .meta may exist (a stale .meta left at the destination would
// otherwise give the script another GUID). If any step then fails, every step
// already done is undone in reverse order and the error is reported.
public static class Moves
{
	// What a step did, and how to undo it.
	private sealed record Step(string What, Action Undo);

	// With a commit message, the moves (and the new and removed folder .meta
	// files) are committed before the texts are written, so that Git sees each
	// file as renamed with no change and `git log --follow` and `git blame`
	// follow it; the rewrite is the next commit. The commit names exactly the
	// paths the moves touched, and the index must hold nothing else before.
	// beforeMove is for the self-test: it runs before each file's move.
	public static void Apply(string root, Pass.Result result, IReadOnlySet<string> boms, string? commitMoves = null, Action<string>? beforeMove = null)
	{
		var problems = Preflight(root, result.Moves, commitMoves != null);
		if (problems.Count > 0)
			throw new InvalidOperationException("the moves were not started:\n  " + string.Join("\n  ", problems));

		var done = new List<Step>();
		var paths = new SortedSet<string>(StringComparer.Ordinal);
		try
		{
			foreach (var folder in result.Moves.Values.Select(Folder).Distinct().OrderBy(f => f, StringComparer.Ordinal))
				CreateFolder(root, folder, done, paths);
			foreach (var (from, to) in result.Moves.OrderBy(m => m.Key, StringComparer.Ordinal))
			{
				beforeMove?.Invoke(from);
				foreach (var (a, b) in new[] { (from, to), (from + ".meta", to + ".meta") })
				{
					Workspace.Git(root, "mv", a, b);
					done.Add(new Step($"git mv {a} {b}", () => Workspace.Git(root, "mv", b, a)));
					paths.Add(a);
					paths.Add(b);
				}
			}
			foreach (var folder in result.Moves.Keys.Select(Folder).Distinct().OrderByDescending(f => f.Length))
				RemoveIfEmpty(root, folder, done, paths);
			if (commitMoves != null)
			{
				var list = Path.Combine(Path.GetTempPath(), "namespacepass-paths-" + Guid.NewGuid().ToString("N"));
				File.WriteAllText(list, string.Join("\n", paths) + "\n");
				try
				{
					Workspace.Git(root, "commit", "-q", "-m", commitMoves, "--pathspec-from-file=" + list);
				}
				finally
				{
					File.Delete(list);
				}
			}
		}
		catch (Exception failure)
		{
			var undone = new List<string>();
			for (var i = done.Count - 1; i >= 0; i--)
			{
				try
				{
					done[i].Undo();
				}
				catch (Exception e)
				{
					undone.Add($"could not undo `{done[i].What}`: {e.Message}");
				}
			}
			throw new InvalidOperationException($"the moves failed and were undone: {failure.Message}"
				+ (undone.Count > 0 ? "\n  " + string.Join("\n  ", undone) : ""), failure);
		}
		foreach (var (file, text) in result.Outputs)
		{
			var path = Path.Combine(root, result.Moves.TryGetValue(file, out var moved) ? moved : file);
			var bytes = Encoding.UTF8.GetBytes(text);
			File.WriteAllBytes(path, boms.Contains(file) ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(bytes).ToArray() : bytes);
		}
	}

	// Everything that would make a move fail or leave the checkout wrong.
	public static List<string> Preflight(string root, IReadOnlyDictionary<string, string> moves, bool commit)
	{
		var problems = new List<string>();
		var tracked = Workspace.Git(root, "ls-files", "-z").Split('\0', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
		foreach (var (from, to) in moves.OrderBy(m => m.Key, StringComparer.Ordinal))
		{
			foreach (var source in new[] { from, from + ".meta" })
			{
				if (!tracked.Contains(source) || !File.Exists(Path.Combine(root, source)))
					problems.Add($"{source}: not a tracked file");
			}
			foreach (var target in new[] { to, to + ".meta" })
			{
				if (tracked.Contains(target) || File.Exists(Path.Combine(root, target)) || Directory.Exists(Path.Combine(root, target)))
					problems.Add($"{target}: already exists");
			}
		}
		var targets = moves.Values.SelectMany(t => new[] { t, t + ".meta" }).GroupBy(t => t, StringComparer.Ordinal).Where(g => g.Count() > 1);
		problems.AddRange(targets.Select(t => $"{t.Key}: two files would move there"));
		if (commit && Workspace.Git(root, "diff", "--cached", "--name-only").Trim().Length > 0)
			problems.Add("the index has staged changes; --commit-moves commits the moves alone, so commit or unstage them first");
		return problems;
	}

	private static string Folder(string path) => Path.GetDirectoryName(path)!.Replace('\\', '/');

	// A folder under Assets and its .meta, and the same for each missing parent.
	private static void CreateFolder(string root, string folder, List<Step> done, SortedSet<string> paths)
	{
		if (Directory.Exists(Path.Combine(root, folder)))
			return;
		var parent = Folder(folder);
		if (parent.Length > 0 && parent != "Assets")
			CreateFolder(root, parent, done, paths);
		var full = Path.Combine(root, folder);
		Directory.CreateDirectory(full);
		done.Add(new Step($"mkdir {folder}", () => Directory.Delete(full)));
		File.WriteAllText(full + ".meta", FolderMeta(Guid.NewGuid().ToString("N")));
		done.Add(new Step($"write {folder}.meta", () => File.Delete(full + ".meta")));
		Workspace.Git(root, "add", folder + ".meta");
		done.Add(new Step($"git add {folder}.meta", () => Workspace.Git(root, "rm", "-q", "--cached", folder + ".meta")));
		paths.Add(folder + ".meta");
	}

	public static string FolderMeta(string guid) =>
		"fileFormatVersion: 2\nguid: " + guid + "\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n";

	private static void RemoveIfEmpty(string root, string folder, List<Step> done, SortedSet<string> paths)
	{
		var full = Path.Combine(root, folder);
		if (!Directory.Exists(full) || Directory.EnumerateFileSystemEntries(full).Any() || folder == "Assets")
			return;
		Directory.Delete(full);
		done.Add(new Step($"rmdir {folder}", () => Directory.CreateDirectory(full)));
		if (File.Exists(full + ".meta"))
		{
			Workspace.Git(root, "rm", "-q", folder + ".meta");
			done.Add(new Step($"git rm {folder}.meta", () => Workspace.Git(root, "checkout", "HEAD", "--", folder + ".meta")));
			paths.Add(folder + ".meta");
		}
		var parent = Folder(folder);
		if (parent.Length > 0)
			RemoveIfEmpty(root, parent, done, paths);
	}
}
