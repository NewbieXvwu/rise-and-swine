using System.Diagnostics;
using System.Text;
using System.Text.Json;
using FormatShared;

namespace NamespacePass;

// H3 step 3: puts every first-party file in its folder and namespace, from a
// layout file (tools/format/namespaces/layout.json), and proves that no name
// binds to anything else (see Pass).
//
//   NamespacePass apply --root REPO --layout JSON [--inputs SNAPSHOT] [--player-dag 200000P] [--map OUT.json] [--allow-third-party] [--partial] [--write [--commit-moves MESSAGE]]
//   NamespacePass audit --root REPO --layout JSON [--inputs SNAPSHOT]
//   NamespacePass --self-test
//
// `apply` checks the whole pass and prints what it would do; with --write and
// only if nothing is refused, it moves each file with its .meta (git mv), adds
// a .meta with a new GUID for each new folder, removes the folders it empties,
// and writes the rewritten files with their encoding mark; --commit-moves
// commits the moves alone first, so Git records every file as renamed without
// changes. --map writes the
// old and new full name of every moved type and the old and new path of every
// moved file, which compare_il.py --namespace-map reads. --player-dag also
// checks the macOS and iOS IL2CPP configurations, like compare_il.py.
// --partial places only the files the layout lists and leaves every other
// file where and as it is (a later pass over part of a tree, such as the test
// and Editor code H3f left without a namespace); without it the layout must
// place every first-party file under Assets/Scripts.
// --allow-third-party lets a dry run edit third-party files that need a using
// or an alias, and prints each as a BLOCKER: the real run must not need it. The
// compiler inputs come from a compile-input snapshot (snapshot_inputs.py):
// --inputs, or by default the one for the checkout in the current directory.
// `audit` lists every site where a namespace or a file move can reach data
// (see Audit).
internal static class Program
{
	// The folders whose first-party files the layout must place.
	private static readonly string[] Scopes = { "Assets/Scripts/" };

	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
		{
			Console.Error.WriteLine($"namespacepass: {e.Message}");
			return 1;
		}
	}

	private static int Run(string[] args)
	{
		if (args.Length == 1 && args[0] == "--self-test")
			return SelfTest.Run();
		if (args.Length == 0 || args[0] is not ("apply" or "audit"))
			return Usage();
		string? root = null, layoutPath = null, inputs = null, playerDag = null, map = null, commitMoves = null;
		var write = false;
		var allowThirdParty = false;
		var partial = false;
		for (var i = 1; i < args.Length; i++)
		{
			string Next() => i + 1 < args.Length ? args[++i] : throw new InvalidDataException($"{args[i]} needs a value");
			switch (args[i])
			{
				case "--root": root = Path.GetFullPath(Next()); break;
				case "--layout": layoutPath = Next(); break;
				case "--inputs": inputs = Next(); break;
				case "--player-dag": playerDag = Next(); break;
				case "--map": map = Next(); break;
				case "--write": write = true; break;
				case "--allow-third-party": allowThirdParty = true; break;
				case "--partial": partial = true; break;
				case "--commit-moves": commitMoves = Next(); break;
				default: return Usage();
			}
		}
		if (root == null || layoutPath == null)
			return Usage();
		var snapshot = CompileInputs.Resolve(inputs)
			?? throw new InvalidDataException("no compile-input snapshot for this checkout: create one (tools/format/snapshot_inputs.py) or pass --inputs");
		var layout = Layout.Load(layoutPath);
		var workspace = Workspace.Load(root, snapshot, playerDag);
		var texts = new Dictionary<string, string>(StringComparer.Ordinal);
		var boms = new HashSet<string>(StringComparer.Ordinal);
		foreach (var file in workspace.AllSources)
		{
			var bytes = File.ReadAllBytes(Path.Combine(root, file));
			var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
			if (bom)
				boms.Add(file);
			texts[file] = new UTF8Encoding(false, true).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
		}
		var editable = FirstParty(root);
		if (args[0] == "audit")
			return Audit.Run(workspace, layout, editable, texts);

		var watch = Stopwatch.StartNew();
		var result = Pass.Run(workspace, layout, editable, partial ? Array.Empty<string>() : Scopes, texts, allowThirdParty);
		foreach (var note in result.Notes)
			Console.WriteLine("note: " + note);
		foreach (var problem in result.Problems)
			Console.WriteLine("refused: " + problem);
		var aliasCount = result.Aliases.Values.Sum(a => a.Count);
		Console.WriteLine($"{layout.ByFile.Count} files placed in {layout.Namespaces.Count} namespaces; {result.Moves.Count} moved; "
			+ $"{result.Types.Count(t => t.Old != t.New)} types renamed; {result.Outputs.Count} files rewritten; "
			+ $"{result.Usings.Values.Sum(u => u.Count)} usings, {aliasCount} aliases and {result.Qualifications.Values.Sum(q => q.Count)} qualified names added; "
			+ $"{workspace.Configurations.Count} configurations checked in {watch.Elapsed.TotalSeconds:F0} s; {result.Problems.Count} problems.");
		foreach (var (file, fileAliases) in result.Aliases.OrderBy(a => a.Key, StringComparer.Ordinal))
		{
			foreach (var (name, target) in fileAliases)
				Console.WriteLine($"alias: {file}: using {name} = {target};");
		}
		foreach (var (file, qualifications) in result.Qualifications.OrderBy(a => a.Key, StringComparer.Ordinal))
			Console.WriteLine($"qualified: {file}: {qualifications.Count} names ({string.Join(", ", qualifications.Values.Distinct())})");
		if (result.Problems.Count > 0)
		{
			Console.WriteLine("Nothing was written.");
			return 1;
		}
		if (map != null)
			WriteMap(map, result);
		if (write)
		{
			Moves.Apply(root, result, boms, commitMoves);
			Console.WriteLine($"Moved {result.Moves.Count} files and wrote {result.Outputs.Count}.");
		}
		return 0;
	}

	private static void WriteMap(string path, Pass.Result result)
	{
		var data = new
		{
			types = result.Types.Where(t => t.Old != t.New).Select(t => new { assembly = t.Assembly, old = t.Old, @new = t.New }),
			files = result.Moves.OrderBy(m => m.Key, StringComparer.Ordinal).Select(m => new { old = m.Key, @new = m.Value }),
		};
		File.WriteAllText(path, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }) + "\n");
	}

	// The tracked C# that the passes may edit (tools/format/first_party_files.py).
	private static HashSet<string> FirstParty(string root)
	{
		var start = new ProcessStartInfo("python3") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
		foreach (var arg in new[] { "-I", "-B", "tools/format/first_party_files.py", "--root", root })
			start.ArgumentList.Add(arg);
		using var process = Process.Start(start)!;
		var output = process.StandardOutput.ReadToEnd();
		var error = process.StandardError.ReadToEnd();
		process.WaitForExit();
		if (process.ExitCode != 0)
			throw new InvalidOperationException($"first_party_files.py failed: {error.Trim()}");
		return output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).ToHashSet(StringComparer.Ordinal);
	}

	private static int Usage()
	{
		Console.Error.WriteLine("usage: NamespacePass apply --root REPO --layout JSON [--inputs SNAPSHOT] [--player-dag 200000P] [--map OUT.json] [--allow-third-party] [--partial] [--write [--commit-moves MESSAGE]]");
		Console.Error.WriteLine("       NamespacePass audit --root REPO --layout JSON [--inputs SNAPSHOT]");
		Console.Error.WriteLine("       NamespacePass --self-test");
		return 2;
	}
}
