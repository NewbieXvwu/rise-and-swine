#if UNITY_EDITOR || RS_PLAYER_REPLAY
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Unity.IntegerTime;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using RiseAndSwine.Modding;
using RiseAndSwine.ModLoader;
using RiseAndSwine.Replay;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using RiseAndSwine.Audio;
using RiseAndSwine.Construction;
using RiseAndSwine.Levels;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace RiseAndSwine.Core
{
	public static class PhysicsReplay
	{
		private const string ReportDirectory = "Library/PhysicsReplay";
		private const string LevelDirectory = "Assets/Resources/levels/";
		private const string LoaderSuffix = "_loader.prefab";
		private const int StrictSeed = 20261129;
		private const int MaxSolutionsPerLevel = 6;
		private const int StrictBatchSize = 20;
		private const int StatisticalBatchSize = 1;
		// The seed count of the statistical baseline, whose clocks every
		// statistical run lines up with.
		private const int StatisticalSampleSlots = 50;
		private const int StartOffsetSteps = 64;
		private const int SlotHeadroomSteps = 32;
		// The frame rate cap that leaves replay frames unthrottled. A macOS player
		// runs its main loop on a repeating run loop timer whose interval follows
		// targetFrameRate, and CoreFoundation, which counts it in 24 MHz ticks,
		// stops the process (SIGTRAP, "A CFRunLoopTimer with an interval of 0 is
		// set to repeat") when it rounds to no tick, as 1/int.MaxValue does. One
		// microsecond is 24 ticks and still far shorter than any replay frame.
		private const int UncappedFrameRate = 1000000;
		// Real-time limit for an asset bundle to load before a replay gives up on
		// it, counted as TestTimeout counts it so a system sleep does not use it up.
		private const double BundleLoadTimeoutSeconds = 30;
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			attempt = null;
			stepFailure = null;
			stagingScene = default;
			ProfilePath = null;
			Finished = false;
			previousSilentMode = false;
			Failure = null;
#if UNITY_EDITOR
			ReadsEpisodeAssets = false;
#endif
		}

		private static Attempt attempt;
		private static Exception stepFailure;
		private static Scene stagingScene;

		internal static string ProfilePath { get; private set; }

#if UNITY_EDITOR
		// PHYSICS_REPLAY_EXPORT_PLAN names a file to copy a recording's session
		// plan to, for the macOS players to replay the same batches
		// (tools/physics-replay/compare_macos_players.py for the strict layer,
		// player_statistical.py for the statistical one). Such a run reads
		// episode assets and level loaders from the staged bundles and Resources,
		// as a player does, instead of from the Asset Database.
		private const string ExportPlanVariable = "PHYSICS_REPLAY_EXPORT_PLAN";
		internal static bool UseStagedEpisodeBundles => Environment.GetEnvironmentVariable(ExportPlanVariable) != null;

		// Game code does not reference the replay, so BundleDataObject asks
		// ReplayFixture.EpisodeAsset, which is this method from the first domain
		// load on: a domain load, not a Play session, because it is no state.
		[InitializeOnLoadMethod]
		private static void ProvideEpisodeAssets() => ReplayFixture.EpisodeAsset = EpisodeAsset;

		// While a replay batch or the Editor's SimHost runs, an episode asset comes
		// from the Asset Database instead of the bundle; null otherwise.
		private static Object EpisodeAsset(string bundle, string name, Type type)
		{
			if ((ReadsEpisodeAssets || ProfilePath != null) && !UseStagedEpisodeBundles &&
				bundle.StartsWith("Episode_", StringComparison.Ordinal))
			{
				return LoadEpisodeAsset(bundle, name, type);
			}
			return null;
		}

		// AssetDatabase.LoadAssetAtPath<T>(path) is (T)LoadAssetAtPath(path, typeof(T)).
		private static Object LoadEpisodeAsset(string bundle, string name, Type type)
		{
			string path = $"Assets/BundledAssets/{bundle.ToLowerInvariant()}.unity3d/{name}";
			var asset = AssetDatabase.LoadAssetAtPath(path, type);
			Require(asset, $"Missing replay asset: {path}");
			return asset;
		}
#else
		private const bool UseStagedEpisodeBundles = true;

		// The first exception logged in this replay player, on any thread, from
		// the earliest point a script can listen (subsystem registration, before
		// the first scene loads). A level whose loading threw is not the level the
		// game plays (a player built without the shader e2dTerrain finds by name
		// stopped every level at its terrain), so the batch fails instead of
		// measuring it.
		private static string loggedException;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ListenForExceptions()
		{
			Application.logMessageReceivedThreaded += (message, stackTrace, type) =>
			{
				if (type == LogType.Exception)
				{
					System.Threading.Interlocked.CompareExchange(ref loggedException, $"{message}\n{stackTrace}", null);
				}
			};
		}

		// A replay player (MacReplayBuild) runs one batch of an exported plan per
		// process: -rsReplaySession <session JSON> <batch index>. It quits with 0
		// when the batch has finished and 1 when it failed.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
		private static void RunFromCommandLine()
		{
			try
			{
				string[] args = Environment.GetCommandLineArgs();
				int index = Array.IndexOf(args, "-rsReplaySession");
				Require(index >= 0 && index + 2 < args.Length, "Expected -rsReplaySession <session JSON> <batch index>.");
				BeginBatch(args[index + 1], int.Parse(args[index + 2], CultureInfo.InvariantCulture));
			}
			catch (Exception error)
			{
				Debug.LogException(error);
				Application.Quit(1);
			}
		}
#endif

		// Read by the test after Begin, before it leaves Play mode.
		public static bool Finished { get; private set; }

		private static bool previousSilentMode;

		public static string Failure { get; private set; }

#if UNITY_EDITOR
		// BundleDataObject reads episode assets from the Asset Database while a
		// SimHost session runs in the Editor, instead of from staged bundles.
		internal static bool ReadsEpisodeAssets { get; private set; }

		// Starts the SimHost in this Play session, serving controllers on a local
		// port until one sends "shutdown".
		public static void BeginSimHost(int port)
		{
			Require(Application.isPlaying, "Begin the SimHost in Play mode.");
			previousSilentMode = AudioOutput.SilentMode;
			AudioOutput.SilentMode = true;
			Finished = false;
			Failure = null;
			var host = new GameObject("Physics replay");
			Object.DontDestroyOnLoad(host);
			host.AddComponent<Host>().StartSimHost(SimHost.Run(port, StartSession));
		}

		public static void StopSimHost() => SimHost.StopRequested = true;

		public static bool SimHostRestart => SimHost.RestartRequested;

		private static void StartSession()
		{
			Require(!SingletonSpawner.SpawnDone, "A game session is already running in the test domain.");
			ReplayFixture.ProfilePath = Path.GetFullPath(Path.Combine(ReportDirectory, Guid.NewGuid().ToString("N")));
			Directory.CreateDirectory(ReplayFixture.ProfilePath);
			stagingScene = SceneManager.CreateScene("SplashScreen");
			SceneManager.SetActiveScene(stagingScene);
			SimHost.StartGameSession(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/SingletonSpawner.prefab"));
			ReadsEpisodeAssets = true;
		}

		// Plans a batched replay session before Play mode starts, returning the temp
		// session file path. Splitting across Play sessions resets Time.time and
		// static cooldowns cleanly so filtered runs match full-campaign startTicks.
		public static string PrepareSession(bool statistical, out int batchCount) =>
			PrepareSession(statistical, null, false, out batchCount);

		internal static bool TryPrepareFilteredStrictCheck(string filterOverride, out string sessionPath, out int batchCount)
		{
			Require(Application.isBatchMode, "Run the physics replays in a batch-mode Editor.");
			string platform = $"{Application.platform}-{RuntimeInformation.ProcessArchitecture}".ToLowerInvariant();
			string machine = Application.platform == RuntimePlatform.LinuxEditor ?
				$"{platform}.{CpuSlug(SystemInfo.processorType)}" : platform;
			string baselinePath = Path.Combine("tools", "physics-replay", "baselines", $"{machine}.strict.json");
			if (Application.platform == RuntimePlatform.LinuxEditor && !File.Exists(baselinePath))
			{
				sessionPath = null;
				batchCount = 0;
				return false;
			}
			sessionPath = PrepareSession(false, filterOverride, true, out batchCount);
			return true;
		}

		// Test-only: plans one strict-level batch of the given step count without
		// writing a report or comparing a baseline, for the dark-level light checks.
		// The flush flag lets the failing variant skip the deferred-light flush.
		internal static string PrepareDarkLevelLightCheck(string filterPattern, int steps, bool flushDeferredLightInit, out int batchCount) =>
			PrepareSessionCore(false, filterPattern, false, out batchCount, steps, false, true, flushDeferredLightInit);

		// Test-only: runs load, Running, retry and second Running on the three
		// multi-light and mixed-batch retail trace targets (levels 30 and 32 and
		// the dark sandbox) and checks every pool against docs/research/retail-light-order.md.
		internal static string PrepareRetailLightPoolCheck(out int batchCount)
		{
			const string retailTargets = @"^(episode_6/episode_6_level_(30|32)|episode_6_sandbox/episode_6_dark sandbox)_loader\.prefab$";
			string sessionPath = PrepareSessionCore(false, retailTargets, false, out _, 1, false, true, true);
			SessionStateData session = JsonUtility.FromJson<SessionStateData>(File.ReadAllText(sessionPath));
			var merged = new BatchPlan { startLevelIndex = session.batches[0].startLevelIndex };
			foreach (BatchPlan batch in session.batches)
			{
				merged.levelIndices.AddRange(batch.levelIndices);
				merged.loaderPaths.AddRange(batch.loaderPaths);
			}
			session.batches = new List<BatchPlan> { merged };
			ValidateClockPrecision(session.steps, session.SampleSlots,
				merged.levelIndices[^1] - merged.startLevelIndex, session.timestep);
			session.RetailLightPoolCheck = true;
			batchCount = 1;
			File.WriteAllText(sessionPath, JsonUtility.ToJson(session, true));
			return sessionPath;
		}

		private static string PrepareSession(bool statistical, string filterOverride, bool forceCompare, out int batchCount) =>
			PrepareSessionCore(statistical, filterOverride, forceCompare, out batchCount, null, true, null, true);

		// Test-only: plans the level baker's check. Every selected level runs
		// twice, in separate Play sessions with the same canonical start times:
		// first loaded from its binary data, then from its baked prefab
		// (LevelLoader.DataSource). Each batch of baked runs follows the binary
		// runs of the same levels and compares itself with them as it goes: the
		// loaded scene (LevelSceneSnapshot) and every blueprint's full physics
		// trace, so only the files of a pair that differs stay on disk.
		// CompleteLevelSourceCheck checks those comparisons, the hashes, and the
		// binary runs against the strict baseline when this machine has one.
		// filterPattern null selects every level. borrowedBlueprint: a
		// contraption (TextAsset path) to replay a level that has no blueprint of
		// its own (a sandbox) with, as "<level>/borrowed"; the baseline has no
		// such entry, so only the two loaders are compared. secondSource Bytes
		// compares the binary loader with itself in another Play session: what
		// differs then is not the baked level's doing.
		internal static string PrepareLevelSourceCheck(string filterPattern, out int batchCount, string borrowedBlueprint = null,
			LevelLoader.DataSource secondSource = LevelLoader.DataSource.Baked) =>
			PrepareLevelSourceCheckCore(filterPattern, out batchCount, borrowedBlueprint, secondSource, false);

		// The blueprint the level source checks replay a sandbox with.
		private const string SandboxBorrowedBlueprint = "Assets/TextAsset/episode_6_level_17_contraption.bytes";

		// Writes the level source check of the selected levels (filterPattern
		// null selects every level) to PHYSICS_REPLAY_EXPORT_PLAN for the macOS
		// replay player (compare_macos_players.py level-source), without
		// replaying it: the player runs each batch in its own process, binary
		// then baked, and its last batch completes the check
		// (CompleteLevelSourceCheck). The player's runs are compared with each
		// other, never with this machine's Editor baseline, so the plan records.
		public static string ExportLevelSourcePlan(string filterPattern, out int batchCount)
		{
			Require(Environment.GetEnvironmentVariable(ExportPlanVariable) != null,
				$"{ExportPlanVariable} must name the plan file to write.");
			return PrepareLevelSourceCheckCore(filterPattern, out batchCount, SandboxBorrowedBlueprint, LevelLoader.DataSource.Baked, true);
		}

		private static string PrepareLevelSourceCheckCore(string filterPattern, out int batchCount, string borrowedBlueprint,
			LevelLoader.DataSource secondSource, bool forPlayers)
		{
			string platform = $"{Application.platform}-{RuntimeInformation.ProcessArchitecture}".ToLowerInvariant();
			string machine = Application.platform == RuntimePlatform.LinuxEditor ?
				$"{platform}.{CpuSlug(SystemInfo.processorType)}" : platform;
			bool hasBaseline = File.Exists(Path.Combine("tools", "physics-replay", "baselines", $"{machine}.strict.json"));
			string sessionPath = PrepareSessionCore(false, filterPattern, true, out _, null, false, forPlayers || !hasBaseline, true);
			SessionStateData session = JsonUtility.FromJson<SessionStateData>(File.ReadAllText(sessionPath));
			// The blueprint goes into the plan, so a player, which has no Asset
			// Database, replays the same bytes as the Editor.
			string borrowedData = string.Empty;
			if (!string.IsNullOrEmpty(borrowedBlueprint))
			{
				Require(File.Exists(borrowedBlueprint), $"The borrowed blueprint {borrowedBlueprint} does not exist.");
				borrowedData = Convert.ToBase64String(File.ReadAllBytes(borrowedBlueprint));
			}
			var batches = new List<BatchPlan>();
			foreach (BatchPlan batch in session.batches)
			{
				foreach (bool second in new[] { false, true })
				{
					batches.Add(new BatchPlan
					{
						startLevelIndex = batch.startLevelIndex,
						levelIndices = new List<int>(batch.levelIndices),
						loaderPaths = new List<string>(batch.loaderPaths),
						levelSource = (second ? secondSource : LevelLoader.DataSource.Bytes).ToString(),
						borrowedBlueprint = borrowedBlueprint ?? string.Empty,
						BorrowedBlueprintData = borrowedData,
						ComparesWithFirst = second,
					});
				}
			}
			session.batches = batches;
			session.SecondSource = secondSource.ToString();
			// Both loaders write the loaded scene and their full physics traces,
			// and the comparison requires them to be the same byte for byte: the
			// hash covers only bodies, the trace also colliders, joints, mass,
			// centre of mass, inertia and cooking options before the first step,
			// and the scene every object, component and serialized value.
			session.traceFolder = Path.Combine(ReportDirectory, "level-source-traces");
			if (Directory.Exists(session.traceFolder))
			{
				Directory.Delete(session.traceFolder, true);
			}
			batchCount = batches.Count;
			File.WriteAllText(sessionPath, JsonUtility.ToJson(session, true));
			if (forPlayers)
			{
				// Replaces the copy PrepareSessionCore exported before the batches
				// were split by source.
				File.Copy(sessionPath, Environment.GetEnvironmentVariable(ExportPlanVariable), true);
			}
			return sessionPath;
		}
#endif

		// Compares the two loaders of a PrepareLevelSourceCheck session entry by
		// entry (hash, simulated steps, result, and the full physics trace byte
		// for byte), and the binary loader's entries with the strict baseline
		// unless the session records. Every planned level must have loaded from
		// each source and written its loaded scene from both. Returns the
		// comparison as a Markdown table, also written next to the session's
		// report. The Editor test calls it after the last batch, a replay player
		// at the end of its last batch.
		public static string CompleteLevelSourceCheck(string sessionPath)
		{
			SessionStateData session;
			try
			{
				session = JsonUtility.FromJson<SessionStateData>(File.ReadAllText(sessionPath));
			}
			finally
			{
				CleanupSession(sessionPath);
			}
			var bytes = session.results.Where(row => !row.key.StartsWith(BakedKeyPrefix, StringComparison.Ordinal))
				.ToDictionary(row => row.key, StringComparer.Ordinal);
			var baked = session.results.Where(row => row.key.StartsWith(BakedKeyPrefix, StringComparison.Ordinal))
				.ToDictionary(row => row.key.Substring(BakedKeyPrefix.Length), StringComparer.Ordinal);
			Dictionary<string, Result> expected = null;
			if (!session.record)
			{
				Report baseline = JsonUtility.FromJson<Report>(File.ReadAllText(session.baselinePath));
				var filter = new Regex(session.selection, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
				expected = baseline.results.Where(row => filter.IsMatch(LoaderPath(row.key))).ToDictionary(row => row.key, StringComparer.Ordinal);
			}
			var compared = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (LevelSourceComparison comparison in session.SourceComparisons)
			{
				compared[comparison.Key] = comparison.Difference;
			}
			var loads = session.LevelLoads.ToLookup(load => load.Level, load => load.Source, StringComparer.Ordinal);
			LevelLoader.DataSource secondSource = (LevelLoader.DataSource)Enum.Parse(typeof(LevelLoader.DataSource), session.SecondSource);
			var errors = new List<string>();
			var table = new System.Text.StringBuilder();
			string second = secondSource == LevelLoader.DataSource.Baked ? "Baked prefab" : "Binary data again";
			table.AppendLine($"| Level / blueprint | Binary data: hash, steps, result | {second}: hash, steps, result | Baseline | Equal |");
			table.AppendLine("|---|---|---|---|---|");
			// The loaded scenes first, one row per planned level: a level that
			// wrote no scene from either run, a sandbox too, is missing it.
			foreach (string level in session.batches.Where(batch => !batch.ComparesWithFirst).SelectMany(batch => batch.loaderPaths)
				.Select(LevelName).Distinct().OrderBy(level => level, StringComparer.Ordinal))
			{
				string key = level + SceneSuffix;
				string difference = Compared(compared, key);
				if (difference.Length != 0)
				{
					errors.Add($"{key}: the loaded scenes differ: {difference}");
				}
				// Every attempt required its level to load from the planned
				// source; this is the record that each level did, once per run.
				string first = string.Join(", ", loads[level]);
				string other = string.Join(", ", loads[BakedKeyPrefix + level]);
				bool loadedAsPlanned = first == nameof(LevelLoader.DataSource.Bytes) && other == secondSource.ToString();
				if (!loadedAsPlanned)
				{
					errors.Add($"{key}: loaded from \"{first}\" and \"{other}\", not {LevelLoader.DataSource.Bytes} and {secondSource}");
				}
				table.AppendLine($"| {key} | loaded from {first} | loaded from {other} | | {(difference.Length == 0 && loadedAsPlanned ? "yes" : "NO")} |");
			}
			foreach (string key in bytes.Keys.Union(baked.Keys).OrderBy(key => key, StringComparer.Ordinal))
			{
				bytes.TryGetValue(key, out Result a);
				baked.TryGetValue(key, out Result b);
				Result c = null;
				expected?.TryGetValue(key, out c);
				bool same = a != null && b != null && a.missing == b.missing && a.hash == b.hash &&
					a.simulatedSteps == b.simulatedSteps && a.passes == b.passes && a.runs == b.runs && a.startTicks == b.startTicks;
				if (!same)
				{
					errors.Add($"{key}: binary {Show(a)}, baked {Show(b)}");
				}
				else if (!a.missing)
				{
					string traceDifference = Compared(compared, key);
					if (traceDifference.Length != 0)
					{
						same = false;
						errors.Add($"{key}: the physics traces differ: {traceDifference}");
					}
				}
				if (expected != null && !key.EndsWith(BorrowedSuffix, StringComparison.Ordinal) && (a == null || c == null || a.missing != c.missing ||
					(!a.missing && (a.hash != c.hash || a.simulatedSteps != c.simulatedSteps || a.passes != c.passes))))
				{
					errors.Add($"{key}: binary {Show(a)} differs from the baseline {Show(c)}");
				}
				table.AppendLine($"| {key} | {Show(a)} | {Show(b)} | {(expected == null ? "not compared" : Show(c))} | {(same ? "yes" : "NO")} |");
			}
			if (expected != null)
			{
				foreach (string key in expected.Keys.Except(bytes.Keys))
				{
					errors.Add($"{key}: in the baseline but not run");
				}
			}
			Require(bytes.Count > 0 && bytes.Values.Any(row => !row.missing), "The level source check ran no blueprint.");
			if (errors.Count != 0)
			{
				// The table is the check's report, in a player's evidence too.
				table.AppendLine().AppendLine("Differences:").AppendLine();
				foreach (string error in errors)
				{
					table.AppendLine("- " + error);
				}
			}
			// Where the time went, for the local check's timing line.
			table.AppendLine().AppendLine(string.Format(CultureInfo.InvariantCulture,
				"Time in the batches: {0:0} s, of which {1:0} s writing the loaded scenes, {2:0} s writing the physics traces, {3:0} s comparing the two runs' files.",
				session.totalSeconds, session.SnapshotSeconds, session.TraceSeconds, session.CompareSeconds));
			Debug.Log("Physics replay level source check:\n" + table);
			string reportFolder = Path.GetDirectoryName(Path.GetFullPath(session.outputPath));
			Directory.CreateDirectory(reportFolder);
			File.WriteAllText(Path.Combine(reportFolder, "level-source-check.md"), table.ToString());
			Require(errors.Count == 0, string.Join("\n", errors));
			// Pairs that differ are kept for the diff, and PHYSICS_REPLAY_TRACE
			// keeps them all.
			if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PHYSICS_REPLAY_TRACE")) && Directory.Exists(session.traceFolder))
			{
				Directory.Delete(session.traceFolder, true);
			}
			return table.ToString();
		}

		// What the baked batch recorded for a pair: empty when it was the same,
		// where it first differs otherwise.
		private static string Compared(Dictionary<string, string> compared, string key) =>
			compared.TryGetValue(key, out string difference) ? difference : "the baked run did not compare it";

		// Compares a baked run's file with the binary run's and deletes both when
		// they are the same, unless PHYSICS_REPLAY_TRACE asks to keep them.
		private static LevelSourceComparison CompareWithBytes(string key, string bytesPath, string bakedPath)
		{
			string difference = TraceDifference(bytesPath, bakedPath);
			if (difference == null && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PHYSICS_REPLAY_TRACE")))
			{
				File.Delete(bytesPath);
				File.Delete(bakedPath);
			}
			return new LevelSourceComparison { Key = key, Difference = difference ?? string.Empty };
		}

		private static string SnapshotPath(string level, string sessionFolder)
		{
			string trace = TracePath(level, sessionFolder);
			return trace == null ? null : Path.ChangeExtension(trace, ".scene.txt");
		}

		// Where two trace files first differ, or null when they are the same
		// byte for byte.
		private static string TraceDifference(string bytesPath, string bakedPath)
		{
			if (bytesPath == null || !File.Exists(bytesPath) || bakedPath == null || !File.Exists(bakedPath))
			{
				return $"a trace is missing ({bytesPath}, {bakedPath})";
			}
			if (File.ReadAllBytes(bytesPath).AsSpan().SequenceEqual(File.ReadAllBytes(bakedPath)))
			{
				return null;
			}
			string[] a = File.ReadAllLines(bytesPath);
			string[] b = File.ReadAllLines(bakedPath);
			for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
			{
				string lineA = i < a.Length ? a[i] : "(end)";
				string lineB = i < b.Length ? b[i] : "(end)";
				if (lineA != lineB)
				{
					return $"line {i + 1} of {bytesPath} is \"{lineA}\", baked \"{lineB}\" (both kept)";
				}
			}
			return $"{bytesPath} and {bakedPath} differ in their line endings (both kept)";
		}

		// With PHYSICS_REPLAY_TRACE set to a folder, every attempt writes its
		// physics state there (PhysicsTrace): diff two runs to find the first body
		// that differs. A level source check writes them to its own folder
		// otherwise.
		private static string TracePath(string key, string sessionFolder)
		{
			string folder = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_TRACE");
			if (string.IsNullOrEmpty(folder))
			{
				folder = sessionFolder;
			}
			if (string.IsNullOrEmpty(folder))
			{
				return null;
			}
			Directory.CreateDirectory(folder);
			return Path.Combine(folder, key.Replace('/', '_').Replace(':', '_') + ".txt");
		}

		private static string Show(Result row) =>
			row == null ? "not run" : row.missing ? "no blueprint" : $"{row.hash}, {row.simulatedSteps}, {(row.passes > 0 ? "pass" : "fail")}";


		private const string BakedKeyPrefix = "baked:";
		private const string BorrowedSuffix = "/borrowed";
		private const string SceneSuffix = "/scene";

#if UNITY_EDITOR
		private static string PrepareSessionCore(bool statistical, string filterOverride, bool forceCompare, out int batchCount,
			int? stepsOverride, bool writeReport, bool? recordOverride, bool flushDeferredLightInit)
		{
			if (!Application.isBatchMode)
			{
				throw new InvalidOperationException("Run the physics replays in a batch-mode Editor.");
			}

			int steps = stepsOverride ?? (forceCompare ? 120 : ReadPositiveInt("PHYSICS_REPLAY_STEPS", statistical ? 1000 : 120));
			int samples = statistical ? (forceCompare ? 50 : ReadPositiveInt("PHYSICS_REPLAY_SEEDS", 50)) : 1;
			// The start clocks are spaced as for StatisticalSampleSlots seeds (or
			// PHYSICS_REPLAY_SAMPLE_SLOTS, and never fewer than the seeds run), so a
			// run with fewer seeds, in the Editor or a player, replays the first
			// seeds of the 50-seed baseline at the same clocks.
			int sampleSlots = statistical ?
				Math.Max(samples, forceCompare ? StatisticalSampleSlots : ReadPositiveInt("PHYSICS_REPLAY_SAMPLE_SLOTS", StatisticalSampleSlots)) :
				samples;
			bool record = recordOverride ?? (!forceCompare && Environment.GetEnvironmentVariable("PHYSICS_REPLAY_RECORD") == "1");
			writeReport &= !forceCompare;
			string layer = statistical ? "statistical" : "strict";
			string platform = $"{Application.platform}-{RuntimeInformation.ProcessArchitecture}".ToLowerInvariant();
			// GitHub's Linux runners come with different CPUs, and the strict hashes
			// depend on the CPU vendor (AMD EPYC runners give 202 hashes that differ
			// from an Intel Xeon 6975P-C's, and the same ones at commits far apart),
			// so Linux strict baselines are also keyed by CPU. macOS runs on the
			// maintainer's Mac only.
			string machine = !statistical && Application.platform == RuntimePlatform.LinuxEditor ?
				$"{platform}.{CpuSlug(SystemInfo.processorType)}" : platform;
			string reportName = $"{machine}.{layer}.json";
			string chosenBaseline = forceCompare ? null : Environment.GetEnvironmentVariable("PHYSICS_REPLAY_BASELINE");
			string baselinePath = chosenBaseline ?? Path.Combine("tools", "physics-replay", "baselines", reportName);
			string outputPath = Path.Combine(ReportDirectory, reportName);
			Report baseline = null;
			if (!record && chosenBaseline == null && machine != platform && !File.Exists(baselinePath))
			{
				// A CPU without its own baseline records its report. The Linux CI step
				// then requires it to match one of the other Linux baselines exactly
				// (tools/physics-replay/match_baseline.py): CPUs of the same vendor
				// have given identical hashes so far.
				Debug.LogWarning($"No strict physics replay baseline for this CPU ({SystemInfo.processorType}) at " +
					$"{baselinePath}. This run records {outputPath} and compares nothing itself; compare it with " +
					"tools/physics-replay/match_baseline.py (tools/physics-replay/README.md).");
				record = true;
			}
			if (!record)
			{
				Require(File.Exists(baselinePath), $"No physics replay baseline at {baselinePath}. Record this platform first.");
				baseline = JsonUtility.FromJson<Report>(File.ReadAllText(baselinePath));
			}
			string explicitFilter = filterOverride ?? (forceCompare ? null : Environment.GetEnvironmentVariable("PHYSICS_REPLAY_FILTER"));
			string selection = explicitFilter ?? baseline?.selection ?? ".*";
			var filter = new Regex(selection, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
			string[] allPaths = AssetDatabase.FindAssets("t:Prefab", new[] { LevelDirectory.TrimEnd('/') })
				.Select(AssetDatabase.GUIDToAssetPath)
				.Where(path => path.EndsWith(LoaderSuffix, StringComparison.Ordinal))
				.OrderBy(path => path, StringComparer.Ordinal)
				.ToArray();
			var selected = allPaths
				.Select((path, canonicalIndex) => (path, canonicalIndex))
				.Where(entry => filter.IsMatch(entry.path.Substring(LevelDirectory.Length)))
				.ToArray();
			Require(selected.Length > 0, "The replay filter selected no levels.");

			float timestep = Time.fixedDeltaTime;
			if (baseline != null)
			{
				Require(baseline.platform == platform, $"Replay platform differs from {baselinePath}.");
				Require(baseline.steps == steps && baseline.timestep == timestep, $"Replay timing differs from {baselinePath}.");
				Require(statistical || baseline.unity == Application.unityVersion, $"Strict replay baseline uses Unity {baseline.unity}.");
				var recordedLevels = baseline.results.Select(row => LoaderPath(row.key)).ToHashSet(StringComparer.Ordinal);
				var selectedLevels = selected.Select(entry => entry.path.Substring(LevelDirectory.Length));
				var selectedLevelSet = selectedLevels.ToHashSet(StringComparer.Ordinal);
				bool subsetAllowed = statistical ||
					(explicitFilter != null && !string.Equals(explicitFilter, baseline.selection ?? ".*", StringComparison.Ordinal));
				Require(subsetAllowed ? recordedLevels.IsSupersetOf(selectedLevels) : recordedLevels.SetEquals(selectedLevels),
					subsetAllowed ? $"The {layer} baseline does not cover all selected levels." :
					"Strict replay requires a baseline recorded with the same level selection.");
				if (statistical)
				{
					var staleKeys = baseline.results
						.Where(row => !row.missing && row.staleClock && selectedLevelSet.Contains(LoaderPath(row.key)))
						.Select(row => row.key)
						.ToArray();
					Require(staleKeys.Length == 0,
						$"The {layer} baseline marks {staleKeys.Length} selected entries as staleClock " +
						$"(for example {string.Join(", ", staleKeys.Take(3))}). Re-record them under the batched clock before comparing.");
				}
			}

			int batchSize = statistical ? StatisticalBatchSize : StrictBatchSize;
			var batches = new List<BatchPlan>();
			BatchPlan currentBatch = null;
			int currentGroup = -1;
			foreach (var (path, canonicalIndex) in selected)
			{
				int group = canonicalIndex / batchSize;
				if (group != currentGroup)
				{
					currentGroup = group;
					currentBatch = new BatchPlan { startLevelIndex = group * batchSize };
					batches.Add(currentBatch);
				}
				currentBatch.levelIndices.Add(canonicalIndex);
				currentBatch.loaderPaths.Add(path);
			}
			int maxLocalLevel = batches.Max(batch => batch.levelIndices[^1] - batch.startLevelIndex);
			ValidateClockPrecision(steps, sampleSlots, maxLocalLevel, timestep);

			string sessionId = Guid.NewGuid().ToString("N");
			string profileRoot = Path.GetFullPath(Path.Combine(ReportDirectory, $"profiles.{sessionId}"));
			Directory.CreateDirectory(profileRoot);
			var session = new SessionStateData
			{
				statistical = statistical,
				record = record,
				writeReport = writeReport,
				flushDeferredLightInit = flushDeferredLightInit,
				steps = steps,
				samples = samples,
				SampleSlots = sampleSlots,
				levelCount = selected.Length,
				baselinePath = baselinePath,
				outputPath = outputPath,
				profileRoot = profileRoot,
				platform = platform,
				selection = selection,
				timestep = timestep,
				batches = batches,
			};
			batchCount = session.batches.Count;
			Directory.CreateDirectory(ReportDirectory);
			string sessionPath = Path.Combine(ReportDirectory, $"session.{sessionId}.json");
			File.WriteAllText(sessionPath, JsonUtility.ToJson(session, true));
			if (Environment.GetEnvironmentVariable(ExportPlanVariable) is { } planPath)
			{
				Require(record, "Only a recording exports its plan for the players.");
				File.Copy(sessionPath, planPath, true);
			}
			return sessionPath;
		}

		internal static void ValidateClockPrecision(int steps, int samples, int maxLocalLevel, float timestep)
		{
			double slotSteps = (double)steps + SlotHeadroomSteps;
			double maxSlot = ((double)maxLocalLevel * MaxSolutionsPerLevel + (MaxSolutionsPerLevel - 1)) * samples + (samples - 1);
			double lastStartSteps = StartOffsetSteps + maxSlot * slotSteps;
			double lastStartSeconds = lastStartSteps * timestep;
			float spacing = Float32StepSpacing(lastStartSeconds);
			Require(double.IsFinite(lastStartSeconds) && lastStartSteps <= long.MaxValue && spacing < timestep,
				$"Replay configuration exceeds float32 Time.time resolution ({steps} steps, {samples} seeds, " +
				$"last slot start {lastStartSeconds:0.###} s has float32 spacing {spacing:0.######} s >= timestep {timestep:0.######} s).");
		}

		private static float Float32StepSpacing(double seconds)
		{
			float value = (float)seconds;
			if (!float.IsFinite(value) || value < 0f)
			{
				return float.PositiveInfinity;
			}
			if (value < 1f)
			{
				return (float)Math.Pow(2.0, -23);
			}
			int bits = BitConverter.SingleToInt32Bits(value);
			int exponent = ((bits >> 23) & 0xff) - 127;
			return (float)Math.Pow(2.0, exponent - 23);
		}
#endif

		// Every attempt starts from the same fresh save, as a player starts a
		// level with the save it has: in-level collection and statue writes
		// must not carry into the next attempt. WPFPrefs saves to
		// ReplayFixture.ProfilePath; ProfilePath follows it, because it also
		// makes BundleDataObject read episode assets from the Asset Database.
		private static void PrepareAttempt(string profileRoot)
		{
			string attemptProfile = Path.Combine(profileRoot, "attempt");
			if (Directory.Exists(attemptProfile))
			{
				Directory.Delete(attemptProfile, true);
			}
			Directory.CreateDirectory(attemptProfile);
			ProfilePath = attemptProfile;
			ReplayFixture.ProfilePath = attemptProfile;
			GameProgress.ReloadForReplay();
			PlayerProgress playerProgress = Singleton<PlayerProgress>.Instance;
			if (playerProgress)
			{
				playerProgress.ReloadForReplay();
			}
		}

		// Removes temporary session state and scratch profile folders after completion or failure.
		public static void CleanupSession(string sessionPath)
		{
			if (string.IsNullOrEmpty(sessionPath))
			{
				return;
			}
			string profileRoot = null;
			if (File.Exists(sessionPath))
			{
				try
				{
					profileRoot = JsonUtility.FromJson<SessionStateData>(File.ReadAllText(sessionPath))?.profileRoot;
				}
				catch
				{
					// Always remove the temp file even if a batch wrote invalid JSON.
				}
				File.Delete(sessionPath);
			}
			if (!string.IsNullOrEmpty(profileRoot) && Directory.Exists(profileRoot))
			{
				Directory.Delete(profileRoot, true);
			}
			ReplayFixture.ProfilePath = null;
			// Otherwise it outlives the session, pointing at the deleted folder.
			ProfilePath = null;
			// The launch hook and seed live across a frame of the batch coroutine;
			// leaving Play mode there skips its finally, and without a domain
			// reload they would reach the next session or test.
			ReplayFixture.HudInput = null;
			ReplayFixture.AttemptSeed = null;
		}

		// Starts one batch of a prepared replay in the current Play session.
		public static void BeginBatch(string sessionPath, int batchIndex)
		{
			Require(Application.isPlaying, "Begin a physics replay in Play mode.");
			previousSilentMode = AudioOutput.SilentMode;
			// The setter installs the SilentAudioWatcher when it turns silent mode on.
			AudioOutput.SilentMode = Environment.GetEnvironmentVariable("RS_REAL_AUDIO") != "1";
			Finished = false;
			Failure = null;
			attempt = null;
			stagingScene = default;
			var host = new GameObject("Physics replay");
			Object.DontDestroyOnLoad(host);
			host.AddComponent<Host>().StartBatch(sessionPath, batchIndex);
		}

		public static void CompleteSession(string sessionPath)
		{
			SessionStateData session;
			try
			{
				session = JsonUtility.FromJson<SessionStateData>(File.ReadAllText(sessionPath));
			}
			finally
			{
				CleanupSession(sessionPath);
			}

			string layer = session.statistical ? "statistical" : "strict";
			var report = new Report
			{
				unity = Application.unityVersion,
				platform = session.platform,
				selection = session.selection,
				steps = session.steps,
				timestep = session.timestep,
				seconds = session.totalSeconds,
				ModSession = session.ModSession,
				results = session.results,
			};
			if (session.writeReport)
			{
				Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(session.outputPath)));
				File.WriteAllText(session.outputPath, JsonUtility.ToJson(report, true) + "\n");
			}
			Debug.Log($"Physics replay {layer}: {session.levelCount} levels, {report.results.Sum(row => row.runs)} attempts " +
				$"in {report.seconds:0.00}s.{(session.writeReport ? $" Report: {session.outputPath}" : string.Empty)}");
			Require(report.results.Any(row => row.runs != 0), "No selected level supplied a replayable blueprint.");
			if (!session.record)
			{
				Report baseline = JsonUtility.FromJson<Report>(File.ReadAllText(session.baselinePath));
				var filter = new Regex(session.selection, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
				Compare(report, baseline, session.statistical, filter);
			}
		}

		private sealed class Host : MonoBehaviour
		{
			public void StartBatch(string sessionPath, int batchIndex) => StartCoroutine(Drive(RunBatch(sessionPath, batchIndex)));

			public void StartSimHost(IEnumerator routine) => StartCoroutine(Drive(routine));

			// Steps nested iterators itself (SimHost.Flatten), so that an exception
			// anywhere ends the replay with its message instead of a stalled coroutine.
			private static IEnumerator Drive(IEnumerator run)
			{
				var flat = SimHost.Flatten(run, e => Failure = $"{e.GetType().Name}: {e.Message}\n{e.StackTrace}");
				try
				{
					while (flat.MoveNext())
					{
						yield return flat.Current;
					}
				}
				finally
				{
					// Runs the batch's own finally blocks when this one is
					// disposed early. Unity does not dispose a coroutine it stops,
					// so ReplayJobWorkers also restores on leaving Play mode.
					((IDisposable)flat).Dispose();
				}
				AudioOutput.SilentMode = previousSilentMode;
				Finished = true;
#if !UNITY_EDITOR
				string exception = System.Threading.Volatile.Read(ref loggedException);
				if (Failure == null && exception != null)
				{
					Failure = $"The game logged an exception during the replay: {exception}";
				}
				if (Failure != null)
				{
					Debug.LogError(Failure);
				}
				Application.Quit(Failure == null ? 0 : 1);
#endif
			}
		}

		private static IEnumerator RunBatch(string sessionPath, int batchIndex)
		{
			SessionStateData session = JsonUtility.FromJson<SessionStateData>(File.ReadAllText(sessionPath));
			BatchPlan batch = session.batches[batchIndex];
			bool statistical = session.statistical;
			int steps = session.steps;
			int samples = session.samples;
			// Plans written before SampleSlots existed space the clocks by samples.
			int sampleSlots = Math.Max(samples, session.SampleSlots);

			ModSessionInfo modSession = ModLoaderRuntime.Session;
			Require(!modSession.IsProfile && modSession.LoadedModIds.Count == 0,
				$"PhysicsReplay requires an unmodded session (got {modSession.Kind}, {modSession.LoadedModIds.Count} mod(s)).");
			session.ModSession = CaptureModSessionReport(modSession);

			var priorLoop = PlayerLoop.GetCurrentPlayerLoop();
			var replayLoop = PlayerLoop.GetCurrentPlayerLoop();
			Require(InsertPhysicsStep(ref replayLoop), "Unity's fixed-update loop has no 3D physics phase.");
			var oldSimulation = Physics.simulationMode;
			var oldRandom = Random.state;
			var oldCapture = Time.captureDeltaTimeRational;
			float oldMaximum = Time.maximumDeltaTime;
			float oldScale = Time.timeScale;
			int oldVSync = QualitySettings.vSyncCount;
			int oldRenderInterval = OnDemandRendering.renderFrameInterval;
			int oldFrameRate = Application.targetFrameRate;
			bool oldBackground = Application.runInBackground;
			// Set once PrepareAttempt has (re)made the attempt save folder.
			bool attemptProfileMade = false;
			bool oldDeterministicAudioClock = AudioManager.ReplayDeterministicAudioClock;
			bool oldSkipNetwork = NetworkManager.SkipNetworkChecksForTests;
			bool oldSkipOnlineLogin = HatchManager.SkipOnlineLoginForTests;
			float timestep = session.timestep;
			bool flushDeferredLightInit = session.flushDeferredLightInit;
			LevelLoader.DataSource? levelSource = string.IsNullOrEmpty(batch.levelSource) ? (LevelLoader.DataSource?)null :
				(LevelLoader.DataSource)Enum.Parse(typeof(LevelLoader.DataSource), batch.levelSource);
			// The second run of a level source check, whose keys and files carry
			// the baked prefix, also when it loads the binary data again.
			bool secondRun = batch.ComparesWithFirst;
			string keyPrefix = secondRun ? BakedKeyPrefix : string.Empty;
			string stepHashPath = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_STEP_HASHES");
			var stopwatch = Stopwatch.StartNew();
			// What the level source check spends its time on, for its report.
			var snapshotTime = new Stopwatch();
			var compareTime = new Stopwatch();
			TimeSpan traceTime = TimeSpan.Zero;
			Scene replayScene = default;
			var batchResults = new List<Result>();
			var batchComparisons = new List<LevelSourceComparison>();
			var batchLoads = new List<LevelLoad>();
			// The blueprint a sandbox replays, from the plan's bytes, made when a
			// level first needs it (as the Editor once loaded the asset).
			TextAsset borrowed = null;
			Require(string.IsNullOrEmpty(batch.borrowedBlueprint) || !string.IsNullOrEmpty(batch.BorrowedBlueprintData),
				$"The plan has no data for the borrowed blueprint {batch.borrowedBlueprint}.");

			try
			{
				AudioManager.ReplayDeterministicAudioClock = true;
				Physics.simulationMode = SimulationMode.Script;
				// One result per physics step (ReplayJobWorkers).
				ReplayJobWorkers.RunOnMainThread();
				// The float timestep converts to one clock tick less than the fixed
				// step, so a frame would skip its physics step every 2.8M frames.
				Time.captureDeltaTime = timestep;
				var clock = Time.captureDeltaTimeRational.Ticks;
				Time.captureDeltaTimeRational = new RationalTime(
					(long)Math.Round(timestep * (double)clock.Numerator / clock.Denominator), clock);
				Time.maximumDeltaTime = timestep;
				Time.timeScale = 0;
				PlayerLoop.SetPlayerLoop(replayLoop);
				AnimationPlayback.RefreshPlayerLoopInstallation();
				OnDemandRendering.renderFrameInterval = 1000;

				NetworkManager.SkipNetworkChecksForTests = true;
				HatchManager.SkipOnlineLoginForTests = true;
				Require(!SingletonSpawner.SpawnDone, "A game session is already running in the test domain.");
				ProfilePath = Path.GetFullPath(Path.Combine(session.profileRoot, batchIndex.ToString(CultureInfo.InvariantCulture)));
				Directory.CreateDirectory(ProfilePath);
				ReplayFixture.ProfilePath = ProfilePath;
				string batchProfile = ProfilePath;
				stagingScene = SceneManager.CreateScene("SplashScreen");
				SceneManager.SetActiveScene(stagingScene);
				GameObject spawner;
#if UNITY_EDITOR
				if (!UseStagedEpisodeBundles)
				{
					spawner = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/SingletonSpawner.prefab");
				}
				else
#endif
				{
					// The spawner is not in Resources; every level loader refers to it.
					spawner = LoadReplayLoader(batch.loaderPaths[0]).ReplaySpawner;
				}
				Require(spawner, "The replay needs the game's singleton spawner.");
				Object.Instantiate(spawner);
				Singleton<GuiManager>.Instance.IsEnabled = false;
				// The fixture has local progress and no account to log in to.
				Singleton<HatchManager>.Instance.enabled = false;

				QualitySettings.vSyncCount = 0;
				Application.targetFrameRate = UncappedFrameRate;
				Application.runInBackground = true;
				var timeout = new TestTimeout(BundleLoadTimeoutSeconds);
				while (!Bundle.initialized && !timeout.Expired())
				{
					yield return null;
				}
				Require(Bundle.initialized, "Startup bundles failed to load from Assets/StreamingAssets/AssetBundles.");

				var interval = Time.captureDeltaTimeRational;
				long slotSteps = steps + SlotHeadroomSteps;

				for (int i = 0; i < batch.loaderPaths.Count; i++)
				{
					string path = batch.loaderPaths[i];
					int localLevel = batch.levelIndices[i] - batch.startLevelIndex;
					var loader = LoadReplayLoader(path);
					string episodeBundle = loader.AssetBundleName;
					if (UseStagedEpisodeBundles && !string.IsNullOrEmpty(episodeBundle) && !Bundle.IsBundleLoaded(episodeBundle))
					{
						Bundle.LoadBundleAsync(episodeBundle);
						timeout = new TestTimeout(BundleLoadTimeoutSeconds);
						while (!Bundle.IsBundleLoaded(episodeBundle) && !timeout.Expired())
						{
							yield return null;
						}
						Require(Bundle.IsBundleLoaded(episodeBundle), $"Failed to load {episodeBundle} for {path}.");
					}
					Require(levelSource != LevelLoader.DataSource.Baked || loader.BakedLevel != null,
						$"{path} has no baked level to load.");
					string level = LevelName(path);
					// Each attempt begins with freshly instantiated level objects and joints.
					var entries = new List<Result>();
					for (int solution = 0; solution < entries.Count || solution == 0; solution++)
					{
						for (int sample = 0; sample < samples; sample++)
						{
							long localSlot = ((long)localLevel * MaxSolutionsPerLevel + solution) * sampleSlots + sample;
							long targetTicks = (StartOffsetSteps + localSlot * slotSteps) * interval.Count;
							// Pin each attempt's starting scaled clock deterministically from its
							// canonical slot within the batch so filtered and full-campaign runs match.
							yield return AdvanceClock(targetTicks, interval);
							if (Singleton<AudioManager>.Instance)
							{
								Singleton<AudioManager>.Instance.ResetForReplay();
							}
							long startTicks = Time.timeAsRational.Count;
							Require(startTicks == targetTicks, $"Expected startTicks {targetTicks}, got {startTicks} in {level}.");
							attemptProfileMade = true;
							PrepareAttempt(session.profileRoot);
							int seed = statistical ? StrictSeed + sample : StrictSeed;
							Random.InitState(seed);
							GameTime.Pause(false);
							if (session.RetailLightPoolCheck && level == DarkSandboxLevel)
							{
								AddRetailSandboxParts();
							}
							// Each attempt gets a new PhysX scene. Actors that an earlier
							// attempt or the session added and removed would change it.
							replayScene = SceneManager.CreateScene(loader.SceneName, new CreateSceneParameters(LocalPhysicsMode.Physics3D));
							SceneManager.SetActiveScene(replayScene);
							ReplayFixture.Scene = replayScene.GetPhysicsScene();
							LevelLoader.DataSource loadedFrom = InstantiateLoader(loader, levelSource, level);
							yield return null;

							var manager = Object.FindAnyObjectByType<LevelManager>();
							Require(manager && manager.gameObject.scene == replayScene, $"Level manager failed to load for {level}.");
							if (levelSource.HasValue && solution == 0 && sample == 0)
							{
								batchLoads.Add(new LevelLoad { Level = keyPrefix + level, Source = loadedFrom.ToString() });
								// The level as the game sees it once it has loaded and
								// started, before any blueprint is built (the Editor
								// only: LevelSceneSnapshot reads SerializedObject), and
								// what PhysX has made of its bodies, colliders and
								// joints, apart from the first step's snapshot: the
								// only physics a level without a blueprint shows.
								string snapshot = SnapshotPath(keyPrefix + level, session.traceFolder);
								snapshotTime.Start();
								using (var writer = new StreamWriter(snapshot, false))
								{
#if UNITY_EDITOR
									LevelSceneSnapshot.Write(replayScene, writer);
#endif
									PhysicsTrace.WriteSnapshot(replayScene, writer, "physics once loaded");
								}
								snapshotTime.Stop();
								if (secondRun)
								{
									compareTime.Start();
									batchComparisons.Add(CompareWithBytes(level + SceneSuffix, SnapshotPath(level, session.traceFolder), snapshot));
									compareTime.Stop();
								}
							}
							// Every shipped template comes from the loader, and the clones
							// enter PhysX in reverse loader order, as in the original game.
							int[] records = manager.DynamicObjectTemplates
								.Select(template => template.GetComponent<DynamicObject>().LoaderRecord).ToArray();
							Require(records.All(record => record >= 0) && records.Zip(records.Skip(1), (a, b) => a >= b).All(ordered => ordered),
								$"The dynamic object templates of {level} are not in reverse loader order: {string.Join(", ", records)}.");
							if (manager.IsDarkLevel)
							{
								RequireLoadLightPool(level, replayScene);
							}
							if (session.RetailLightPoolCheck)
							{
								yield return RunRetailLightPoolSequence(level, manager, replayScene);
								yield return UnloadRetailLightPoolScene(replayScene, stagingScene);
								replayScene = default;
								if (level == "episode_6/episode_6_level_32")
								{
									// Cold reload from the profile written during Running: in
									// retail, reload's load pool matches load, reload+Running
									// adds the four TNTBox lights, and retry keeps them.
									// GameTime.Pause(false) sets Time.timeScale = 1, so the
									// reload/Running/retry frames advance the clock (~6 ticks
									// inside the level's 6 * 1 * 33 = 198-tick slot headroom),
									// and the next level's startTicks == targetTicks Require
									// catches any overrun.
									Random.InitState(seed);
									GameTime.Pause(false);
									replayScene = SceneManager.CreateScene(loader.SceneName,
										new CreateSceneParameters(LocalPhysicsMode.Physics3D));
									SceneManager.SetActiveScene(replayScene);
									ReplayFixture.Scene = replayScene.GetPhysicsScene();
									InstantiateLoader(loader, null, level);
									yield return null;

									var reloadedManager = Object.FindAnyObjectByType<LevelManager>();
									Require(reloadedManager && reloadedManager.gameObject.scene == replayScene,
										$"Level manager failed to reload for {level}.");
									RequireLoadLightPool(level, replayScene);
									yield return RunRetailReloadRetrySequence(level, reloadedManager, replayScene);
									yield return UnloadRetailLightPoolScene(replayScene, stagingScene);
									replayScene = default;
								}
								batchResults.Add(new Result { key = level, runs = 1 });
								break;
							}
							var blueprints = manager.ThreeStarContraptions
								.Where(asset => asset && asset != manager.OneStarContraption).ToArray();
							bool borrows = !manager.OneStarContraption && blueprints.Length == 0 && !string.IsNullOrEmpty(batch.borrowedBlueprint);
							if (borrows && !borrowed)
							{
								borrowed = new TextAsset(Convert.FromBase64String(batch.BorrowedBlueprintData));
								borrowed.name = Path.GetFileNameWithoutExtension(batch.borrowedBlueprint);
							}
							Require(1 + blueprints.Length <= MaxSolutionsPerLevel,
								$"Level {level} has {1 + blueprints.Length} blueprints (max {MaxSolutionsPerLevel}).");
							if (solution == 0 && sample == 0)
							{
								entries.Add(new Result { key = $"{keyPrefix}{level}/one-star" });
								if (blueprints.Length == 0)
								{
									entries.Add(new Result { key = $"{keyPrefix}{level}/three-star", missing = true });
								}
								for (int blueprintIndex = 0; blueprintIndex < blueprints.Length; blueprintIndex++)
								{
									string label = blueprintIndex == 0 ? "three-star" : $"three-star-{blueprintIndex + 1}";
									entries.Add(new Result { key = $"{keyPrefix}{level}/{label}" });
								}
								if (borrows)
								{
									entries.Add(new Result { key = $"{keyPrefix}{level}{BorrowedSuffix}" });
								}
							}
							var result = entries[solution];
							if (!statistical)
							{
								result.startTicks = startTicks;
							}
							var blueprint = solution == 0 ? manager.OneStarContraption :
								solution - 1 < blueprints.Length ? blueprints[solution - 1] :
								result.key.EndsWith(BorrowedSuffix, StringComparison.Ordinal) && borrows ? borrowed : null;
							if (blueprint)
							{
								// Observe the goal transition without running the results/rewards screen.
								manager.InGameGUI.LevelCompleteMenu.enabled = false;
								manager.SetGameState(LevelManager.GameState.Building);
								manager.ConstructionUI.ClearContraption();
								var dataset = WPFPrefs.LoadContraptionDataset(blueprint);
								Require(dataset.ContraptionDatasetList.Count != 0, $"Empty blueprint for {result.key}.");
								manager.CurrentGameMode.BuildContraption(dataset);
								Require(manager.ContraptionProto.FindPig(), $"The blueprint for {result.key} did not build a pig.");
								foreach (var pig in manager.ContraptionProto.GetComponentsInChildren<Pig>())
								{
									RepairMissingExpressionAudio(pig);
								}
								yield return null;

								// Play goes out in the input phase of the launch frame,
								// as a player's Play does: GuiManager.Update sends it
								// before IngameCamera.Update, so scene fans, dynamic
								// collectables and RigidbodyFreezer see it and the
								// camera follows from that same frame. SimAttempt
								// launches the SimHost's and the players' attempts the
								// same way.
								SetAttemptSeed(seed, "the launch of " + result.key);
								bool launched = false;
								ReplayFixture.HudInput = () =>
								{
									if (launched)
									{
										return;
									}
									launched = true;
									EventManager.Send(new UIEvent(UIEvent.Type.Play));
								};
								try
								{
									yield return null;
								}
								finally
								{
									ReplayFixture.HudInput = null;
									ReplayFixture.AttemptSeed = null;
								}
								Require(launched, $"GuiManager.Update did not run the launch of {result.key}.");
								// No fallback to setting Running: a Play the game refuses
								// (GameMode ignores it while ConstructionUI reports a drag)
								// is a failure to look at, not something to start anyway.
								Require(manager.ContraptionRunning, $"Play did not start {result.key}.");
								if (flushDeferredLightInit && manager.LightManager != null)
								{
									FlushPendingLightUpdates(manager.LightManager);
								}
								stepFailure = null;
								attempt = new Attempt(replayScene, statistical, timestep);
								attempt.Key = result.key;
								attempt.TracePath = TracePath(result.key, session.traceFolder);
								attempt.StepHashes = stepHashPath == null ? null : new List<ulong>();
								for (int tick = 1; tick <= steps; tick++)
								{
									yield return null;
									if (stepFailure != null)
									{
										ExceptionDispatchInfo.Capture(stepFailure).Throw();
									}
									if (attempt.Steps != tick && !GameTime.IsPaused())
									{
										throw new InvalidOperationException($"Expected physics step {tick}, got {attempt.Steps} in {result.key}.");
									}
									if (manager.HasCompleted || manager.gameState == LevelManager.GameState.Building ||
										GameTime.IsPaused())
									{
										break;
									}
									if (tick == 1)
									{
										EventManager.Send(new UIEvent(UIEvent.Type.ActivateEngines));
										EventManager.Send(new UIEvent(UIEvent.Type.ActivateRockets));
										foreach (var glove in manager.ContraptionRunning.GetComponentsInChildren<SpringBoxingGlove>())
										{
											glove.ProcessTouch();
										}
									}
								}

								result.runs++;
								if (manager.HasCompleted)
								{
									result.passes++;
									if (statistical)
									{
										// The completion time of every passing seed, the
										// statistical layer's other measure of feel.
										result.CompletionSteps.Add(attempt.Steps);
									}
								}
								if (!statistical)
								{
									result.hash = attempt.Hash.ToString("x16", CultureInfo.InvariantCulture);
									result.simulatedSteps = attempt.Steps;
								}
								if (stepHashPath != null)
								{
									// The trajectory hash after every step, to find the first step
									// at which two runs part (tools/physics-replay/compare_macos_players.py).
									File.AppendAllText(stepHashPath, result.key + "\t" + string.Join(",",
										attempt.StepHashes.Select(hash => hash.ToString("x16", CultureInfo.InvariantCulture))) + "\n");
								}
								attempt.Close();
								traceTime += attempt.TraceTime;
								attempt = null;
								if (secondRun)
								{
									string key = result.key.Substring(BakedKeyPrefix.Length);
									compareTime.Start();
									batchComparisons.Add(CompareWithBytes(key, TracePath(key, session.traceFolder), TracePath(result.key, session.traceFolder)));
									compareTime.Stop();
								}
							}
							else
							{
								result.missing = true;
							}

							ReplayFixture.Scene = null;
							SceneManager.SetActiveScene(stagingScene);
							Time.timeScale = 0;
							if (Singleton<AudioManager>.Instance)
							{
								Singleton<AudioManager>.Instance.ResetForReplay();
							}
							yield return SceneManager.UnloadSceneAsync(replayScene);
							replayScene = default;
							ProfilePath = batchProfile;
							ReplayFixture.ProfilePath = batchProfile;
							if (result.missing)
							{
								break;
							}
						}
					}
					batchResults.AddRange(entries);
				}
			}
			finally
			{
				// Only a failed batch still has a trace open here. Closing flushes it and
				// can throw (full disk); that must not skip the restores below or hide
				// the failure that got us here.
				try
				{
					attempt?.Close();
				}
				catch (Exception error)
				{
					Debug.LogException(error);
				}
				attempt = null;
				stepFailure = null;
				ReplayFixture.Scene = null;
				AudioManager.ReplayDeterministicAudioClock = oldDeterministicAudioClock;
				if (Singleton<AudioManager>.Instance)
				{
					Singleton<AudioManager>.Instance.ResetForReplay();
				}
				if (replayScene.IsValid())
				{
					SceneManager.SetActiveScene(stagingScene);
					SceneManager.UnloadSceneAsync(replayScene);
				}
				RestorePlayerLoop(priorLoop);
				Physics.simulationMode = oldSimulation;
				ReplayJobWorkers.Restore();
				Random.state = oldRandom;
				Time.captureDeltaTimeRational = oldCapture;
				Time.maximumDeltaTime = oldMaximum;
				Time.timeScale = oldScale;
				QualitySettings.vSyncCount = oldVSync;
				OnDemandRendering.renderFrameInterval = oldRenderInterval;
				Application.targetFrameRate = oldFrameRate;
				Application.runInBackground = oldBackground;
				NetworkManager.SkipNetworkChecksForTests = oldSkipNetwork;
				HatchManager.SkipOnlineLoginForTests = oldSkipOnlineLogin;
				if (borrowed)
				{
					Object.Destroy(borrowed);
				}
				// The attempt's save folder, last and only if this batch made it
				// (not some older folder of that name). A player whose batch fails
				// quits without CompleteSession, which deletes the rest of the
				// session's profile root; a failed delete must not hide the batch's
				// own failure.
				string attemptProfile = Path.Combine(session.profileRoot, "attempt");
				if (attemptProfileMade)
				{
					try
					{
						if (Directory.Exists(attemptProfile))
						{
							Directory.Delete(attemptProfile, true);
						}
					}
					catch (Exception error)
					{
						Debug.LogException(error);
					}
				}
			}

			session.totalSeconds += stopwatch.Elapsed.TotalSeconds;
			session.SnapshotSeconds += snapshotTime.Elapsed.TotalSeconds;
			session.TraceSeconds += traceTime.TotalSeconds;
			session.CompareSeconds += compareTime.Elapsed.TotalSeconds;
			session.results.AddRange(batchResults);
			session.SourceComparisons.AddRange(batchComparisons);
			session.LevelLoads.AddRange(batchLoads);
			File.WriteAllText(sessionPath, JsonUtility.ToJson(session, true));
#if !UNITY_EDITOR
			if (batchIndex == session.batches.Count - 1)
			{
				if (string.IsNullOrEmpty(session.SecondSource))
				{
					CompleteSession(sessionPath);
				}
				else
				{
					CompleteLevelSourceCheck(sessionPath);
				}
			}
#endif
		}

		private static LevelLoader LoadReplayLoader(string path)
		{
#if UNITY_EDITOR
			if (!UseStagedEpisodeBundles)
			{
				return AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<LevelLoader>();
			}
#endif
			string resource = Path.ChangeExtension(path, null).Substring("Assets/Resources/".Length);
			var prefab = Resources.Load<GameObject>(resource);
			Require(prefab, $"Missing replay loader resource: {resource}.");
			return prefab.GetComponent<LevelLoader>();
		}

		// Instantiates the level's loader, which loads the level as it wakes,
		// and returns where the level came from. With a source, a copy of the
		// loader is switched to it first; without one, the loader's own setting
		// applies. Either way the level must have loaded from that source: a
		// baked level that fails its checks falls back to its binary data,
		// which would be measured, or compared with itself, in its place, and
		// one that fails later loads nothing.
		private static LevelLoader.DataSource InstantiateLoader(LevelLoader loader, LevelLoader.DataSource? source, string level)
		{
			LevelLoader instance = source.HasValue ? InstantiateWithDataSource(loader, source.Value) : Object.Instantiate(loader);
			LevelLoader.DataSource expected = source ?? instance.ActiveDataSource;
			Require(instance.LoadedDataSource == expected,
				$"{level} loaded from {instance.LoadedDataSource?.ToString() ?? "nothing"}, not {expected}.");
			return expected;
		}

		// Loads the level through the copy's own serialized m_dataSource, as a
		// player would, not LevelLoader.EditorDataSourceOverride: the copy is
		// made under an inactive parent, switched, and woken at the scene root.
		private static LevelLoader InstantiateWithDataSource(LevelLoader loader, LevelLoader.DataSource source)
		{
			var holder = new GameObject("PhysicsReplayInactiveLoaderHolder");
			holder.SetActive(false);
			LevelLoader copy = Object.Instantiate(loader, holder.transform);
			copy.SetDataSource(source);
			copy.transform.SetParent(null, false);
			Object.DestroyImmediate(holder);
			return copy;
		}

		private static void FlushPendingLightUpdates(LightManager lightManager)
		{
			// Real presenting players resume LightManager.WaitAndUpdate during WaitForEndOfFrame
			// at the end of the Running transition frame, before step 1 FixedUpdate. Batch mode and
			// -nographics never resume WaitForEndOfFrame, so cancel only pending WaitAndUpdate
			// coroutines and run UpdateLights(false) synchronously.
			lightManager.FlushPendingLightUpdates();
		}

		internal static void RestorePlayerLoop(PlayerLoopSystem priorLoop)
		{
			PlayerLoop.SetPlayerLoop(priorLoop);
			AnimationPlayback.RefreshPlayerLoopInstallation();
		}

		private static int ReadPositiveInt(string name, int defaultValue)
		{
			string value = Environment.GetEnvironmentVariable(name);
			if (value == null)
			{
				return defaultValue;
			}
			Require(int.TryParse(value, out int number) && number > 0, $"{name} must be a positive integer.");
			return number;
		}

		private static IEnumerator AdvanceClock(long targetTicks, RationalTime interval)
		{
			long elapsed = targetTicks - Time.timeAsRational.Count;
			Require(elapsed >= 0, "The native clock passed this replay's start time. Run it in a fresh play session.");
			if (elapsed == 0)
			{
				yield break;
			}

			var delta = new RationalTime(elapsed, interval.Ticks);
			Time.timeScale = 1;
			Time.maximumDeltaTime = (float)delta.ToDouble() + 1f;
			Time.captureDeltaTimeRational = delta;
			yield return null;
			Time.captureDeltaTimeRational = interval;
			Time.maximumDeltaTime = Time.fixedDeltaTime;
			Time.timeScale = 0;
		}

		private static bool InsertPhysicsStep(ref PlayerLoopSystem loop)
		{
			var systems = loop.subSystemList;
			if (systems == null)
			{
				return false;
			}
			int physics = Array.FindIndex(systems, system => system.type == typeof(FixedUpdate.PhysicsFixedUpdate));
			if (physics >= 0)
			{
				var updated = systems.ToList();
				updated.Insert(physics, new PlayerLoopSystem { type = typeof(PhysicsReplay), updateDelegate = Step });
				loop.subSystemList = updated.ToArray();
				return true;
			}
			for (int i = 0; i < systems.Length; i++)
			{
				if (InsertPhysicsStep(ref systems[i]))
				{
					return true;
				}
			}
			return false;
		}

		private static void Step()
		{
			if (attempt != null && Physics.simulationMode == SimulationMode.Script)
			{
				try
				{
					attempt.Step();
				}
				catch (Exception e)
				{
					stepFailure = e;
				}
			}
		}

		private static void RepairMissingExpressionAudio(Pig pig)
		{
			// One extracted fear sound points to a missing prefab. Preserve the
			// selection size and the expression update on this replay instance.
			foreach (var expression in pig.ExpressionEntries)
			{
				var sounds = expression.Sound;
				if (sounds == null || sounds.All(sound => sound))
				{
					continue;
				}
				var replacement = sounds.FirstOrDefault(sound => sound);
				expression.Sound = replacement ? sounds.Select(sound => sound ? sound : replacement).ToArray() : Array.Empty<AudioSource>();
			}
		}

		// tools/physics-replay/match_baseline.py applies the strict rules here to
		// Linux reports from a CPU without its own baseline; keep the two in step.
		private static void Compare(Report report, Report baseline, bool statistical, Regex filter)
		{
			var actual = report.results.ToDictionary(row => row.key, StringComparer.Ordinal);
			var expected = baseline.results.Where(row => filter.IsMatch(LoaderPath(row.key)))
				.ToDictionary(row => row.key, StringComparer.Ordinal);
			var errors = new List<string>();
			foreach (string key in actual.Keys.Union(expected.Keys))
			{
				if (!actual.TryGetValue(key, out var current) || !expected.TryGetValue(key, out var prior) ||
					current.missing != prior.missing)
				{
					errors.Add($"{key}: blueprint inventory changed");
				}
				else if (!current.missing && statistical && prior.staleClock)
				{
					errors.Add($"{key}: baseline entry uses stale pre-batch clock; re-record under the batched clock before comparing");
				}
				else if (!current.missing && statistical)
				{
					double a = (double)prior.passes / prior.runs;
					double b = (double)current.passes / current.runs;
					double pooled = ((double)prior.passes + current.passes) / (prior.runs + current.runs);
					double tolerance = 0.05 + 1.96 * Math.Sqrt(pooled * (1 - pooled) * (1d / prior.runs + 1d / current.runs));
					if (Math.Abs(a - b) > tolerance)
					{
						errors.Add($"{key}: {prior.passes}/{prior.runs} → {current.passes}/{current.runs} (tolerance {tolerance:P1})");
					}
				}
				else if (!current.missing && (current.hash != prior.hash || current.passes != prior.passes ||
					current.simulatedSteps != prior.simulatedSteps))
				{
					errors.Add($"{key}: {prior.hash}/{prior.simulatedSteps}/{prior.passes} → " +
						$"{current.hash}/{current.simulatedSteps}/{current.passes} (hash/steps/pass)");
				}
			}
			Require(errors.Count == 0, string.Join("\n", errors));
		}

		// "Intel(R) Xeon(R) 6975P-C" → "intel-xeon-6975p-c".
		private static string CpuSlug(string processor)
		{
			string name = Regex.Replace((processor ?? string.Empty).ToLowerInvariant(), @"\((r|tm)\)", string.Empty);
			string slug = Regex.Replace(name, "[^a-z0-9]+", "-").Trim('-');
			return slug.Length != 0 ? slug : "unknown";
		}

		private static string LoaderPath(string key) => key.Substring(0, key.LastIndexOf('/')) + LoaderSuffix;

		// "Assets/Resources/levels/episode_1/level_05_loader.prefab" → "episode_1/level_05".
		private static string LevelName(string loaderPath) =>
			loaderPath.Substring(LevelDirectory.Length, loaderPath.Length - LevelDirectory.Length - LoaderSuffix.Length);

		private const string DarkSandboxLevel = "episode_6_sandbox/episode_6_dark sandbox";

		// Save-format frozen ContraptionDataset.ContraptionDatasetUnit.partType
		// integers passed to ContraptionDataset.AddPart (expected/part-types.txt).
		// TODO(I2-3): switch AddRetailSandboxParts, BuildRetailSandboxDataset and
		// FormatLight below to PartIds / LegacyPartIds once #331 lands.
		private const int WoodenFramePart = 5;
		private const int PigPart = 10;
		private const int RocketPart = 17;
		private const int TntPart = 24;
		private const int RedRocketPart = 33;
		private const int PointLightPart = 46;

		private static readonly (int PartType, int Count)[] s_retailSandboxParts =
		{
			(WoodenFramePart, 4),
			(TntPart, 3),
			(RocketPart, 3),
			(RedRocketPart, 3),
			(PointLightPart, 2),
		};

		// The probe's mixed contraption in docs/research/retail-light-order.md
		// (tools/retail-light/RetailLightProbe.cs), so Running and retry check
		// LightManager's Rocket and TNT batches in the dark sandbox too.
		private static readonly (int X, int Y, int PartType)[] s_retailSandboxContraption =
		{
			(0, 0, WoodenFramePart),
			(0, 0, PigPart),
			(1, 0, RedRocketPart),
			(2, 0, TntPart),
			(3, 0, WoodenFramePart),
			(3, 0, PointLightPart),
			(4, 0, RocketPart),
			(-1, 0, TntPart),
			(0, 1, WoodenFramePart),
			(1, 1, TntPart),
			(-1, 1, RedRocketPart),
		};

		// The light pools the original game built once these dark levels had
		// loaded, newest light first (docs/research/retail-light-order.md): rN
		// is the light of loader record N, Start is LightManager's
		// StartPointLight.
		private static readonly Dictionary<string, string> s_retailLoadLightPools = new()
		{
			["episode_6/episode_6_level_30"] = "r96 > r93 > Start > r3",
			["episode_6/episode_6_level_8"] = "r150 > r143 > r142 > r141 > r140 > r139 > r138 > r137 > r136 > r135 > Start > r3",
			["episode_6/episode_6_level_32"] = "r30 > Start > r3",
			["episode_6/episode_6_level_ii"] = "r176 > r165 > r126 > r118 > r40 > Start > r3",
			["episode_6/episode_6_level_17"] = "r30 > r26 > Start > r3",
			[DarkSandboxLevel] = "r82 > r81 > r80 > r79 > r78 > r77 > r76 > r75 > r74 > Start",
		};

		// The light pools the original game built on first Running for the
		// sampled campaign blueprints (docs/research/retail-light-order.md).
		private static readonly Dictionary<string, string> s_retailRunningLightPools = new()
		{
			["episode_6/episode_6_level_30/three-star"] = "RedRocket(0,1) > RedRocket(1,0) > RedRocket(3,0) > Pig > PointLight(2,0) > r96 > r93 > Start > r3",
			["episode_6/episode_6_level_8/one-star"] = "TNT(0,0) > Pig > PointLight(0,2) > r150 > r143 > r142 > r141 > r140 > r139 > r138 > r137 > r136 > r135 > Start > r3",
			["episode_6/episode_6_level_32/one-star"] = "box r4 > box r5 > box r6 > box r7 > TNT(1,0) > Pig > r30 > Start > r3",
			["episode_6/episode_6_level_ii/three-star"] = "Pig > PointLight(1,1) > PointLight(0,0) > r176 > r165 > r126 > r118 > r40 > Start > r3",
			["episode_6/episode_6_level_17/one-star"] = "Pig > SpotLight(0,1) > r30 > r26 > Start > r3",
		};

		private static readonly Dictionary<string, (string Running, string Retry, string SecondRunning)> s_retailBatchSequences = new()
		{
			["episode_6/episode_6_level_30"] = (
				"RedRocket(0,1) > RedRocket(1,0) > RedRocket(3,0) > Pig > PointLight(2,0) > r96 > r93 > Start > r3",
				"PointLight(2,0) > r96 > r93 > Start > r3",
				"RedRocket(0,1) > RedRocket(1,0) > RedRocket(3,0) > Pig > PointLight(2,0) > r96 > r93 > Start > r3"),
			["episode_6/episode_6_level_32"] = (
				"box r4 > box r5 > box r6 > box r7 > TNT(1,0) > Pig > r30 > Start > r3",
				"box r4 > box r5 > box r6 > box r7 > r30 > Start > r3",
				"box r4 > box r5 > box r6 > box r7 > TNT(1,0) > Pig > box r4 > box r5 > box r6 > box r7 > r30 > Start > r3"),
			[DarkSandboxLevel] = (
				"RedRocket(1,0) > Rocket(4,0) > RedRocket(-1,1) > TNT(2,0) > TNT(-1,0) > TNT(1,1) > Pig > PointLight(3,0) > r82 > r81 > r80 > r79 > r78 > r77 > r76 > r75 > r74 > Start",
				"PointLight(3,0) > r82 > r81 > r80 > r79 > r78 > r77 > r76 > r75 > r74 > Start",
				"RedRocket(1,0) > Rocket(4,0) > RedRocket(-1,1) > TNT(2,0) > TNT(-1,0) > TNT(1,1) > Pig > PointLight(3,0) > r82 > r81 > r80 > r79 > r78 > r77 > r76 > r75 > r74 > Start"),
		};

		private static void AddRetailSandboxParts()
		{
			var partsByType = new Dictionary<int, BasePart>();
			foreach (GameObject prefab in WPFMonoBehaviour.gameData.m_parts)
			{
				if (prefab != null && prefab.TryGetComponent(out BasePart part))
				{
					partsByType.TryAdd((int)part.m_partType, part);
				}
			}
			foreach (var (partType, count) in s_retailSandboxParts)
			{
				Require(partsByType.TryGetValue(partType, out BasePart part),
					$"Missing retail sandbox partType {partType.ToString(CultureInfo.InvariantCulture)} in GameData.");
				GameProgress.AddSandboxParts(part.m_partType, count, false);
			}
		}

		private static ContraptionDataset BuildRetailSandboxDataset()
		{
			var dataset = new ContraptionDataset();
			foreach (var (x, y, partType) in s_retailSandboxContraption)
			{
				dataset.AddPart(x, y, partType, 0, BasePart.GridRotation.Deg_0, false);
			}
			return dataset;
		}

		private static IEnumerator RunRetailLightPoolSequence(string level, LevelManager manager, Scene scene)
		{
			Require(s_retailBatchSequences.TryGetValue(level, out var expected),
				$"No retail Running/retry sequence configured for {level}.");
			ContraptionDataset dataset;
			if (level == DarkSandboxLevel)
			{
				dataset = BuildRetailSandboxDataset();
			}
			else
			{
				TextAsset blueprint = level == "episode_6/episode_6_level_30"
					? manager.ThreeStarContraptions[0]
					: manager.OneStarContraption;
				Require(blueprint != null, $"Missing retail blueprint for {level}.");
				dataset = WPFPrefs.LoadContraptionDataset(blueprint);
			}
			manager.InGameGUI.LevelCompleteMenu.enabled = false;
			manager.SetGameState(LevelManager.GameState.Building);
			manager.ConstructionUI.ClearContraption();
			manager.CurrentGameMode.BuildContraption(dataset);
			Require(manager.ContraptionProto.FindPig(), $"The retail contraption for {level} did not build a pig.");
			foreach (var pig in manager.ContraptionProto.GetComponentsInChildren<Pig>())
			{
				RepairMissingExpressionAudio(pig);
			}
			yield return null;

			EnterRunningWithSeed(manager);
			Require(manager.ContraptionRunning, $"Game did not start {level} (Running).");
			FlushPendingLightUpdates(manager.LightManager);
			RequireLightPool(level + " Running", scene, expected.Running);

			manager.SetGameState(LevelManager.GameState.Building);
			// Destroy(ContraptionRunning.gameObject) finishes at the end of the frame.
			yield return null;
			FlushPendingLightUpdates(manager.LightManager);
			RequireLightPool(level + " retry", scene, expected.Retry);

			EnterRunningWithSeed(manager);
			Require(manager.ContraptionRunning, $"Game did not start {level} (second Running).");
			FlushPendingLightUpdates(manager.LightManager);
			RequireLightPool(level + " second Running", scene, expected.SecondRunning);
		}

		private static IEnumerator RunRetailReloadRetrySequence(string level, LevelManager manager, Scene scene)
		{
			Require(s_retailBatchSequences.TryGetValue(level, out var expected),
				$"No retail Running/retry sequence configured for {level}.");
			Require(manager.ContraptionProto && manager.ContraptionProto.FindPig(),
				$"Reloaded {level} did not restore its saved contraption.");
			foreach (var pig in manager.ContraptionProto.GetComponentsInChildren<Pig>())
			{
				RepairMissingExpressionAudio(pig);
			}
			manager.InGameGUI.LevelCompleteMenu.enabled = false;
			manager.SetGameState(LevelManager.GameState.Building);
			yield return null;

			EnterRunningWithSeed(manager);
			Require(manager.ContraptionRunning, $"Game did not start {level} (reload, Running).");
			FlushPendingLightUpdates(manager.LightManager);
			RequireLightPool(level + " reload, Running", scene, expected.Running);

			manager.SetGameState(LevelManager.GameState.Building);
			yield return null;
			FlushPendingLightUpdates(manager.LightManager);
			RequireLightPool(level + " reload, retry", scene, expected.Retry);
		}

		private static void EnterRunningWithSeed(LevelManager manager)
		{
			SetAttemptSeed(StrictSeed, "the light pool check's Running");
			try
			{
				manager.SetGameState(LevelManager.GameState.Running);
			}
			finally
			{
				ReplayFixture.AttemptSeed = null;
			}
		}

		// Contraption takes ReplayFixture.AttemptSeed. The replay used to keep a
		// seed of its own, and a fixture seed silently won over it. Its only
		// other writers, SimAttempt (the SimHost) and the sample tests' support
		// (Contraption, BalloonSandbag, BuildUi), run in Play sessions of their
		// own and clear it when they leave, so a seed here means one of them
		// leaked into the batch: fail on it rather than pick either seed.
		private static void SetAttemptSeed(int seed, string site)
		{
			Require(ReplayFixture.AttemptSeed == null,
				$"PhysicsReplay ({site}) would replace ReplayFixture.AttemptSeed {ReplayFixture.AttemptSeed} with {seed}: " +
				"SimAttempt or a sample test's support set it and did not clear it before the replay batch.");
			ReplayFixture.AttemptSeed = seed;
		}

		private static IEnumerator UnloadRetailLightPoolScene(Scene replayScene, Scene stagingScene)
		{
			ReplayFixture.Scene = null;
			SceneManager.SetActiveScene(stagingScene);
			Time.timeScale = 0;
			if (Singleton<AudioManager>.Instance)
			{
				Singleton<AudioManager>.Instance.ResetForReplay();
			}
			yield return SceneManager.UnloadSceneAsync(replayScene);
		}

		// A dark level's light pool once it has loaded is newest light first
		// (PointLightContainer.SortInCreationOrder) and, where the original
		// game was sampled, the pool it built.
		private static void RequireLoadLightPool(string level, Scene scene)
		{
			s_retailLoadLightPools.TryGetValue(level, out string retail);
			RequireLightPool(level + " once loaded", scene, retail);
		}

		private static void RequireRunningLightPool(string key, Scene scene)
		{
			if (string.IsNullOrEmpty(key))
			{
				return;
			}
			string canonical = key.StartsWith(BakedKeyPrefix, StringComparison.Ordinal)
				? key.Substring(BakedKeyPrefix.Length)
				: key;
			if (s_retailRunningLightPools.TryGetValue(canonical, out string retail))
			{
				RequireLightPool(key + " Running", scene, retail);
			}
		}

		private static void RequireLightPool(string stage, Scene scene, string expectedRetail)
		{
			PointLightContainer container = Object.FindObjectsByType<PointLightContainer>()
				.FirstOrDefault(candidate => candidate.gameObject.scene == scene);
			Require(container && container.LightSources != null, $"Dark level {stage} has no light pool.");
			RequireCreationOrder(stage, container.LightSources);
			if (expectedRetail != null)
			{
				string pool = string.Join(" > ", container.LightSources.Select(FormatLight));
				Require(pool == expectedRetail, $"The light pool of {stage} is {pool}; the original game's was {expectedRetail}.");
			}
		}

		private static string FormatLight(PointLightSource light)
		{
			if (light.name == "StartPointLight")
			{
				return "Start";
			}
			if (light.CreationRecord != CreationKey.CreatedAfterLoad)
			{
				return "r" + light.CreationRecord.ToString(CultureInfo.InvariantCulture);
			}
			TNTBox box = light.GetComponentInParent<TNTBox>(true);
			if (box != null)
			{
				return "box r" + ((ICreationOrdered)box).CreationKey.Record.ToString(CultureInfo.InvariantCulture);
			}
			DynamicTNTBox dynamicBox = light.GetComponentInParent<DynamicTNTBox>(true);
			if (dynamicBox != null)
			{
				int record = ((ICreationOrdered)dynamicBox).CreationKey.Record;
				return record != CreationKey.CreatedAfterLoad
					? "dynamic box r" + record.ToString(CultureInfo.InvariantCulture)
					: "dynamic box";
			}
			BasePart part = light.GetComponentInParent<BasePart>(true);
			if (part != null)
			{
				// TODO(I2-3): format part labels with LegacyPartIds.SaveName once #331 lands.
				return part is Pig
					? "Pig"
					: $"{part.m_partType}({part.m_coordX.ToString(CultureInfo.InvariantCulture)},{part.m_coordY.ToString(CultureInfo.InvariantCulture)})";
			}
			return light.name;
		}

		private static void RequireCreationOrder(string level, IReadOnlyList<PointLightSource> pool)
		{
			for (int i = 1; i < pool.Count; i++)
			{
				Require(PointLightContainer.CompareCreationOrder(pool[i - 1], pool[i]) < 0,
					$"The light pool of {level} is not newest light first at {i.ToString(CultureInfo.InvariantCulture)}.");
			}
		}

		private static void Require(bool condition, string message)
		{
			if (!condition)
			{
				throw new InvalidOperationException(message);
			}
		}

		private sealed class Attempt
		{
			private const ulong OffsetBasis = 14695981039346656037UL;
			private readonly Scene scene;
			private readonly bool statistical;
			private readonly float timestep;
			private readonly List<GameObject> roots = new();
			private readonly List<Rigidbody> bodies = new();
			private readonly List<ulong> bodyDigests = new();
			private readonly Collider[] outsideColliders = new Collider[1];

			public int Steps { get; private set; }
			public ulong Hash { get; private set; } = OffsetBasis;
			public string Key { get; set; }

			// PHYSICS_REPLAY_STEP_HASHES: Hash after every step, or null.
			public List<ulong> StepHashes { get; set; }

			// PHYSICS_REPLAY_TRACE: where this attempt writes its physics state
			// before the first step and its bodies after each step, or null.
			public string TracePath { get; set; }

			// The time spent writing the trace (the level source check's timing).
			public TimeSpan TraceTime => m_traceTime.Elapsed;

			// Open from the first step until Close, not reopened for each step.
			private StreamWriter m_traceWriter;
			private readonly Stopwatch m_traceTime = new();

			private void Trace(Action<TextWriter> write)
			{
				if (TracePath == null)
				{
					return;
				}
				m_traceTime.Start();
				m_traceWriter ??= new StreamWriter(TracePath, false);
				write(m_traceWriter);
				m_traceTime.Stop();
			}

			// Writes out the rest of the trace; call it before the file is read.
			public void Close()
			{
				m_traceWriter?.Dispose();
				m_traceWriter = null;
			}

			public Attempt(Scene scene, bool statistical, float timestep)
			{
				this.scene = scene;
				this.statistical = statistical;
				this.timestep = timestep;
			}

			public void Step()
			{
				RequireNoOutsideActors();
				if (Steps == 0)
				{
					RequireDarkLevelLightCollidersInitialized();
					Trace(writer => PhysicsTrace.WriteSnapshot(scene, writer));
				}
				scene.GetPhysicsScene().Simulate(timestep);
				Steps++;
				Trace(writer => PhysicsTrace.WriteBodies(scene, Steps, writer));
				if (statistical)
				{
					return;
				}
				bodyDigests.Clear();
				scene.GetRootGameObjects(roots);
				foreach (var root in roots)
				{
					if (!root.activeInHierarchy)
					{
						continue;
					}
					root.GetComponentsInChildren(false, bodies);
					foreach (var body in bodies)
					{
						// The camera's kinematic listener only detects audio zones.
						if (body.isKinematic && body.TryGetComponent<ListenerPosition>(out _))
						{
							continue;
						}
						ulong digest = OffsetBasis;
						foreach (char character in body.name)
						{
							Add(ref digest, character);
						}
						Add(ref digest, -1);
						Add(ref digest, body.position);
						var rotation = body.rotation;
						Add(ref digest, rotation.x);
						Add(ref digest, rotation.y);
						Add(ref digest, rotation.z);
						Add(ref digest, rotation.w);
						Add(ref digest, body.linearVelocity);
						Add(ref digest, body.angularVelocity);
						bodyDigests.Add(digest);
					}
				}

				// Unity can return scene roots in different orders across fresh reloads.
				bodyDigests.Sort();
				ulong trajectory = Hash;
				Add(ref trajectory, Steps);
				Add(ref trajectory, bodyDigests.Count);
				foreach (ulong digest in bodyDigests)
				{
					Add(ref trajectory, unchecked((int)digest));
					Add(ref trajectory, unchecked((int)(digest >> 32)));
				}
				Hash = trajectory;
				StepHashes?.Add(trajectory);
			}

			// Anything with physics outside the attempt's scene would be in another
			// PhysX scene and would no longer touch the level, unlike in the game.
			// Everything outside it is in the default scene, which must stay empty.
			private void RequireNoOutsideActors()
			{
				Component outside = null;
				foreach (var body in Object.FindObjectsByType<Rigidbody>())
				{
					if (body.gameObject.scene != scene)
					{
						outside = body;
					}
				}
				if (Physics.defaultPhysicsScene.OverlapBox(Vector3.zero, Vector3.one * 1e6f, outsideColliders,
					Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Collide) != 0)
				{
					outside = outsideColliders[0];
				}
				if (outside)
				{
					throw new InvalidOperationException($"{outside.GetType().Name} {outside.name} is outside the replay scene, in {outside.gameObject.scene.name}.");
				}
			}

			// LightManager creates PointLightSource components (StartPointLight, Pig, GoldenPig, TNT,
			// TNTBox, DynamicTNTBox, Rocket) and rebuilds scene/part lights via WaitForEndOfFrame.
			private void RequireDarkLevelLightCollidersInitialized()
			{
				var manager = Object.FindObjectsByType<LevelManager>().FirstOrDefault(candidate => candidate.gameObject.scene == scene);
				Require(manager, $"Replay scene {scene.name} has no LevelManager before physics step 1.");
				if (!manager.IsDarkLevel)
				{
					return;
				}
				Require(manager.LightManager && manager.LightManager.gameObject.scene == scene,
					$"Dark level {scene.name} has no LightManager in the replay scene before physics step 1.");
				int lightLayer = LayerMask.NameToLayer("Light");
				foreach (var source in Object.FindObjectsByType<PointLightSource>())
				{
					if (source.gameObject.scene != scene || !source.canCollide)
					{
						continue;
					}
					Require(HasInitializedLightCollider(source, lightLayer),
						$"Dark level {scene.name} reached physics step 1 without initialized light colliders on {source.name}.");
				}
				var pig = manager.ContraptionRunning ? manager.ContraptionRunning.FindPig() : null;
				if (pig)
				{
					var pigLight = pig.GetComponentInChildren<PointLightSource>(true);
					Require(pigLight && pigLight.canCollide && HasInitializedLightCollider(pigLight, lightLayer),
						$"Dark level {scene.name} reached physics step 1 without an initialized light collider on {pig.name}.");
				}
				PointLightContainer container = Object.FindObjectsByType<PointLightContainer>()
					.FirstOrDefault(candidate => candidate.gameObject.scene == scene);
				if (container && container.LightSources != null)
				{
					RequireCreationOrder(scene.name, container.LightSources);
				}
				RequireRunningLightPool(Key, scene);
			}

			private static bool HasInitializedLightCollider(PointLightSource source, int lightLayer)
			{
				var trigger = source.GetComponentInChildren<LightTrigger>(true);
				if (!trigger || !trigger.gameObject.activeInHierarchy || !trigger.enabled || trigger.gameObject.layer != lightLayer)
				{
					return false;
				}
				bool expectsEnabledCollider = source.lightType == PointLightMask.LightType.PointLight || source.canBeLit || source.isEnabled;
				return trigger.GetComponents<SphereCollider>()
					.Any(collider => collider && collider.isTrigger && (!expectsEnabledCollider || collider.enabled));
			}

			private static void Add(ref ulong hash, Vector3 vector)
			{
				Add(ref hash, vector.x);
				Add(ref hash, vector.y);
				Add(ref hash, vector.z);
			}

			private static void Add(ref ulong hash, float value) => Add(ref hash, BitConverter.SingleToInt32Bits(value));

			private static void Add(ref ulong hash, int value)
			{
				unchecked
				{
					var word = (uint)value;
					for (int i = 0; i < sizeof(int); i++)
					{
						hash = (hash ^ (byte)word) * 1099511628211UL;
						word >>= 8;
					}
				}
			}
		}

		[Serializable]
		private sealed class BatchPlan
		{
			public int startLevelIndex;
			public List<int> levelIndices = new();
			public List<string> loaderPaths = new();
			// A LevelLoader.DataSource name for every level of the batch, or empty
			// for each loader's own setting.
			public string levelSource = string.Empty;
			// The blueprint a level without one of its own replays as
			// "<level>/borrowed" (PrepareLevelSourceCheck), or empty: its
			// path, and its bytes in Base64, which a player can read.
			public string borrowedBlueprint = string.Empty;
			public string BorrowedBlueprintData = string.Empty;
			// The second run of a level source check: its results carry the
			// baked prefix, and it compares its files with the first run's.
			public bool ComparesWithFirst;
		}

		[Serializable]
		private sealed class SessionStateData
		{
			public bool statistical;
			public bool record;
			public bool writeReport;
			public bool flushDeferredLightInit = true;
			// New DTO fields use PascalCase per H3 style checks (like SourceComparisons
			// and SecondSource below); camelCase triggers field-name debt.
			public bool RetailLightPoolCheck;
			public int steps;
			public int samples;
			// The seed count the start clocks are spaced for (at least samples).
			public int SampleSlots;
			public int levelCount;
			public string baselinePath;
			public string outputPath;
			public string profileRoot;
			public string platform;
			public string selection;
			public float timestep;
			public double totalSeconds;
			// Of totalSeconds, the level source check's time writing the loaded
			// scenes, writing the physics traces and comparing the two runs' files.
			public double SnapshotSeconds;
			public double TraceSeconds;
			public double CompareSeconds;
			public string traceFolder = string.Empty;
			public List<BatchPlan> batches = new();
			public List<Result> results = new();
			// The level source check's comparisons of a baked run with the binary
			// run (PrepareLevelSourceCheck), and where each run loaded each level
			// from.
			public List<LevelSourceComparison> SourceComparisons = new();
			public List<LevelLoad> LevelLoads = new();
			// The level source check's second data source.
			public string SecondSource = string.Empty;
			public ModSessionReport ModSession;
		}


		// What a baked run of the level source check found when it compared one
		// of its files (a scene snapshot or a blueprint's physics trace) with the
		// binary run's.
		[Serializable]
		private sealed class LevelSourceComparison
		{
			// "<level>/scene" or a blueprint's key without the baked prefix.
			public string Key;
			// Empty when the two files were the same byte for byte, otherwise
			// where they first differ.
			public string Difference;
		}

		// A level of a level source check and the LevelLoader.DataSource it
		// loaded from; the second run's level carries the baked prefix.
		[Serializable]
		private sealed class LevelLoad
		{
			public string Level;
			public string Source;
		}

		[Serializable]
		private sealed class Report
		{
			public string unity;
			public string platform;
			public string selection;
			public int steps;
			public float timestep;
			public double seconds;
			public ModSessionReport ModSession;
			public List<Result> results = new();
		}

		[Serializable]
		private sealed class ModSessionReport
		{
			public string Kind;
			public string ProfileName;
			public string[] LoadedModIds;
		}

		private static ModSessionReport CaptureModSessionReport(ModSessionInfo session)
		{
			var loaded = new string[session.LoadedModIds.Count];
			for (int i = 0; i < loaded.Length; i++)
			{
				loaded[i] = session.LoadedModIds[i];
			}
			return new ModSessionReport
			{
				Kind = session.Kind.ToString(),
				ProfileName = session.ProfileName ?? string.Empty,
				LoadedModIds = loaded,
			};
		}

		[Serializable]
		private sealed class Result
		{
			public string key;
			public bool missing;
			public bool staleClock;
			public int runs;
			public int passes;
			public string hash;
			public int simulatedSteps;
			public long startTicks;
			// Statistical layer: the step at which each passing seed reached the goal.
			public List<int> CompletionSteps = new();
		}
	}
}
#endif
