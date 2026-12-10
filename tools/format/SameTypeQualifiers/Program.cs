using System.Diagnostics;
using System.Text;
using System.Text.Json;
using FormatShared;
using NamespacePass;

namespace SameTypeQualifiers;

// H5 step 1a: drops the redundant qualifiers decompiled code puts in front of a
// type's own members and nested types, `BasePart.Direction` inside BasePart.
//
//   SameTypeQualifiers --root REPO [--inputs SNAPSHOT] [--player-dag 200000P] [--write]
//                      [--prefixes OUT] [--proof-rsps DIR] [--open-prs] [--files-from LIST] FILE...
//   SameTypeQualifiers --self-test
//
// A site is a member access `T.M` or qualified name `T.N` whose qualifier T
// binds to the type that contains the site or to a type enclosing it. Its
// qualifier is dropped only when, in every configuration that compiles the
// site (the Editor; with --player-dag the macOS and iOS IL2CPP players and
// the macOS player with each define set of
// tools/namecheck/expected/player-defines.txt), the rewritten assembly
// compiles, the file parses to the same tree with the qualifier gone, and the
// shortened name and the expression around it bind to the same symbols as
// before. So a local, parameter, member or nested type that would capture the
// name keeps its qualifier, and so does a type argument that differs
// (`G<int>.X` inside G<T>). A site is also left in an attribute, in nameof, in
// code no configuration compiles, when the qualifier spans lines or holds a
// comment or directive, and in third-party code (Assets/Scripts/Assembly-CSharp/).
// Inside a longer qualifier that goes, a shorter one goes with it. Every site
// is listed, rewritten or with the reason it was left; IDE0002 is not used, as
// it drops other qualifiers and type arguments too.
//
// --prefixes writes the dropped qualifiers, one per line, for SourceProof
// tokens --allow-prefix; --proof-rsps writes, for each configuration, a
// response file per assembly with its defines and the changed files it
// compiles, and the list of those files, so the token proof can parse each
// file as every configuration does (a site only a player compiles is in an
// inactive region for the Editor); --open-prs lists the open pull requests
// that change a file the pass would change. compare_il.py is the proof of the
// output.
internal static class Program
{
	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
		{
			Console.Error.WriteLine($"sametypequalifiers: {e.Message}");
			return 1;
		}
	}

	private static int Run(string[] args)
	{
		if (args.Length == 1 && args[0] == "--self-test")
			return SelfTest.Run();
		string? root = null, inputs = null, playerDag = null, prefixes = null, proofRsps = null;
		var files = new HashSet<string>(StringComparer.Ordinal);
		bool write = false, openPrs = false;
		for (var i = 0; i < args.Length; i++)
		{
			string Next() => i + 1 < args.Length ? args[++i] : throw new InvalidDataException($"{args[i]} needs a value");
			switch (args[i])
			{
				case "--root": root = Path.GetFullPath(Next()); break;
				case "--inputs": inputs = Next(); break;
				case "--player-dag": playerDag = Next(); break;
				case "--prefixes": prefixes = Next(); break;
				case "--proof-rsps": proofRsps = Next(); break;
				case "--open-prs": openPrs = true; break;
				case "--write": write = true; break;
				case "--files-from": files.UnionWith(File.ReadAllLines(Next()).Where(l => l.Length > 0)); break;
				default: files.Add(args[i]); break;
			}
		}
		if (root == null || files.Count == 0)
		{
			Console.Error.WriteLine("usage: SameTypeQualifiers --root REPO [--inputs SNAPSHOT] [--player-dag 200000P] [--write] [--prefixes OUT] [--proof-rsps DIR] [--open-prs] [--files-from LIST] FILE...");
			Console.Error.WriteLine("       SameTypeQualifiers --self-test");
			return 2;
		}
		var snapshot = CompileInputs.Resolve(inputs)
			?? throw new InvalidDataException("no compile-input snapshot for this checkout: create one with tools/format/snapshot_inputs.py");
		var watch = Stopwatch.StartNew();
		var workspace = Workspace.Load(root, snapshot, playerDag);
		var configurations = workspace.Configurations.ToList();
		if (playerDag != null)
			configurations.AddRange(DefineSets(root, configurations.Single(c => c.Name == "macos-il2cpp")));
		Console.Error.WriteLine($"Configurations: {string.Join(", ", configurations.Select(c => c.Name))}");
		var texts = workspace.AllSources.ToDictionary(s => s, s => File.ReadAllText(Path.Combine(root, s)), StringComparer.Ordinal);
		// Only the assemblies that compile a given file are checked: dropping a
		// qualifier changes no declaration another assembly could see.
		var projects = workspace.Projects.Where(p => p.Sources.Any(files.Contains)).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
		List<Unit> Compile(IReadOnlyDictionary<string, string> current) => configurations
			.SelectMany(c => workspace.Compile(c, current).Where(p => projects.Contains(p.Key)).Select(p => new Unit(c.Name, p.Value)))
			.ToList();
		var result = Pass.Run(Compile, texts, files, file => Path.Combine(root, file));

		foreach (var site in result.Sites)
		{
			var verdict = site.Left != null ? "left: " + site.Left : site.Within != null ? $"rewritten with {site.Within.Qualifier}." : "rewritten";
			Console.WriteLine($"{site.File}:{site.Line}\t{verdict}\t{site.Qualifier}.{site.Name}");
		}
		var rewritten = result.Sites.Where(s => s.Left == null && s.Within == null).ToList();
		var inside = result.Sites.Count(s => s.Left == null && s.Within != null);
		Console.WriteLine($"{rewritten.Count} qualifiers dropped in {result.Texts.Count} files ({inside} shorter ones inside them go too), "
			+ $"{result.Sites.Count(s => s.Left != null)} left; {configurations.Count} configurations checked in {watch.Elapsed.TotalSeconds:F0} s.");
		foreach (var (reason, count) in result.Sites.Where(s => s.Left != null).GroupBy(s => Kind(s.Left!)).Select(g => (g.Key, g.Count())).OrderByDescending(p => p.Item2))
			Console.WriteLine($"  left, {reason}: {count}");
		foreach (var problem in result.Problems)
			Console.WriteLine("refused: " + problem);
		if (result.Problems.Count > 0)
		{
			Console.WriteLine("Nothing was written.");
			return 1;
		}
		if (prefixes != null)
			File.WriteAllLines(prefixes, rewritten.Select(s => s.Qualifier + ".").Distinct().Order(StringComparer.Ordinal));
		if (proofRsps != null)
			WriteProofRsps(proofRsps, workspace, configurations, result.Texts.Keys.ToHashSet(StringComparer.Ordinal));
		if (openPrs)
			ListOpenPrs(root, result.Texts.Keys.ToHashSet(StringComparer.Ordinal));
		if (write)
		{
			foreach (var (file, text) in result.Texts)
			{
				var path = Path.Combine(root, file);
				var original = File.ReadAllBytes(path);
				var bom = original.Length >= 3 && original[0] == 0xEF && original[1] == 0xBB && original[2] == 0xBF;
				var bytes = Encoding.UTF8.GetBytes(text);
				File.WriteAllBytes(path, bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(bytes).ToArray() : bytes);
			}
			Console.WriteLine($"Wrote {result.Texts.Count} files.");
		}
		return 0;
	}

	// A reason without the names and configuration in it, for the summary.
	private static string Kind(string reason)
	{
		// A reason may start with the name (`S` alone binds to ...): skip it.
		if (reason.StartsWith('`') && reason.IndexOf('`', 1) is var close and > 0)
			reason = reason[(close + 1)..].TrimStart();
		var cut = reason.IndexOf('`');
		var head = cut < 0 ? reason : reason[..cut].TrimEnd();
		var configuration = head.IndexOf(" in ", StringComparison.Ordinal);
		return head.StartsWith("in ", StringComparison.Ordinal) || configuration < 0 ? head : head[..configuration];
	}

	// The macOS IL2CPP player once more for each set of scripting defines a
	// build script adds (tools/ci/compile-check.py compiles the same sets), so
	// the replay player's RS_PLAYER_REPLAY code is checked too. An asmdef with
	// define constraints on those symbols would need its own inclusion test;
	// there is none.
	private static IEnumerable<Configuration> DefineSets(string root, Configuration macos)
	{
		var sets = File.ReadAllLines(Path.Combine(root, "tools", "namecheck", "expected", "player-defines.txt"))
			.Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
			.Where(w => w.Length > 1 && !w[0].StartsWith('#'))
			.Select(w => w[1..].Distinct().Order(StringComparer.Ordinal).ToArray())
			.DistinctBy(s => string.Join("+", s));
		foreach (var set in sets)
		{
			yield return new Configuration($"{macos.Name}+{string.Join("+", set)}",
				macos.Defines.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value.Concat(set.Where(d => !p.Value.Contains(d))).ToList()));
		}
	}

	private static void WriteProofRsps(string directory, Workspace workspace, List<Configuration> configurations, HashSet<string> changed)
	{
		foreach (var configuration in configurations)
		{
			var folder = Path.Combine(directory, configuration.Name);
			Directory.CreateDirectory(folder);
			var files = new List<string>();
			foreach (var project in workspace.Projects.Where(p => configuration.Defines.ContainsKey(p.Name)))
			{
				var sources = project.Sources.Where(changed.Contains).ToList();
				if (sources.Count == 0)
					continue;
				files.AddRange(sources);
				File.WriteAllLines(Path.Combine(folder, project.Name + ".rsp"),
					sources.Select(s => $"\"{s}\"").Prepend("-define:" + string.Join(";", configuration.Defines[project.Name])));
			}
			File.WriteAllLines(Path.Combine(folder, "files.txt"), files.Order(StringComparer.Ordinal));
		}
	}

	// The open pull requests that change a file the pass changes, so the pass
	// can wait for a quiet queue.
	private static void ListOpenPrs(string root, HashSet<string> changed)
	{
		var start = new ProcessStartInfo("gh") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
		foreach (var arg in new[] { "pr", "list", "--state", "open", "--limit", "500", "--json", "number,title,files" })
			start.ArgumentList.Add(arg);
		using var process = Process.Start(start) ?? throw new InvalidOperationException("cannot start gh");
		var output = process.StandardOutput.ReadToEnd();
		var error = process.StandardError.ReadToEnd();
		process.WaitForExit();
		if (process.ExitCode != 0)
			throw new InvalidOperationException($"gh pr list failed: {error.Trim()}");
		var overlapping = 0;
		foreach (var pr in JsonDocument.Parse(output).RootElement.EnumerateArray())
		{
			var paths = pr.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("path").GetString()!).Where(changed.Contains).ToList();
			if (paths.Count == 0)
				continue;
			overlapping++;
			Console.WriteLine($"open PR #{pr.GetProperty("number").GetInt32()} ({pr.GetProperty("title").GetString()}) changes {paths.Count} of these files: {string.Join(", ", paths.Take(5))}{(paths.Count > 5 ? ", ..." : "")}");
		}
		Console.WriteLine($"{overlapping} open pull requests change files this pass changes.");
	}
}
