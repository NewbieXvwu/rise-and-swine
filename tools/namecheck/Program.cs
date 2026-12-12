using System.Text;

namespace NameCheck;

internal static class Program
{
	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception e)
		{
			Console.Error.WriteLine($"namecheck: internal error: {e}");
			return 2;
		}
	}

	/// <summary>
	/// The save key site listing (`--save-key-sites`, StringChecks.KeySites):
	/// true with the sites, or false with the problems. The listing is a
	/// before/after proof, so a root it cannot load fails rather than giving
	/// an empty listing that compares equal. The code is read twice, as the
	/// player build sees it and with `UNITY_EDITOR` defined: a file's player
	/// rows come first, then, when the Editor's view of it differs (Editor-only
	/// code such as TestSupport, or an `#if UNITY_EDITOR` branch), its Editor
	/// rows marked `[UNITY_EDITOR]`.
	/// </summary>
	internal static bool SaveKeySites(string root, out List<string> lines)
	{
		var problems = new List<string>();
		var config = Config.Load(root, problems);
		var player = CodeModel.Load(root, problems);
		var editor = CodeModel.Load(root, problems, ["UNITY_EDITOR"]);
		if (problems.Count > 0)
		{
			lines = problems.Distinct().ToList();
			return false;
		}
		static string PathOf(string site) => site[..site.IndexOf('|')];
		var playerSites = StringChecks.KeySites(root, player, config);
		var editorSites = StringChecks.KeySites(root, editor, config);
		var playerByPath = playerSites.ToLookup(PathOf);
		var editorByPath = editorSites.ToLookup(PathOf);
		var sites = new List<string>();
		foreach (var path in playerSites.Concat(editorSites).Select(PathOf).Distinct())
		{
			sites.AddRange(playerByPath[path]);
			if (!playerByPath[path].SequenceEqual(editorByPath[path]))
			{
				sites.AddRange(editorByPath[path].Select(site => "[UNITY_EDITOR] " + site));
			}
		}
		if (sites.Count == 0)
		{
			lines = ["Assets/Scripts: no save key site found"];
			return false;
		}
		lines = sites;
		return true;
	}

	private static int Run(string[] args)
	{
		var root = FindRoot();
		var selfTest = false;
		var formerNames = false;
		var serializedPartFields = false;
		int? selfTestWorkers = null;
		(int Index, int Count)? selfTestShard = null;
		(int Index, int Count)? selfTestPart = null;
		string? selfTestReport = null;
		TimeSpan? selfTestTimeout = null;
		var updateSnapshots = false;
		var writeStyleBaseline = false;
		string? styleBase = null;
		TextWriter? levelInitReport = null;
		var saveKeySites = false;
		var writeEventsDoc = false;
		var writeGameStatesDoc = false;
		for (var i = 0; i < args.Length; i++)
		{
			switch (args[i])
			{
				case "--root":
					if (i + 1 >= args.Length)
					{
						Console.Error.WriteLine("namecheck: --root needs a path");
						return 2;
					}
					root = Path.GetFullPath(args[++i]);
					break;
				case "--self-test":
					selfTest = true;
					break;
				case "--self-test-workers" when i + 1 < args.Length && int.TryParse(args[i + 1], out var workers) && workers > 0:
					// How many processes run the fixture cases; 1 runs them here.
					selfTestWorkers = workers;
					i++;
					break;
				case "--self-test-timeout" when i + 1 < args.Length && double.TryParse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture, out var minutes) && minutes > 0:
					// Minutes the workers may take before they are stopped.
					selfTestTimeout = TimeSpan.FromMinutes(minutes);
					i++;
					break;
				case "--self-test-shard" when i + 1 < args.Length:
					// A worker of --self-test (SelfTestShards): index/count.
					if (!SelfTestShards.IsWorker)
					{
						Console.Error.WriteLine("namecheck: --self-test-shard runs part of the self-test for --self-test; run --self-test instead");
						return 2;
					}
					var shard = args[++i].Split('/');
					if (shard.Length != 2 || !int.TryParse(shard[0], out var index) || !int.TryParse(shard[1], out var count) || index < 0 || index >= count)
					{
						Console.Error.WriteLine($"namecheck: --self-test-shard needs index/count, not {args[i]}");
						return 2;
					}
					selfTest = true;
					selfTestShard = (index, count);
					break;
				case "--self-test-part" when i + 1 < args.Length:
					// Part index/count of --self-test, for CI jobs that run the
					// parts side by side; --self-test-combine checks their reports.
					var part = args[++i].Split('/');
					if (part.Length != 2 || !int.TryParse(part[0], out var partIndex) || !int.TryParse(part[1], out var partCount)
						|| partIndex < 0 || partIndex >= partCount)
					{
						Console.Error.WriteLine($"namecheck: --self-test-part needs index/count, not {args[i]}");
						return 2;
					}
					selfTestPart = (partIndex, partCount);
					break;
				case "--self-test-report" when i + 1 < args.Length:
					selfTestReport = Path.GetFullPath(args[++i]);
					break;
				case "--self-test-combine":
					// The rest of the arguments are the reports of every part.
					var reports = args.Skip(i + 1).ToList();
					if (reports.Count == 0)
					{
						Console.Error.WriteLine("namecheck: --self-test-combine needs the report of every part");
						return 2;
					}
					return SelfTestShards.Combine(reports);
				case "--update-snapshots":
					updateSnapshots = true;
					break;
				case "--write-style-baseline":
					writeStyleBaseline = true;
					break;
				case "--style-base" when i + 1 < args.Length:
					styleBase = args[++i];
					break;
				case "--level-init-report":
					// Prints the level components, their initializers and the
					// reads LevelInitReads found, as Markdown.
					levelInitReport = Console.Out;
					break;
				case "--save-key-sites":
					// Prints every save key call site with its key's patterns
					// (StringChecks.KeySites), to compare before and after a
					// migration to the key catalogues.
					saveKeySites = true;
					break;
				case "--write-events-doc":
					// Writes docs/events.md (EventTopology) from the code.
					writeEventsDoc = true;
					break;
				case "--write-game-states-doc":
					// Writes docs/architecture/game-states.md (GameStateTable) from the code.
					writeGameStatesDoc = true;
					break;
				case "--former-names":
					// The H3c verifier: old serialized keys that only a
					// [FormerlySerializedAs] keeps readable (FormerNames); run
					// after every argument is read, so a later --root counts.
					formerNames = true;
					break;
				case "--serialized-part-fields":
					// The serialized paths that hold a LegacyPartType integer,
					// for I2-7b's asset rewrite (FormerNames.PartFieldReport);
					// run after every argument is read, so a later --root counts.
					serializedPartFields = true;
					break;
				case "--static-state-report":
					// Prints every mutable static member StaticStateChecks finds,
					// with its initializer, resets, writes and whether its type
					// initializer may run early.
					var reportProblems = new List<string>();
					StaticStateChecks.Run(root, reportProblems, Console.Out);
					reportProblems.ForEach(Console.Error.WriteLine);
					return reportProblems.Count == 0 ? 0 : 1;
				case "--static-state":
					// Runs only StaticStateChecks, with the lists that follow
					// instead of tools/namecheck/static-state.txt if any.
					var lists = args.Skip(i + 1).ToList();
					var staticProblems = new List<string>();
					StaticStateChecks.Run(root, staticProblems, lists: lists.Count > 0 ? lists : null);
					staticProblems.ForEach(Console.WriteLine);
					return staticProblems.Count == 0 ? 0 : 1;
				case "--singleton-spelling-report":
					// Prints every Singleton<T>.Instance and .IsInstantiated()
					// site with its verdict, whether or not the rule is on
					// (SingletonSpellingChecks, H3g-1).
					var spellingProblems = new List<string>();
					var spellingSites = SingletonSpellingChecks.Sites(root, spellingProblems);
					foreach (var (file, site) in spellingSites.OrderBy(s => s.File, StringComparer.Ordinal).ThenBy(s => s.Site.Line))
					{
						Console.WriteLine($"{file}:{site.Line}\t{(site.Reason == null ? "short form: " + site.Shorter : "kept: " + site.Reason)}\t{site.Written}");
					}
					Console.WriteLine($"{spellingSites.Count(s => s.Site.Reason == null)} sites the rule rejects once it is on, {spellingSites.Count(s => s.Site.Reason != null)} kept"
						+ $" ({(SingletonSpellingChecks.Enforced ? "on" : "off")}).");
					spellingProblems.ForEach(Console.Error.WriteLine);
					return spellingProblems.Count == 0 ? 0 : 1;
				case "--help":
				case "-h":
					Console.WriteLine("usage: NameCheck [--root <repository>] [--self-test [--self-test-workers <n>] [--self-test-timeout <minutes>] [--self-test-part <i>/<n> --self-test-report <file>]] [--self-test-combine <report>...] [--update-snapshots] [--level-init-report] [--save-key-sites] [--static-state-report] [--static-state [<list>...]] [--singleton-spelling-report] [--former-names] [--serialized-part-fields] [--write-events-doc] [--write-game-states-doc] [--write-style-baseline] [--style-base <ref>]");
					return 0;
				default:
					Console.Error.WriteLine($"namecheck: unknown argument: {args[i]}");
					return 2;
			}
		}

		if (selfTestPart != null && (!selfTest || selfTestShard != null || selfTestWorkers == null || selfTestReport == null))
		{
			// Every part must start the same number of workers, whatever the
			// runner's processor count, for the parts to add up.
			Console.Error.WriteLine("namecheck: --self-test-part goes with --self-test, --self-test-workers and --self-test-report");
			return 2;
		}
		if (formerNames)
		{
			return FormerNames.Report(root, Console.Out);
		}
		if (serializedPartFields)
		{
			return FormerNames.PartFieldReport(root, Console.Out, Console.Error);
		}
		if (selfTest)
		{
			return SelfTest.Run(root, selfTestWorkers, selfTestShard, selfTestTimeout, selfTestPart, selfTestReport);
		}
		if (writeEventsDoc)
		{
			var eventProblems = new List<string>();
			var written = EventTopology.Write(root, eventProblems);
			eventProblems.ForEach(problem => Console.Error.WriteLine($"namecheck: {problem}"));
			if (written)
			{
				Console.WriteLine($"Wrote {EventTopology.DocPath}.");
			}
			return written ? 0 : 1;
		}
		if (writeGameStatesDoc)
		{
			var stateProblems = new List<string>();
			var written = GameStateTable.Write(root, stateProblems);
			stateProblems.ForEach(problem => Console.Error.WriteLine($"namecheck: {problem}"));
			if (written)
			{
				Console.WriteLine($"Wrote {GameStateTable.DocPath}.");
			}
			return written ? 0 : 1;
		}
		if (saveKeySites)
		{
			var listed = SaveKeySites(root, out var sites);
			foreach (var line in listed ? sites : sites.Select(problem => $"namecheck: {problem}"))
			{
				(listed ? Console.Out : Console.Error).WriteLine(line);
			}
			return listed ? 0 : 1;
		}

		var problems = writeStyleBaseline ? new List<string>() : CheckAll(root, updateSnapshots, levelInitReport: levelInitReport, baseRef: styleBase);
		if (!writeStyleBaseline)
		{
			// Not part of CheckAll: the pages describe the code, which the
			// self-test's fixture cases change; EventTopologyCases and
			// GameStateTableCases cover them.
			EventTopology.Check(root, problems);
			GameStateTable.Check(root, problems);
		}
		var notices = new List<string>();
		if (writeStyleBaseline && styleBase == null)
		{
			var origin = StyleChecks.Git(root, "branch", "-r", "--list", "origin/main");
			styleBase = origin.Length > 0 ? StyleChecks.Git(root, "merge-base", "origin/main", "HEAD").Trim() : "HEAD";
		}
		StyleChecks.Run(root, writeStyleBaseline, styleBase, problems, notices);
		foreach (var notice in notices)
		{
			Console.Error.WriteLine("namecheck: " + notice);
		}

		foreach (var problem in problems)
		{
			Console.WriteLine(problem);
		}
		if (problems.Count > 0)
		{
			Console.Error.WriteLine($"\n{problems.Count} problem(s) found.");
			return 1;
		}

		Console.WriteLine("Namecheck passed.");
		return 0;
	}

	/// <summary>
	/// Runs every check. With lookups, also collects the member names the
	/// checks look up (CodeModel.Lookups). With a base ref, the lists that may
	/// only shrink are also compared with the base's. With
	/// regenerateLevelInitReads, the initializer reads snapshot is rewritten
	/// from the code instead of compared with it, as --update-snapshots does
	/// for that snapshot alone (the self-test's fixture keeps its own).
	/// </summary>
	internal static List<string> CheckAll(string root, bool updateSnapshots = false,
		List<(string Check, string Type, string Name)>? lookups = null, TextWriter? levelInitReport = null, string? baseRef = null,
		bool regenerateLevelInitReads = false)
	{
		var problems = new List<string>();
		var config = Config.Load(root, problems);
		var model = CodeModel.Load(root, problems);
		model.Lookups = lookups;
		if (model.Types.Count == 0)
		{
			problems.Add("Assets/Scripts: no C# types found");
		}

		var objectData = new ObjectDataCheck(root, model, config, problems);
		model.Check = "level data";
		objectData.Run();
		model.Check = "";
		LevelInitReads.Run(root, model, config, objectData, problems, updateSnapshots || regenerateLevelInitReads, levelInitReport);
		model.Check = "prefab, scene and asset YAML";
		YamlChecks.Run(root, model, config, problems);
		model.Check = "string names and save keys";
		StringChecks.Run(root, model, config, problems, updateSnapshots);
		PartTypeUses.Run(root, model, baseRef, updateSnapshots, problems);
		LegacyPartIdTable.Run(root, model, baseRef, updateSnapshots, problems);
		LevelIdTables.Run(root, model, baseRef, updateSnapshots, problems);
		LevelDefinitionData.Run(root, updateSnapshots, problems);
		ContraptionBlueprints.Run(root, model, problems);
		model.Check = "animation clips";
		AnimationChecks.Run(root, model, problems);
		model.Check = "";
		ReflectionSites.Run(root, problems);
		SerializedPropertyPaths.Run(root, baseRef, problems);
		SaveDirectoryChecks.Run(root, problems);
		PlayerPrefsChecks.Run(root, problems);
		RenderingChecks.Run(root, problems);
		ThirdPartyAssemblies.Run(root, baseRef, updateSnapshots, problems);
		GameCode.CheckScope(root, problems);
		PhysicsQueryChecks.Run(root, problems);
		FloatMathChecks.Run(root, problems);
		AudioOutputChecks.Run(root, problems);
		WallClockTestChecks.Run(root, problems);
		LegacyAnimationChecks.Run(root, model, problems);
		LegacyTextChecks.Run(root, model, problems);
		PlayerBuildDefines.Run(root, config, problems, updateSnapshots);
		ModdingApiChecks.Run(root, baseRef, updateSnapshots, problems);
		StaticStateChecks.Run(root, problems);
		TestProfileChecks.Run(root, problems);
		HiddenMessages.Run(root, problems);
		TestSessions.Run(root, problems);
		SingletonSpellingChecks.Run(root, problems);
		return problems;
	}

	private static string FindRoot()
	{
		var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
		while (directory != null)
		{
			if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
			{
				return directory.FullName;
			}
			directory = directory.Parent;
		}
		return Directory.GetCurrentDirectory();
	}
}

internal sealed class Config
{
	private readonly Dictionary<string, HashSet<string>> _expected = new(StringComparer.Ordinal);
	private readonly string _root;

	public Dictionary<(string Component, string Member), string> KnownUnresolved { get; } = new();

	/// <summary>Script GUIDs of package scripts (GUID → package path).</summary>
	public Dictionary<string, string> PackageScripts { get; } = new(StringComparer.OrdinalIgnoreCase);

	private Config(string root)
	{
		_root = root;
	}

	public static Config Load(string root, List<string> problems)
	{
		var config = new Config(root);
		config.LoadKnownUnresolved(problems);
		config.LoadPackageScripts(problems);
		return config;
	}

	private void LoadKnownUnresolved(List<string> problems)
	{
		var path = Path.Combine(_root, "tools", "namecheck", "known-unresolved.txt");
		if (!File.Exists(path))
		{
			problems.Add("tools/namecheck/known-unresolved.txt: missing");
			return;
		}

		foreach (var raw in File.ReadLines(path))
		{
			var line = raw.TrimEnd();
			if (line.Length == 0 || line.StartsWith('#'))
			{
				continue;
			}
			var columns = line.Split('\t');
			if (columns.Length < 3)
			{
				problems.Add($"{CodeModel.Relative(_root, path)}: malformed known entry: {line}");
				continue;
			}
			KnownUnresolved[(columns[0], columns[1])] = columns[2];
		}
	}

	private void LoadPackageScripts(List<string> problems)
	{
		var path = Path.Combine(_root, "tools", "namecheck", "package-scripts.txt");
		if (!File.Exists(path))
		{
			problems.Add("tools/namecheck/package-scripts.txt: missing");
			return;
		}
		foreach (var raw in File.ReadLines(path))
		{
			var line = raw.TrimEnd();
			if (line.Length == 0 || line.StartsWith('#'))
			{
				continue;
			}
			var columns = line.Split('\t');
			if (columns.Length < 2)
			{
				problems.Add($"{CodeModel.Relative(_root, path)}: malformed entry: {line}");
				continue;
			}
			PackageScripts[columns[0]] = columns[1];
		}
	}

	public IReadOnlySet<string> Expected(string name)
	{
		if (_expected.TryGetValue(name, out var set))
		{
			return set;
		}

		set = new HashSet<string>(StringComparer.Ordinal);
		var path = Path.Combine(_root, "tools", "namecheck", "expected", name + ".txt");
		if (File.Exists(path))
		{
			foreach (var raw in File.ReadLines(path))
			{
				var line = raw.Trim();
				if (line.Length > 0 && !line.StartsWith('#'))
				{
					set.Add(line);
				}
			}
		}
		_expected[name] = set;
		return set;
	}

	public string ExpectedPath(string name) =>
		Path.Combine(_root, "tools", "namecheck", "expected", name + ".txt");
}
