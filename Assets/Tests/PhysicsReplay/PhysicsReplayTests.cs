using System;
using System.Collections;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using NUnit.Framework;
using RiseAndSwine.ModLoader;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>The strict and statistical physics replays.</summary>
// Edit Mode tests that enter Play mode themselves. Strict and Statistical
// replays split work into Play-session batches so each attempt starts from a
// deterministic Time.time determined by its canonical level/blueprint slot.
// See tools/physics-replay/README.md.
public sealed class PhysicsReplayTests
{
	private const string FailureKey = "RiseAndSwine.PhysicsReplay.Failure";
	private const string MuteKey = "RiseAndSwine.PhysicsReplay.WasMuted";
	private const string ControllerKey = "RiseAndSwine.PhysicsReplay.Controller";
	private const string RestartKey = "RiseAndSwine.PhysicsReplay.SimHostRestart";
	private const string EverydayProfileKey = "RiseAndSwine.PhysicsReplay.EverydayProfile";
	private const int DefaultSimPort = 47610;
	private const string SessionPathKey = "RiseAndSwine.PhysicsReplay.SessionPath";
	private const string BatchIndexKey = "RiseAndSwine.PhysicsReplay.BatchIndex";
	private const string BatchCountKey = "RiseAndSwine.PhysicsReplay.BatchCount";
	private const string PrevAutomationKey = "RiseAndSwine.PhysicsReplay.PrevAutomation";

	// The local Unity check (tools/ci/unity_test_plan.py) runs the quick Edit Mode
	// tests first and these slow Play mode replays after the Play Mode tests,
	// so a quick failure ends it early. It leaves out the ParityCovered ones
	// when the full baked level parity check (BakedLevelsMatchBytes), which
	// asserts everything they do, runs in the same check.
	private const string Replay = "PhysicsReplay";
	private const string ParityCovered = "PhysicsReplayCoveredByParity";

	[UnityTest]
	[Category(ParityCovered)]
	[Timeout(1_800_000)]
	public IEnumerator Strict() => RunReplaySession(false, null);

	[UnityTest]
	[Category(Replay)]
	[Timeout(300_000)]
	public IEnumerator FilteredStrictMatchesBaseline() =>
		// episode_1/level_14 (canonical index > 0 in batch 0), episode_4/scenario_56
		// (birds reacting to 3D collision noise), and episode_6/episode_6_level_30
		// (a later batch) test intra-batch, audio-reset, and cross-batch determinism
		// directly against the full-campaign baseline.
		RunReplaySession(false, @"^(episode_1/level_14|episode_4/scenario_56|episode_6/episode_6_level_30)_loader\.prefab$");

	// The level baker (Assets/Editor/LevelBake, docs/architecture/modding.md
	// I3): each level loaded from its baked prefab, through the loader's
	// serialized data source, gives exactly the binary loader's scene (every
	// object, component and serialized value, and the PhysX state, once
	// loaded: LevelSceneSnapshot), strict hashes, step counts, results and
	// full physics traces for every blueprint, and the binary loader still
	// matches the baseline. This runs on every Unity check for the pilot
	// levels, where the dark sandbox, which has no blueprint, replays level
	// 17's one-star blueprint: episode_6_level_iii
	// has the most terrain, episode_6_level_24 the most setup in OnDataLoaded
	// (bridges, hinge doors and their pressure button, a collectable, fans),
	// level_race_02 is a race level with TNT boxes, episode_6_level_17 a dark
	// level with a LitArea and hinge joints, episode_3 level_01 has a WindArea
	// whose children have rotations the Transform setter changes, and the dark
	// sandbox has spring joint ropes and floating star boxes.
	[UnityTest]
	[Category(ParityCovered)]
	[Timeout(900_000)]
	public IEnumerator BakedPilotLevelsMatchBytes() =>
		RunReplaySession(false,
			@"^(episode_6/episode_6_level_(iii|24|17)|episode_race/level_race_02|episode_3/level_01|episode_6_sandbox/episode_6_dark sandbox)_loader\.prefab$",
			levelSourceCheck: true, borrowedBlueprint: BorrowedBlueprint);

	// The same for all 277 levels, about 8 minutes on the maintainer's Mac
	// (12-10: 491 s, 184 s of it writing the scene snapshots):
	// tools/ci/local-unity-check.sh runs it with the full rebake, when
	// tools/ci/affected.py level-bake says a change can alter the bakes. Every
	// sandbox replays the borrowed blueprint, as the dark one does above.
	[UnityTest]
	[Explicit]
	[Timeout(7_200_000)]
	public IEnumerator BakedLevelsMatchBytes() =>
		RunReplaySession(false, null, levelSourceCheck: true, borrowedBlueprint: BorrowedBlueprint);

	// The noise floor of the check above: every level loaded from its binary
	// data in two Play sessions. A difference here is not the baked level's
	// doing.
	[UnityTest]
	[Explicit]
	[Timeout(7_200_000)]
	public IEnumerator BytesLevelsMatchBytes() =>
		RunReplaySession(false, null, levelSourceCheck: true, borrowedBlueprint: BorrowedBlueprint, secondSourceBaked: false);

	private const string BorrowedBlueprint = "Assets/TextAsset/episode_6_level_17_contraption.bytes";

	[UnityTest]
	[Category(Replay)]
	[Timeout(300_000)]
	public IEnumerator DarkLevelInitializesLightCollidersBeforeFirstStep() =>
		RunReplaySession(false, @"^episode_6/episode_6_level_32_loader\.prefab$", 1, true);

	[UnityTest]
	[Category(Replay)]
	[Timeout(300_000)]
	public IEnumerator DarkLevelFailsBeforeFirstStepWithoutLightColliders() =>
		RunReplaySession(false, @"^episode_6/episode_6_level_32_loader\.prefab$", 1, false,
			@"reached physics step 1 without (?:an )?initialized light colliders? on ");

	[UnityTest]
	[Timeout(300_000)]
	public IEnumerator DarkLevelBatchLightPoolsMatchRetail() =>
		RunReplaySession(false, null, retailLightPoolCheck: true);

	[Test]
	public void CanonicalBatchSlotsMatchFullCampaign()
	{
		const string Filter = @"^episode_6/episode_6_level_30_loader\.prefab$";
		var replayType = Type.GetType("RiseAndSwine.Core.PhysicsReplay, Assembly-CSharp", throwOnError: true);
		var cleanupMethod = replayType.GetMethod("CleanupSession");
		var prepareMethod = replayType.GetMethod("PrepareSession", BindingFlags.Static | BindingFlags.NonPublic);

		string fullSessionPath = null;
		string filteredSessionPath = null;
		string previousRecord = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_RECORD");
		string previousFilter = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_FILTER");
		string previousBaseline = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_BASELINE");
		Environment.SetEnvironmentVariable("PHYSICS_REPLAY_RECORD", "1");
		Environment.SetEnvironmentVariable("PHYSICS_REPLAY_FILTER", null);
		Environment.SetEnvironmentVariable("PHYSICS_REPLAY_BASELINE", null);
		try
		{
			object[] fullArgs = { false, ".*", false, 0 };
			fullSessionPath = (string)InvokeReplay(prepareMethod, fullArgs);
			object[] filteredArgs = { false, Filter, false, 0 };
			filteredSessionPath = (string)InvokeReplay(prepareMethod, filteredArgs);

			var fullJson = UnityEngine.JsonUtility.FromJson<SessionPlanSnapshot>(File.ReadAllText(fullSessionPath));
			var filteredJson = UnityEngine.JsonUtility.FromJson<SessionPlanSnapshot>(File.ReadAllText(filteredSessionPath));

			Assert.That(filteredJson.batches.Count, Is.EqualTo(1));
			var filteredBatch = filteredJson.batches[0];
			int targetCanonicalIndex = filteredBatch.levelIndices[0];
			var matchingFullBatch = fullJson.batches.Find(batch => batch.levelIndices.Contains(targetCanonicalIndex));
			Assert.That(matchingFullBatch, Is.Not.Null);
			Assert.That(filteredBatch.startLevelIndex, Is.EqualTo(matchingFullBatch.startLevelIndex),
				"Filtered level must keep its canonical batch startLevelIndex so Time.time matches full-campaign runs.");

			// Guard single-precision float32 Time.time resolution and BasePart's 0.25s collision cooldown.
			float dt = UnityEngine.Time.fixedDeltaTime;
			const BindingFlags PrivateConst = BindingFlags.Static | BindingFlags.NonPublic;
			int startOffset = (int)replayType.GetField("StartOffsetSteps", PrivateConst).GetRawConstantValue();
			int headroom = (int)replayType.GetField("SlotHeadroomSteps", PrivateConst).GetRawConstantValue();
			int maxSolutions = (int)replayType.GetField("MaxSolutionsPerLevel", PrivateConst).GetRawConstantValue();
			int strictBatchSize = (int)replayType.GetField("StrictBatchSize", PrivateConst).GetRawConstantValue();
			int statBatchSize = (int)replayType.GetField("StatisticalBatchSize", PrivateConst).GetRawConstantValue();
			Assert.That(startOffset * dt, Is.GreaterThan(0.5f));
			Assert.That(headroom * dt, Is.GreaterThan(0.5f));
			Assert.That((startOffset + strictBatchSize * maxSolutions * (120 + headroom)) * dt, Is.LessThan(16_384f));
			Assert.That((startOffset + statBatchSize * maxSolutions * 50 * (1000 + headroom)) * dt, Is.LessThan(16_384f));
		}
		finally
		{
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_RECORD", previousRecord);
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_FILTER", previousFilter);
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_BASELINE", previousBaseline);
			cleanupMethod.Invoke(null, new object[] { fullSessionPath });
			cleanupMethod.Invoke(null, new object[] { filteredSessionPath });
		}
	}

	[Test]
	public void PrepareSessionRejectsCoarseFloat32ClockPrecision()
	{
		var replayType = Type.GetType("RiseAndSwine.Core.PhysicsReplay, Assembly-CSharp", throwOnError: true);
		var prepareMethod = replayType.GetMethod("PrepareSession", new[] { typeof(bool), typeof(int).MakeByRefType() });

		string previousRecord = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_RECORD");
		string previousFilter = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_FILTER");
		string previousBaseline = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_BASELINE");
		string previousSteps = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_STEPS");
		string previousSeeds = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_SEEDS");
		Environment.SetEnvironmentVariable("PHYSICS_REPLAY_RECORD", "1");
		Environment.SetEnvironmentVariable("PHYSICS_REPLAY_FILTER", @"^episode_1/level_05_loader\.prefab$");
		Environment.SetEnvironmentVariable("PHYSICS_REPLAY_BASELINE", null);
		try
		{
			// 3,000 seeds in a 6-solution slot pushes lastStartTime > 360,000 s where
			// float32 spacing (0.03125 s) >= Time.fixedDeltaTime (~0.02 s).
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_STEPS", "1000");
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_SEEDS", "3000");
			var statError = Assert.Throws<InvalidOperationException>(() => InvokeReplay(prepareMethod, new object[] { true, 0 }));
			StringAssert.Contains("float32 Time.time resolution", statError.Message);

			// Huge step count in a multi-level strict batch also exceeds float32 resolution.
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_FILTER", null);
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_STEPS", "200000");
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_SEEDS", null);
			var strictError = Assert.Throws<InvalidOperationException>(() => InvokeReplay(prepareMethod, new object[] { false, 0 }));
			StringAssert.Contains("float32 Time.time resolution", strictError.Message);
		}
		finally
		{
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_RECORD", previousRecord);
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_FILTER", previousFilter);
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_BASELINE", previousBaseline);
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_STEPS", previousSteps);
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_SEEDS", previousSeeds);
		}
	}

	[Test]
	public void PrepareSessionRejectsStaleStatisticalClockEntries()
	{
		var replayType = Type.GetType("RiseAndSwine.Core.PhysicsReplay, Assembly-CSharp", throwOnError: true);
		var prepareMethod = replayType.GetMethod("PrepareSession", new[] { typeof(bool), typeof(int).MakeByRefType() });

		string tempBaseline = Path.Combine(Path.GetTempPath(), $"stale-stat-{Guid.NewGuid():N}.json");
		string platform = $"{UnityEngine.Application.platform}-{System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}".ToLowerInvariant();
		File.WriteAllText(tempBaseline,
			$"{{\"unity\":\"{UnityEngine.Application.unityVersion}\",\"platform\":\"{platform}\"," +
			$"\"selection\":\".*\",\"steps\":1000,\"timestep\":{UnityEngine.Time.fixedDeltaTime.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}," +
			"\"seconds\":0,\"results\":[{\"key\":\"episode_1/level_05/one-star\",\"missing\":false,\"staleClock\":true,\"runs\":50,\"passes\":0,\"hash\":\"\",\"simulatedSteps\":0,\"startTicks\":0}]}\n");

		string previousRecord = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_RECORD");
		string previousFilter = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_FILTER");
		string previousBaseline = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_BASELINE");
		string previousSteps = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_STEPS");
		string previousSeeds = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_SEEDS");
		Environment.SetEnvironmentVariable("PHYSICS_REPLAY_RECORD", null);
		Environment.SetEnvironmentVariable("PHYSICS_REPLAY_FILTER", @"^episode_1/level_05_loader\.prefab$");
		Environment.SetEnvironmentVariable("PHYSICS_REPLAY_BASELINE", tempBaseline);
		Environment.SetEnvironmentVariable("PHYSICS_REPLAY_STEPS", null);
		Environment.SetEnvironmentVariable("PHYSICS_REPLAY_SEEDS", null);
		try
		{
			var err = Assert.Throws<InvalidOperationException>(() => InvokeReplay(prepareMethod, new object[] { true, 0 }));
			StringAssert.Contains("staleClock", err.Message);
		}
		finally
		{
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_RECORD", previousRecord);
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_FILTER", previousFilter);
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_BASELINE", previousBaseline);
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_STEPS", previousSteps);
			Environment.SetEnvironmentVariable("PHYSICS_REPLAY_SEEDS", previousSeeds);
			if (File.Exists(tempBaseline))
			{
				File.Delete(tempBaseline);
			}
		}
	}

	// Hours for all levels; run it on purpose (see tools/physics-replay/README.md).
	[UnityTest]
	[Explicit]
	[Timeout(43_200_000)]
	public IEnumerator Statistical() => RunReplaySession(true, null);

	// Serves SimHost controllers (tools/physics-replay/sim/rs_sim.py) until one
	// sends "shutdown": the host for guide authoring and sessions.
	[UnityTest]
	[Explicit]
	[Timeout(int.MaxValue)]
	public IEnumerator Host() => WithSimHost(null);

	// Pauses, breakpoints, screenshots and rewinds leave every frame's
	// trajectory hash as it was (rs_sim.py selftest).
	[UnityTest]
	[Category(Replay)]
	[Timeout(1_800_000)]
	public IEnumerator SimHostInvariance() => WithSimHost("selftest --pause 2");

	// Every guide on its held-out seeds; each must reach its target as often
	// as its MIN_PASS asks.
	[UnityTest]
	[Explicit]
	[Timeout(43_200_000)]
	public IEnumerator Guides() => WithSimHost("guides --report Library/PhysicsReplay/guides.json");

	// The replay hooks are the only way the harness reaches into the game, and
	// all of them are null outside an attempt.
	[Test]
	public void ReplayHooksAreInert()
	{
		AssertHooksNull();
		var fixture = Type.GetType("RiseAndSwine.Replay.ReplayFixture, Assembly-CSharp", throwOnError: true);
		var clock = fixture.GetProperty("RealTimeSinceStartup", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		double wall = Time.realtimeSinceStartupAsDouble;
		double read = (float)clock.GetValue(null);
		Assert.That(Math.Abs(read - wall), Is.LessThan(1.0),
			"ReplayFixture.RealTimeSinceStartup must be Time.realtimeSinceStartup while no attempt sets the clock.");
	}

	// A run that never reaches its finally block (a cancelled test, a forced
	// exit from Play mode) still gives the Editor its job workers back, and a
	// second run inside the first keeps the count to restore.
	[Test]
	public void JobWorkersComeBackWhenPlayModeExits()
	{
		var workers = Type.GetType("RiseAndSwine.Replay.ReplayJobWorkers, Assembly-CSharp", throwOnError: true);
		const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
		int before = JobsUtility.JobWorkerCount;
		try
		{
			workers.GetMethod("RunOnMainThread", flags).Invoke(null, null);
			workers.GetMethod("RunOnMainThread", flags).Invoke(null, null);
			Assert.That(JobsUtility.JobWorkerCount, Is.EqualTo(0));
			workers.GetMethod("OnPlayModeStateChanged", flags).Invoke(null, new object[] { PlayModeStateChange.ExitingPlayMode });
			Assert.That(JobsUtility.JobWorkerCount, Is.EqualTo(before));
		}
		finally
		{
			JobsUtility.JobWorkerCount = before;
			workers.GetMethod("Restore", flags).Invoke(null, null);
		}
	}

	[TearDown]
	public void CleanupAfterTest()
	{
		string sessionPath = SessionState.GetString(SessionPathKey, string.Empty);
		if (!string.IsNullOrEmpty(sessionPath))
		{
			var replayType = Type.GetType("RiseAndSwine.Core.PhysicsReplay, Assembly-CSharp");
			replayType?.GetMethod("CleanupSession")?.Invoke(null, new object[] { sessionPath });
		}
		int previousMute = SessionState.GetInt(MuteKey, -1);
		if (previousMute >= 0)
		{
			EditorUtility.audioMasterMute = previousMute != 0;
			SessionState.EraseInt(MuteKey);
		}
		SessionState.EraseString(FailureKey);
		SessionState.EraseString(SessionPathKey);
		SessionState.EraseInt(BatchIndexKey);
		SessionState.EraseInt(BatchCountKey);
		RestoreAutomationSessionState();
	}

	// Entering and leaving Play mode reload the scripting domain. The test
	// runner then resumes this iterator at its last yield with its locals
	// lost, so setup must happen inside this iterator before the first yield,
	// and state must cross reloads in SessionState and the temp session file.
	private static IEnumerator RunReplaySession(bool statistical, string filteredCheckPattern,
		int darkCheckSteps = 0, bool flushLights = true, string expectedFailurePattern = null, bool levelSourceCheck = false,
		string borrowedBlueprint = null, bool secondSourceBaked = true, bool retailLightPoolCheck = false)
	{
		SessionState.EraseString(FailureKey);
		SessionState.EraseString(SessionPathKey);
		SessionState.EraseInt(BatchIndexKey);
		SessionState.EraseInt(BatchCountKey);
		BeginAutomationSessionState();
		// Thousands of attempts would otherwise play their sounds on the
		// machine's speakers. PhysicsReplay also switches AudioOutput to
		// its silent clock; this master mute is belt-and-braces.
		SessionState.SetInt(MuteKey, EditorUtility.audioMasterMute ? 1 : 0);
		EditorUtility.audioMasterMute = true;

		// Test asmdefs cannot reference the predefined Assembly-CSharp.
		var replayType = Type.GetType("RiseAndSwine.Core.PhysicsReplay, Assembly-CSharp", throwOnError: true);
		string sessionPath;
		int batchCount;
		if (retailLightPoolCheck)
		{
			object[] args = { 0 };
			sessionPath = (string)InvokeReplay(replayType.GetMethod("PrepareRetailLightPoolCheck",
				BindingFlags.Static | BindingFlags.NonPublic), args);
			batchCount = (int)args[0];
		}
		else if (levelSourceCheck)
		{
			// LevelLoader.DataSource Baked or Bytes, by value: the test cannot
			// name the type.
			var dataSource = Type.GetType("RiseAndSwine.Levels.LevelLoader+DataSource, Assembly-CSharp", throwOnError: true);
			object[] args = { filteredCheckPattern, 0, borrowedBlueprint, Enum.Parse(dataSource, secondSourceBaked ? "Baked" : "Bytes") };
			sessionPath = (string)InvokeReplay(replayType.GetMethod("PrepareLevelSourceCheck",
				BindingFlags.Static | BindingFlags.NonPublic), args);
			batchCount = (int)args[1];
		}
		else if (darkCheckSteps > 0)
		{
			object[] args = { filteredCheckPattern, darkCheckSteps, flushLights, 0 };
			sessionPath = (string)InvokeReplay(replayType.GetMethod("PrepareDarkLevelLightCheck",
				BindingFlags.Static | BindingFlags.NonPublic), args);
			batchCount = (int)args[3];
		}
		else if (filteredCheckPattern != null)
		{
			object[] args = { filteredCheckPattern, null, 0 };
			if (!(bool)InvokeReplay(replayType.GetMethod("TryPrepareFilteredStrictCheck",
				BindingFlags.Static | BindingFlags.NonPublic), args))
			{
				Assert.Ignore("No strict physics replay baseline checked in for this Linux CPU.");
			}
			sessionPath = (string)args[1];
			batchCount = (int)args[2];
		}
		else
		{
			object[] args = { statistical, 0 };
			sessionPath = (string)InvokeReplay(replayType.GetMethod("PrepareSession"), args);
			batchCount = (int)args[1];
		}

		SessionState.SetString(SessionPathKey, sessionPath);
		SessionState.SetInt(BatchCountKey, batchCount);
		SessionState.SetInt(BatchIndexKey, 0);

		while (SessionState.GetInt(BatchIndexKey, 0) < SessionState.GetInt(BatchCountKey, 0))
		{
			// Play mode starts from the open scenes; an empty one boots nothing.
			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			yield return new EnterPlayMode();

			var replay = Type.GetType("RiseAndSwine.Core.PhysicsReplay, Assembly-CSharp", throwOnError: true);
			string activeSessionPath = SessionState.GetString(SessionPathKey, string.Empty);
			int activeBatch = SessionState.GetInt(BatchIndexKey, 0);
			InvokeReplay(replay.GetMethod("BeginBatch"), new object[] { activeSessionPath, activeBatch });
			while (!(bool)replay.GetProperty("Finished").GetValue(null))
			{
				yield return null;
			}
			SessionState.SetString(FailureKey, (string)replay.GetProperty("Failure").GetValue(null) ?? string.Empty);
			yield return new ExitPlayMode();

			string batchFailure = SessionState.GetString(FailureKey, string.Empty);
			if (batchFailure.Length != 0)
			{
				break;
			}
			SessionState.SetInt(BatchIndexKey, SessionState.GetInt(BatchIndexKey, 0) + 1);
		}

		string failure = SessionState.GetString(FailureKey, string.Empty);
		string finalSessionPath = SessionState.GetString(SessionPathKey, string.Empty);
		SessionState.EraseString(FailureKey);
		SessionState.EraseString(SessionPathKey);
		SessionState.EraseInt(BatchIndexKey);
		SessionState.EraseInt(BatchCountKey);
		int savedMute = SessionState.GetInt(MuteKey, -1);
		if (savedMute >= 0)
		{
			EditorUtility.audioMasterMute = savedMute != 0;
			SessionState.EraseInt(MuteKey);
		}

		if (failure.Length != 0)
		{
			var cleanupReplay = Type.GetType("RiseAndSwine.Core.PhysicsReplay, Assembly-CSharp", throwOnError: true);
			InvokeReplay(cleanupReplay.GetMethod("CleanupSession"), new object[] { finalSessionPath });
			if (expectedFailurePattern != null)
			{
				StringAssert.IsMatch(expectedFailurePattern, failure,
					"Dark level must fail before physics step 1 when deferred light colliders are uninitialized.");
				yield break;
			}
			Assert.Fail(failure);
		}

		string snapshotJson = File.ReadAllText(finalSessionPath);
		SessionPlanSnapshot snapshot = JsonUtility.FromJson<SessionPlanSnapshot>(snapshotJson);
		Assert.That(snapshot.ModSession, Is.Not.Null, "PhysicsReplay session did not record ModLoader.Session.");
		Assert.That(snapshot.ModSession.Kind, Is.EqualTo("Automation"), "PhysicsReplay must run in an Automation session.");
		Assert.That(snapshot.ModSession.LoadedModIds == null || snapshot.ModSession.LoadedModIds.Length == 0, Is.True,
			"PhysicsReplay must not have any loaded mods.");

		var completeReplay = Type.GetType("RiseAndSwine.Core.PhysicsReplay, Assembly-CSharp", throwOnError: true);
		if (levelSourceCheck)
		{
			InvokeReplay(completeReplay.GetMethod("CompleteLevelSourceCheck"), new object[] { finalSessionPath });
			RestoreAutomationSessionState();
			yield break;
		}
		InvokeReplay(completeReplay.GetMethod("CompleteSession"), new object[] { finalSessionPath });
		RestoreAutomationSessionState();
	}

	// The replay hooks are all null outside an attempt. Test asmdefs cannot
	// reference the predefined Assembly-CSharp, so this reads them by name.
	// Every file of the Editor's own save folder with its size and write time
	// (no contents: the folder is the maintainer's own); Unity's own Unity/
	// folder (analytics, caches) is left out.
	private static string EverydayProfileFingerprint()
	{
		string root = Application.persistentDataPath;
		if (!Directory.Exists(root))
		{
			return "(no folder)";
		}
		var lines = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
			.Select(path => (path, relative: Path.GetRelativePath(root, path).Replace('\\', '/')))
			.Where(file => !file.relative.StartsWith("Unity/", StringComparison.Ordinal))
			.OrderBy(file => file.relative, StringComparer.Ordinal)
			.Select(file => $"{file.relative} {new FileInfo(file.path).Length} {File.GetLastWriteTimeUtc(file.path):O}");
		return string.Join("\n", lines);
	}

	private static void AssertHooksNull()
	{
		var fixture = Type.GetType("RiseAndSwine.Replay.ReplayFixture, Assembly-CSharp", throwOnError: true);
		const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
		Assert.That(fixture.GetProperty("ProfilePath", flags)?.GetValue(null), Is.Null);
		Assert.That(fixture.GetProperty("AttemptSeed", flags)?.GetValue(null), Is.Null);
		Assert.That(fixture.GetProperty("Scene", flags)?.GetValue(null), Is.Null);
		Assert.That(fixture.GetProperty("HudInput", flags)?.GetValue(null), Is.Null);
		Assert.That(fixture.GetProperty("ContraptionInput", flags)?.GetValue(null), Is.Null);
		Assert.That(fixture.GetProperty("RealTime", flags)?.GetValue(null), Is.Null);
		Assert.That(fixture.GetProperty("IgnoreFocusLoss", flags)?.GetValue(null), Is.EqualTo(false));
		Assert.That(fixture.GetProperty("Offline", flags)?.GetValue(null), Is.EqualTo(false));
	}

	// Runs the SimHost and, unless `controller` is null, the rs_sim.py command
	// that drives it. The host waits for the controller between frames, so
	// the controller runs as its own process; its output goes to a file
	// because the Play sessions reload the scripting domain. Each fresh
	// attempt needs a fresh game clock, so the host runs in one Play session
	// after another until it ends without asking for a restart.
	private static IEnumerator WithSimHost(string controller)
	{
		SessionState.EraseString(FailureKey);
		BeginAutomationSessionState();
		SessionState.SetString(ControllerKey, controller ?? string.Empty);
		SessionState.SetString(EverydayProfileKey, EverydayProfileFingerprint());
		SessionState.SetBool(MuteKey, EditorUtility.audioMasterMute);
		EditorUtility.audioMasterMute = true;
		string log = Path.GetFullPath("Library/PhysicsReplay/rs_sim.log");
		string status = log + ".status";
		Directory.CreateDirectory(Path.GetDirectoryName(log));
		File.Delete(status);
		string portText = Environment.GetEnvironmentVariable("RS_SIM_PORT");
		int port = portText != null ? int.Parse(portText) : DefaultSimPort;
		if (controller != null)
		{
			// The shell writes the exit code once the controller has finished.
			string python = Environment.GetEnvironmentVariable("RS_SIM_PYTHON") ?? "python3";
			string script = Path.GetFullPath("tools/physics-replay/sim/rs_sim.py");
			string command = $"'{python}' -I -B '{script}' --host 127.0.0.1:{port} {controller} --shutdown > '{log}' 2>&1; echo $? > '{status}'";
			Process.Start(new ProcessStartInfo("/bin/sh", $"-c \"{command}\"") { UseShellExecute = false, WorkingDirectory = Directory.GetCurrentDirectory() });
		}
		SessionState.SetBool(RestartKey, true);
		bool ignoreFailingMessages = LogAssert.ignoreFailingMessages;
		LogAssert.ignoreFailingMessages = true;
		try
		{
			while (SessionState.GetBool(RestartKey, false))
			{
				EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
				yield return new EnterPlayMode();

				controller = SessionState.GetString(ControllerKey, string.Empty);
				log = Path.GetFullPath("Library/PhysicsReplay/rs_sim.log");
				status = log + ".status";
				portText = Environment.GetEnvironmentVariable("RS_SIM_PORT");
				port = portText != null ? int.Parse(portText) : DefaultSimPort;
				var replay = Type.GetType("RiseAndSwine.Core.PhysicsReplay, Assembly-CSharp", throwOnError: true);
				InvokeReplay(replay.GetMethod("BeginSimHost"), new object[] { port });
				bool stopping = false;
				while (!(bool)replay.GetProperty("Finished").GetValue(null))
				{
					if (controller.Length != 0 && File.Exists(status) && !stopping)
					{
						// A controller that ended without "shutdown" must not leave the host waiting.
						replay.GetMethod("StopSimHost").Invoke(null, null);
						stopping = true;
					}
					yield return null;
				}
				string failure = (string)replay.GetProperty("Failure").GetValue(null) ?? string.Empty;
				SessionState.SetString(FailureKey, SessionState.GetString(FailureKey, string.Empty) + failure);
				SessionState.SetBool(RestartKey, failure.Length == 0 && (bool)replay.GetProperty("SimHostRestart").GetValue(null));
				yield return new ExitPlayMode();
			}

			AssertHooksNull();
			// Every attempt saves to the fixture's own folder: the Editor's
			// everyday profile (Progress.dat, contraptions, settings) must be
			// exactly as it was, byte for byte and untouched.
			string everyday = SessionState.GetString(EverydayProfileKey, string.Empty);
			SessionState.EraseString(EverydayProfileKey);
			Assert.That(EverydayProfileFingerprint(), Is.EqualTo(everyday),
				$"A SimHost attempt changed the everyday profile in {Application.persistentDataPath}.");

			controller = SessionState.GetString(ControllerKey, string.Empty);
			log = Path.GetFullPath("Library/PhysicsReplay/rs_sim.log");
			status = log + ".status";
			string allFailures = SessionState.GetString(FailureKey, string.Empty);
			SessionState.EraseString(FailureKey);
			SessionState.EraseString(ControllerKey);
			SessionState.EraseBool(RestartKey);
			EditorUtility.audioMasterMute = SessionState.GetBool(MuteKey, false);
			if (controller.Length == 0)
			{
				if (allFailures.Length != 0)
				{
					Assert.Fail(allFailures);
				}
				yield break;
			}
			// Counted a frame at a time, at most a second a frame, as the
			// game's TestTimeout counts it (this assembly cannot reference
			// Assembly-CSharp): the wall clock goes on while the Mac sleeps,
			// and rs_sim.py does not.
			double waited = 0d;
			double last = Time.realtimeSinceStartupAsDouble;
			while (!File.Exists(status) && waited < 60d)
			{
				yield return null;
				double now = Time.realtimeSinceStartupAsDouble;
				waited += Math.Min(Math.Max(now - last, 0d), 1d);
				last = now;
			}
			string exit = File.Exists(status) ? File.ReadAllText(status).Trim() : "(still running)";
			string output = File.Exists(log) ? File.ReadAllText(log) : string.Empty;
			UnityEngine.Debug.Log($"rs_sim.py {controller} (exit {exit}):\n{output}");
			if (allFailures.Length != 0)
			{
				Assert.Fail(allFailures);
			}
			Assert.That(exit, Is.EqualTo("0"), $"rs_sim.py {controller} exit {exit}:\n{output}");
			if (controller.StartsWith("selftest", StringComparison.Ordinal))
			{
				StringAssert.Contains("modSession=Automation loadedMods=0", output,
					"SimHost selftest must verify an Automation mod session with zero loaded mods.");
			}
		}
		finally
		{
			RestoreAutomationSessionState();
			LogAssert.ignoreFailingMessages = ignoreFailingMessages;
		}
	}

	[Serializable]
	private sealed class SessionBatchSnapshot
	{
		public int startLevelIndex;
		public System.Collections.Generic.List<int> levelIndices = new();
	}

	[Serializable]
	private sealed class SessionPlanSnapshot
	{
		public System.Collections.Generic.List<SessionBatchSnapshot> batches = new();
		public RiseAndSwine.Tests.PhysicsReplaySupport.ModSessionSnapshot ModSession;
	}

	private static void BeginAutomationSessionState()
	{
		ModEditorAutomationSession.BeginAutomation(PrevAutomationKey);
	}

	private static void RestoreAutomationSessionState()
	{
		ModEditorAutomationSession.RestoreAutomation(PrevAutomationKey);
	}

	private static object InvokeReplay(MethodInfo method, object[] args)
	{
		try
		{
			return method.Invoke(null, args);
		}
		catch (TargetInvocationException e) when (e.InnerException != null)
		{
			ExceptionDispatchInfo.Capture(e.InnerException).Throw();
			throw;
		}
	}
}

namespace RiseAndSwine.Tests.PhysicsReplaySupport
{
	[Serializable]
	internal sealed class ModSessionSnapshot
	{
		public string Kind;
		public string ProfileName;
		public string[] LoadedModIds;
	}
}
