#if UNITY_EDITOR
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
using UnityEditor;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using RiseAndSwine.Modding;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

public static class PhysicsReplay
{
	private const string ReportDirectory = "Library/PhysicsReplay";
	private const string LevelDirectory = "Assets/Resources/levels/";
	private const string LoaderSuffix = "_loader.prefab";
	private const int StrictSeed = 20261129;
	private static Attempt attempt;
	private static Exception stepFailure;
	private static Scene stagingScene;

	internal static string ProfilePath { get; private set; }
	internal static int? AttemptSeed { get; private set; }

	internal static T LoadEpisodeAsset<T>(string bundle, string name) where T : Object
	{
		string path = $"Assets/BundledAssets/{bundle.ToLowerInvariant()}.unity3d/{name}";
		var asset = AssetDatabase.LoadAssetAtPath<T>(path);
		Require(asset, $"Missing replay asset: {path}");
		return asset;
	}

	// Read by the test after Begin, before it leaves Play mode.
	public static bool Finished { get; private set; }

	private static bool previousSilentMode;

	public static string Failure { get; private set; }

	// Starts a replay in the current Play session. The tests enter Play mode
	// themselves, because strict replay aligns the native clock from its start
	// and an earlier test in the same session would have moved it on.
	public static void Begin(bool statistical) => BeginRun(statistical, null, null, true, true);

	// Entry point for regression tests verifying dark-level light-collider readiness before step 1.
	public static void BeginDarkLevelLightCheck(string filterPattern, int steps, bool flushDeferredLightInit) =>
		BeginRun(false, filterPattern, steps, flushDeferredLightInit, false);

	private static void BeginRun(bool statistical, string filterOverride, int? stepsOverride, bool flushDeferredLightInit, bool writeReport)
	{
		Require(Application.isPlaying, "Begin a physics replay in Play mode.");
		// Tests must not open the audio device. Set RS_REAL_AUDIO=1 to run the
		// same replay with real AudioSource playback for the behaviour check.
		previousSilentMode = AudioOutput.SilentMode;
		AudioOutput.SilentMode = Environment.GetEnvironmentVariable("RS_REAL_AUDIO") != "1";
		Finished = false;
		Failure = null;
		var host = new GameObject("Physics replay");
		Object.DontDestroyOnLoad(host);
		var driver = host.AddComponent<Host>();
		driver.Statistical = statistical;
		driver.FilterOverride = filterOverride;
		driver.StepsOverride = stepsOverride;
		driver.FlushDeferredLightInit = flushDeferredLightInit;
		driver.WriteReport = writeReport;
	}

	private sealed class Host : MonoBehaviour
	{
		public bool Statistical;
		public string FilterOverride;
		public int? StepsOverride;
		public bool FlushDeferredLightInit = true;
		public bool WriteReport = true;

		// Start runs inside the player loop, as a PlayMode test's coroutine did.
		private void Start() => StartCoroutine(Drive(Run(Statistical, FilterOverride, StepsOverride, FlushDeferredLightInit, WriteReport)));

		// Steps nested iterators itself, as Unity would, so that an exception
		// anywhere ends the replay with its message instead of a stalled coroutine.
		private static IEnumerator Drive(IEnumerator run)
		{
			var stack = new Stack<IEnumerator>();
			stack.Push(run);
			while (stack.Count > 0)
			{
				object current;
				try
				{
					if (!stack.Peek().MoveNext())
					{
						stack.Pop();
						continue;
					}
					current = stack.Peek().Current;
				}
				catch (Exception e)
				{
					// The thrower has finished; the iterators waiting on it run their finally blocks.
					stack.Pop();
					while (stack.Count > 0)
					{
						(stack.Pop() as IDisposable)?.Dispose();
					}
					Failure = $"{e.GetType().Name}: {e.Message}\n{e.StackTrace}";
					AudioOutput.SilentMode = previousSilentMode;
					Finished = true;
					yield break;
				}
				if (current is IEnumerator nested)
				{
					stack.Push(nested);
					continue;
				}
				yield return current;
			}
			AudioOutput.SilentMode = previousSilentMode;
			Finished = true;
		}
	}

	private static IEnumerator Run(bool statistical, string filterOverride, int? stepsOverride, bool flushDeferredLightInit, bool writeReport)
	{
		if (!Application.isBatchMode)
		{
			throw new InvalidOperationException("Run the physics replays in a batch-mode Editor.");
		}

		int steps = stepsOverride ?? ReadPositiveInt("PHYSICS_REPLAY_STEPS", statistical ? 1000 : 120);
		int samples = statistical ? ReadPositiveInt("PHYSICS_REPLAY_SEEDS", 50) : 1;
		bool record = !writeReport || Environment.GetEnvironmentVariable("PHYSICS_REPLAY_RECORD") == "1";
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
		string chosenBaseline = Environment.GetEnvironmentVariable("PHYSICS_REPLAY_BASELINE");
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
		string selection = filterOverride ?? Environment.GetEnvironmentVariable("PHYSICS_REPLAY_FILTER") ?? baseline?.selection ?? ".*";
		var filter = new Regex(selection, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		string[] paths = AssetDatabase.FindAssets("t:Prefab", new[] { LevelDirectory.TrimEnd('/') })
			.Select(AssetDatabase.GUIDToAssetPath)
			.Where(path => path.EndsWith(LoaderSuffix, StringComparison.Ordinal) &&
				filter.IsMatch(path.Substring(LevelDirectory.Length)))
			.OrderBy(path => path, StringComparer.Ordinal)
			.ToArray();
		Require(paths.Length > 0, "The replay filter selected no levels.");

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
		bool oldSkipNetwork = NetworkManager.SkipNetworkChecksForTests;
		bool oldSkipOnlineLogin = HatchManager.SkipOnlineLoginForTests;
		float timestep = Time.fixedDeltaTime;
		var report = new Report { platform = platform, selection = selection, unity = Application.unityVersion, steps = steps, timestep = timestep };
		if (baseline != null)
		{
			Require(baseline.platform == platform, $"Replay platform differs from {baselinePath}.");
			Require(baseline.steps == report.steps && baseline.timestep == report.timestep, $"Replay timing differs from {baselinePath}.");
			Require(statistical || baseline.unity == report.unity, $"Strict replay baseline uses Unity {baseline.unity}.");
			var recordedLevels = baseline.results.Select(row => LoaderPath(row.key)).ToHashSet(StringComparer.Ordinal);
			var selectedLevels = paths.Select(path => path.Substring(LevelDirectory.Length));
			Require(statistical ? recordedLevels.IsSupersetOf(selectedLevels) : recordedLevels.SetEquals(selectedLevels),
				statistical ? "The statistical baseline does not cover all selected levels." :
				"Strict replay requires a baseline recorded with the same level selection.");
		}
		var stopwatch = Stopwatch.StartNew();
		Scene replayScene = default;

		try
		{
			Physics.simulationMode = SimulationMode.Script;
			// The float timestep converts to one clock tick less than the fixed
			// step, so a frame would skip its physics step every 2.8M frames.
			Time.captureDeltaTime = timestep;
			var clock = Time.captureDeltaTimeRational.Ticks;
			Time.captureDeltaTimeRational = new RationalTime(
				(long)Math.Round(timestep * (double)clock.Numerator / clock.Denominator), clock);
			Time.maximumDeltaTime = timestep;
			if (!statistical)
			{
				Time.timeScale = 0;
			}
			PlayerLoop.SetPlayerLoop(replayLoop);
			AnimationPlayback.RefreshPlayerLoopInstallation();
			OnDemandRendering.renderFrameInterval = 1000;

			NetworkManager.SkipNetworkChecksForTests = true;
			HatchManager.SkipOnlineLoginForTests = true;
			if (!stagingScene.IsValid())
			{
				Require(!SingletonSpawner.SpawnDone, "A game session is already running in the test domain.");
				ProfilePath = Path.GetFullPath(Path.Combine(ReportDirectory, Guid.NewGuid().ToString("N")));
				Directory.CreateDirectory(ProfilePath);
				stagingScene = SceneManager.CreateScene("SplashScreen");
				SceneManager.SetActiveScene(stagingScene);
				var spawner = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/SingletonSpawner.prefab");
				Object.Instantiate(spawner);
				Singleton<GuiManager>.Instance.IsEnabled = false;
				// The fixture has local progress and no account to log in to.
				Singleton<HatchManager>.Instance.enabled = false;
			}

			QualitySettings.vSyncCount = 0;
			Application.targetFrameRate = int.MaxValue;
			Application.runInBackground = true;
			double timeout = Time.realtimeSinceStartupAsDouble + 30;
			while (!Bundle.initialized && Time.realtimeSinceStartupAsDouble < timeout)
			{
				yield return null;
			}
			Require(Bundle.initialized, "Startup bundles failed to load from Assets/StreamingAssets/AssetBundles.");

			var interval = Time.captureDeltaTimeRational;
			if (!statistical)
			{
				// Start the native scaled clock at the same fixed tick regardless of
				// how many editor frames bootstrap used before the capture clock.
				yield return AdvanceClock(interval.Count * 64, interval);
			}

			foreach (string path in paths)
			{
				var loader = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<LevelLoader>();
				string level = path.Substring(LevelDirectory.Length, path.Length - LevelDirectory.Length - LoaderSuffix.Length);
				// Each attempt begins with freshly instantiated level objects and joints.
				var entries = new List<Result>();
				for (int solution = 0; solution < entries.Count || solution == 0; solution++)
				{
					for (int sample = 0; sample < samples; sample++)
					{
						long startTicks = Time.timeAsRational.Count;
						int seed = statistical ? StrictSeed + sample : StrictSeed;
						Random.InitState(seed);
						GameTime.Pause(false);
						// Each attempt gets a new PhysX scene. Actors that an earlier
						// attempt or the session added and removed would change it.
						replayScene = SceneManager.CreateScene(loader.SceneName, new CreateSceneParameters(LocalPhysicsMode.Physics3D));
						SceneManager.SetActiveScene(replayScene);
						GamePhysics.ReplayScene = replayScene.GetPhysicsScene();
						Object.Instantiate(loader);
						yield return null;

						var manager = Object.FindAnyObjectByType<LevelManager>();
						Require(manager && manager.gameObject.scene == replayScene, $"Level manager failed to load for {level}.");
						// Every shipped template comes from the loader, and the clones
						// enter PhysX in reverse loader order, as in the original game.
						int[] records = manager.DynamicObjectTemplates
							.Select(template => template.GetComponent<DynamicObject>().LoaderRecord).ToArray();
						Require(records.All(record => record >= 0) && records.Zip(records.Skip(1), (a, b) => a >= b).All(ordered => ordered),
							$"The dynamic object templates of {level} are not in reverse loader order: {string.Join(", ", records)}.");
						var blueprints = manager.m_threeStarContraption
							.Where(asset => asset && asset != manager.m_oneStarContraption).ToArray();
						if (solution == 0 && sample == 0)
						{
							entries.Add(new Result { key = $"{level}/one-star" });
							if (blueprints.Length == 0)
							{
								entries.Add(new Result { key = $"{level}/three-star", missing = true });
							}
							for (int i = 0; i < blueprints.Length; i++)
							{
								string label = i == 0 ? "three-star" : $"three-star-{i + 1}";
								entries.Add(new Result { key = $"{level}/{label}" });
							}
						}
						var result = entries[solution];
						if (!statistical)
						{
							result.startTicks = startTicks;
						}
						var blueprint = solution == 0 ? manager.m_oneStarContraption :
							solution - 1 < blueprints.Length ? blueprints[solution - 1] : null;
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

							AttemptSeed = seed;
							try
							{
								manager.SetGameState(LevelManager.GameState.Running);
							}
							finally
							{
								AttemptSeed = null;
							}
							Require(manager.ContraptionRunning, $"Game did not start {result.key}.");
							if (flushDeferredLightInit && manager.LightManager != null)
							{
								FlushPendingLightUpdates(manager.LightManager);
							}
							stepFailure = null;
							attempt = new Attempt(replayScene, statistical, timestep);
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
							}
							if (!statistical)
							{
								result.hash = attempt.Hash.ToString("x16", CultureInfo.InvariantCulture);
								result.simulatedSteps = attempt.Steps;
							}
							attempt = null;
						}
						else
						{
							result.missing = true;
						}

						GamePhysics.ReplayScene = null;
						SceneManager.SetActiveScene(stagingScene);
						if (!statistical)
						{
							Time.timeScale = 0;
						}
						yield return SceneManager.UnloadSceneAsync(replayScene);
						replayScene = default;
						if (result.missing)
						{
							break;
						}
					}
				}
				report.results.AddRange(entries);
			}
		}
		finally
		{
			attempt = null;
			stepFailure = null;
			GamePhysics.ReplayScene = null;
			if (replayScene.IsValid())
			{
				SceneManager.SetActiveScene(stagingScene);
				SceneManager.UnloadSceneAsync(replayScene);
			}
			RestorePlayerLoop(priorLoop);
			Physics.simulationMode = oldSimulation;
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
		}

		report.seconds = stopwatch.Elapsed.TotalSeconds;
		if (writeReport)
		{
			Directory.CreateDirectory(ReportDirectory);
			File.WriteAllText(outputPath, JsonUtility.ToJson(report, true) + "\n");
			Debug.Log($"Physics replay {layer}: {paths.Length} levels, {report.results.Sum(row => row.runs)} attempts " +
				$"in {report.seconds:0.00}s. Report: {outputPath}");
		}
		Require(report.results.Any(row => row.runs != 0), "No selected level supplied a replayable blueprint.");
		if (writeReport && !record)
		{
			Compare(report, baseline, statistical, filter);
		}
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
		foreach (var expression in pig.m_expressions)
		{
			var sounds = expression.sound;
			if (sounds == null || sounds.All(sound => sound))
			{
				continue;
			}
			var replacement = sounds.FirstOrDefault(sound => sound);
			expression.sound = replacement ? sounds.Select(sound => sound ? sound : replacement).ToArray() : Array.Empty<AudioSource>();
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
			}
			scene.GetPhysicsScene().Simulate(timestep);
			Steps++;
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
			if (!manager.m_darkLevel)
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
	private sealed class Report
	{
		public string unity;
		public string platform;
		public string selection;
		public int steps;
		public float timestep;
		public double seconds;
		public List<Result> results = new();
	}

	[Serializable]
	private sealed class Result
	{
		public string key;
		public bool missing;
		public int runs;
		public int passes;
		public string hash;
		public int simulatedSteps;
		public long startTicks;
	}
}
#endif
