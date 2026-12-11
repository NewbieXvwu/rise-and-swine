using System.Text;

namespace SplitPartial;

// Moves member declarations of a type into a new `partial` file of the same
// type (H3g P slices; see Splitter for what moves and what is refused).
//
//   SplitPartial --root REPO --file PATH --type FULL.NAME --to NEW_PATH --member SELECTOR... [--members-from LIST] [--write]
//   SplitPartial --self-test
//
// PATH and NEW_PATH are relative to REPO. A SELECTOR is a member name (all
// its overloads) or a name with parameter types as written
// (`Find(int,ref Vector3)`); --members-from reads one per line. Without
// --write it prints what it would do. With --write it writes the edited
// file, the new file with the original's encoding mark and line endings, and
// the new file's .meta with a new random GUID. Prove the result with
// `compare_il.py --partial-split` (tools/format/README.md).
internal static class Program
{
	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
		{
			Console.Error.WriteLine($"splitpartial: {e.Message}");
			return 2;
		}
	}

	internal static int Run(string[] args)
	{
		if (args.Length == 1 && args[0] == "--self-test")
			return SelfTest.Run();
		string? root = null, file = null, type = null, target = null;
		var selectors = new List<string>();
		var write = false;
		for (var i = 0; i < args.Length; i++)
		{
			string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
			switch (args[i])
			{
				case "--root": root = Path.GetFullPath(Next()); break;
				case "--file": file = Next().Replace('\\', '/'); break;
				case "--type": type = Next(); break;
				case "--to": target = Next().Replace('\\', '/'); break;
				case "--member": selectors.Add(Next()); break;
				case "--members-from": selectors.AddRange(File.ReadAllLines(Next()).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))); break;
				case "--write": write = true; break;
				default: return Usage();
			}
		}
		if (root == null || file == null || type == null || target == null || selectors.Count == 0)
			return Usage();
		var path = Path.Combine(root, file);
		var targetPath = Path.Combine(root, target);
		var problems = new List<string>();
		if (File.Exists(targetPath) || File.Exists(targetPath + ".meta"))
			problems.Add($"{target}: already exists (or its .meta does)");
		var bytes = File.ReadAllBytes(path);
		var bom = bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF });
		var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
		var result = Splitter.Split(text, file, type, target, selectors,
			name => File.Exists(Path.Combine(Path.GetDirectoryName(path)!, name)) ? File.ReadAllText(Path.Combine(Path.GetDirectoryName(path)!, name)) : null);
		problems.AddRange(result.Problems);
		foreach (var problem in problems)
			Console.WriteLine($"refused: {problem}");
		if (problems.Count > 0)
			return 1;
		Console.WriteLine($"{file} -> {target}: {result.Moved.Count} members: {string.Join(", ", result.Moved)}");
		if (result.MadePartial.Count > 0)
			Console.WriteLine($"{file}: partial added to {string.Join(", ", result.MadePartial)}");
		if (!write)
		{
			Console.WriteLine("Nothing written (no --write).");
			return 0;
		}
		var encoding = new UTF8Encoding(bom);
		File.WriteAllBytes(path, encoding.GetPreamble().Concat(encoding.GetBytes(result.Original)).ToArray());
		File.WriteAllBytes(targetPath, encoding.GetPreamble().Concat(encoding.GetBytes(result.Part)).ToArray());
		File.WriteAllText(targetPath + ".meta", Meta(Guid.NewGuid()), new UTF8Encoding(false));
		Console.WriteLine($"Wrote {file}, {target} and {target}.meta.");
		return 0;
	}

	// The .meta Unity writes for a new script, with a new random GUID.
	public static string Meta(Guid guid) =>
		"fileFormatVersion: 2\n"
		+ $"guid: {guid:N}\n"
		+ "MonoImporter:\n"
		+ "  externalObjects: {}\n"
		+ "  serializedVersion: 2\n"
		+ "  defaultReferences: []\n"
		+ "  executionOrder: 0\n"
		+ "  icon: {instanceID: 0}\n"
		+ "  userData: \n"
		+ "  assetBundleName: \n"
		+ "  assetBundleVariant: \n";

	private static int Usage()
	{
		Console.Error.WriteLine("usage: SplitPartial --root REPO --file PATH --type FULL.NAME --to NEW_PATH --member SELECTOR... [--members-from LIST] [--write]");
		Console.Error.WriteLine("       SplitPartial --self-test");
		return 2;
	}
}
