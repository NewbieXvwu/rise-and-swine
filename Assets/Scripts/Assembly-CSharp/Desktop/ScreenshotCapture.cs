#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// Capture mode for the per-level screenshot comparison (tools/screenshots/).
// Development builds only, and only when the player is started with
// -rs-capture <directory>. It walks the main UI screens and the construction
// screen of every level, plus a frame shortly after the contraption starts,
// and writes the final composited frame of each as a PNG, with capture.json
// describing the run.
//
// Two ways to take the frame:
// - screen (the player's default): the back buffer at the end of the frame,
//   exactly what the window shows, IMGUI and UI Toolkit included;
// - offscreen (-rs-capture-offscreen, and always in the Editor, see
//   CaptureInEditor): the screen's Base cameras, each with its stack of
//   Overlay cameras, are rendered again in depth order into one render
//   texture of the screen's size, and the UI Toolkit panels are drawn on top
//   of it. This needs no window, so it works in a
//   batch-mode Editor and with the screen locked, where the macOS player
//   stops ticking and the Game view's own image comes out partly upside down.
//   It does not see IMGUI or the final copy to the screen.
//
// To make two runs comparable, the harness, not the game, pins everything
// that varies between runs:
// - Time.captureDeltaTime = 0.02, so every frame advances game time by exactly
//   one physics step whatever the real frame rate is;
// - while a scene loads, which takes a different number of frames each run,
//   game time almost stops, and one frame afterwards brings it to exactly one
//   step past the moment the load began. Every capture therefore happens at
//   the same Time.time in every run, with the same physics step phase.
//   (Animations driven by Time.realtimeSinceStartup, such as some menu
//   buttons and scrolling textures, still differ; compare.py's noise
//   baseline accounts for them);
// - UnityEngine.Random is reseeded before every target, so blinking, facial
//   expressions and the other random visuals replay the same sequence;
// - particle systems are restarted with a fixed seed when a target is ready;
// - the run uses its own save data (the capture build has its own bundle
//   identifier, see CaptureBuild) and -rs-capture-fresh wipes it first.
// The game's own code is not changed for any of this. Sound is muted, VSync
// is off and the development console is kept closed while capturing.
//
// capture.json lists every shot the run was asked for ("expected") and every
// shot that could not be taken with the stage it stopped at ("failed"), so
// tools/screenshots/compare.py can tell a missing shot from one never asked
// for.
//
// Arguments:
//   -rs-capture <dir>          enable, write PNGs and capture.json under <dir>
//   -rs-capture-size WxH       window size in pixels (default 1920x1080)
//   -rs-capture-filter <regex> only targets whose id matches
//   -rs-capture-fresh          delete this build's save data before starting
//   -rs-capture-msaa <n>, -rs-capture-rcas <0|1>, -rs-capture-bicubic <0|1>
//                              override the GraphicsOptions defaults
//   -rs-capture-offscreen      composite offscreen instead of reading the screen
//   -rs-capture-list           write the target ids to targets.txt and quit
public class ScreenshotCapture : MonoBehaviour
{
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void Bootstrap()
	{
		string directory = ScreenshotCapture.Argument("-rs-capture");
		if (string.IsNullOrEmpty(directory))
		{
			return;
		}
		if (ScreenshotCapture.HasFlag("-rs-capture-fresh"))
		{
			ScreenshotCapture.DeleteSaveData();
		}
		// Held still until the main menu is up, like every later load.
		Time.captureDeltaTime = FrozenStep;
		Application.runInBackground = true;
		GameObject gameObject = new GameObject("RS Screenshot Capture");
		DontDestroyOnLoad(gameObject);
		ScreenshotCapture capture = gameObject.AddComponent<ScreenshotCapture>();
		capture.m_directory = Path.GetFullPath(directory);
		capture.m_filter = ScreenshotCapture.Argument("-rs-capture-filter");
		capture.m_offscreen = Application.isEditor || ScreenshotCapture.HasFlag("-rs-capture-offscreen");
		ScreenshotCapture.ParseSize(ScreenshotCapture.Argument("-rs-capture-size"), out capture.m_width, out capture.m_height);
		if (UnityEngine.Screen.width != capture.m_width || UnityEngine.Screen.height != capture.m_height)
		{
			UnityEngine.Screen.SetResolution(capture.m_width, capture.m_height, FullScreenMode.Windowed);
		}
	}

	private void Update()
	{
		AudioOutput.SetListenerVolume(0f);
		// A development build opens its console over the frame whenever game
		// code logs an error, at a different moment in every run.
		Debug.developerConsoleVisible = false;
		if (Time.frameCount % 500 == 0)
		{
			Log("frame " + Time.frameCount + " in " + SceneManager.GetActiveScene().name + ", " + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height);
		}
	}

	private IEnumerator Start()
	{
		double start = Time.timeAsDouble;
		Directory.CreateDirectory(m_directory);
		Log("capture to " + m_directory + " at " + m_width + "x" + m_height);
		yield return WaitForWindow();
		// The graphics options are saved settings, readable once UserSettings
		// has loaded, which happens within the first frames of the splash.
		yield return WaitFor(() => UserSettings.IsReady, LoadTimeoutFrames);
		ApplyGraphicsOverrides();
		yield return Splash();
		yield return WaitFor(() => SceneIs("MainMenu") && !Loader.isLoadingLevel, LoadTimeoutFrames);
		yield return WaitForDailyChallenge();
		yield return Thaw(start);
		List<Target> targets = BuildTargets();
		foreach (Target target in targets)
		{
			if (Selected(target.id))
			{
				m_expected.Add(target.id);
			}
			if (target.runId != null && Selected(target.runId))
			{
				m_expected.Add(target.runId);
			}
		}
		if (ScreenshotCapture.HasFlag("-rs-capture-list"))
		{
			StringBuilder stringBuilder = new StringBuilder();
			foreach (Target target in targets)
			{
				stringBuilder.Append(target.id).Append('\n');
				if (target.runId != null)
				{
					stringBuilder.Append(target.runId).Append('\n');
				}
			}
			File.WriteAllText(Path.Combine(m_directory, "targets.txt"), stringBuilder.ToString());
			Finish();
			yield break;
		}
		foreach (Target target in targets)
		{
			if (!Selected(target.id) && (target.runId == null || !Selected(target.runId)))
			{
				continue;
			}
			Log("target " + target.id);
			ScreenshotCapture.HideFrameCounter();
			UnityEngine.Random.InitState(Seed);
			yield return Guard(target.run(), target.id);
		}
		Finish();
	}

	// The splash screen is only shown while the game starts up, until the main
	// menu has loaded, which in the Editor takes a few frames. It is taken
	// first, as early as the splash is up, and recorded as a failure if the
	// main menu came first.
	private IEnumerator Splash()
	{
		const string id = "ui/splash";
		if (!Selected(id))
		{
			yield break;
		}
		m_expected.Add(id);
		Stage(id, "splash");
		ScreenshotCapture.HideFrameCounter();
		UnityEngine.Random.InitState(Seed);
		yield return Settle(SplashFrames);
		if (!SceneIs("SplashScreen"))
		{
			Fail(id, "splash", "the game had left the splash screen (" + SceneManager.GetActiveScene().name + ")");
			yield break;
		}
		yield return Capture(id);
	}

	private List<Target> BuildTargets()
	{
		GameManager gameManager = Singleton<GameManager>.Instance;
		GameData gameData = gameManager.gameData;
		List<Target> list = new List<Target>();
		list.Add(new Target("ui/main_menu", () => MenuScreen("ui/main_menu", "MainMenu", () => gameManager.LoadMainMenu(false))));
		list.Add(new Target("ui/settings_panel", () => SettingsPanel("ui/settings_panel")));
		list.Add(new Target("ui/episode_selection", () => MenuScreen("ui/episode_selection", "EpisodeSelection", () => gameManager.LoadEpisodeSelection(false))));
		if (ScreenshotCapture.HasFlag("-rs-capture-pilot-flash"))
		{
			list.Add(new Target("pilot/tile_flash", () => TileFlash()));
		}
		if (ScreenshotCapture.HasFlag("-rs-capture-pilot-tile"))
		{
			list.Add(new Target("pilot/tile_open", () => TileNatural("pilot/tile_open", 1)));
			list.Add(new Target("pilot/tile_1s", () => TileNatural("pilot/tile_1s", 50)));
		}
		for (int i = 0; i < gameData.m_episodeLevels.Count; i++)
		{
			string name = gameData.m_episodeLevels[i].Name;
			string id = "ui/level_selection/" + name;
			list.Add(new Target(id, () => MenuScreen(id, name, () => gameManager.LoadLevelSelection(name, false))));
		}
		list.Add(new Target("ui/level_selection/SandboxLevelSelection", () => MenuScreen("ui/level_selection/SandboxLevelSelection", "SandboxLevelSelection", () => Singleton<Loader>.Instance.LoadLevel("SandboxLevelSelection", GameManager.GameState.SandboxLevelSelection, false, true))));
		list.Add(new Target("ui/level_selection/RaceLevelSelection", () => MenuScreen("ui/level_selection/RaceLevelSelection", "RaceLevelSelection", () => gameManager.LoadRaceLevelSelection())));
		list.Add(new Target("ui/cake_race_menu", () => MenuScreen("ui/cake_race_menu", "CakeRaceMenu", () => gameManager.LoadCakeRaceMenu(false))));
		list.Add(new Target("ui/cheats_panel", () => MenuScreen("ui/cheats_panel", "CheatsPanel", () => gameManager.LoadCheatsPanel())));
		for (int i = 0; i < gameData.m_episodeLevels.Count; i++)
		{
			Episode episode = gameData.m_episodeLevels[i];
			for (int j = 0; j < episode.LevelInfos.Count; j++)
			{
				string episodeName = episode.Name;
				int index = j;
				string id = string.Format("level/{0}/{1:00}", episode.Name, j + 1);
				list.Add(new Target(id, id + "/run", () => Level(id, true, () => gameManager.LoadLevelSelectionAndLevel(episodeName, index))));
			}
		}
		foreach (SandboxLevels.LevelData levelData in gameData.m_sandboxLevels.Levels)
		{
			string identifier = levelData.m_identifier;
			string id = "level/sandbox/" + identifier;
			// Sandbox levels have no one-star blueprint, so there is nothing to
			// start and no /run shot to ask for.
			list.Add(new Target(id, () => Level(id, false, () => gameManager.LoadSandboxLevel(identifier, 0))));
		}
		foreach (RaceLevels.LevelData levelData in gameData.m_raceLevels.Levels)
		{
			string identifier = levelData.m_identifier;
			string id = "level/race/" + identifier;
			list.Add(new Target(id, id + "/run", () => Level(id, true, () => gameManager.LoadRaceLevel(identifier))));
		}
		// Last, so that adding them left the timing of every earlier target
		// unchanged. A cutscene is drawn by a single Base camera.
		for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
		{
			string path = SceneUtility.GetScenePathByBuildIndex(i);
			string name = Path.GetFileNameWithoutExtension(path);
			if (path.Contains("/Cutscenes/") && name.StartsWith("Episode", StringComparison.Ordinal))
			{
				string id = "cutscene/" + name;
				list.Add(new Target(id, () => MenuScreen(id, name, () => Singleton<Loader>.Instance.LoadLevel(name, GameManager.GameState.Cutscene, false, true))));
			}
		}
		return list;
	}

	private IEnumerator TileFlash()
	{
		const string id = "pilot/tile_flash";
		Stage(id, "load");
		yield return Load(() => Singleton<GameManager>.Instance.LoadEpisodeSelection(false), () => SceneIs("EpisodeSelection") && !Loader.isLoadingLevel);
		Stage(id, "settle");
		UnityEngine.Random.InitState(Seed);
		yield return Settle(2);
		foreach (SpineCompactPlayback playback in FindObjectsByType<SpineCompactPlayback>(FindObjectsSortMode.None))
		{
			playback.Play("ElPorkado_Idle");
			playback.Sample(4.87f);
		}
		foreach (Spine.Unity.SkeletonAnimation animation in FindObjectsByType<Spine.Unity.SkeletonAnimation>(FindObjectsSortMode.None))
		{
			if (animation.GetComponentInParent<EpisodeButton>() == null)
			{
				continue;
			}
			Spine.SkeletonData data = animation.skeletonDataAsset != null ? animation.skeletonDataAsset.GetSkeletonData(false) : null;
			if (data == null || data.FindAnimation("ElPorkado_Idle") == null)
			{
				continue;
			}
			animation.state.ClearTracks();
			animation.state.SetAnimation(0, "ElPorkado_Idle", true);
			animation.Update(4.87f);
		}
		yield return Settle(2);
		yield return Capture(id);
	}

	private IEnumerator TileNatural(string id, int frames)
	{
		Stage(id, "load");
		yield return Load(() => Singleton<GameManager>.Instance.LoadEpisodeSelection(false), () => SceneIs("EpisodeSelection") && !Loader.isLoadingLevel);
		Stage(id, "settle");
		UnityEngine.Random.InitState(Seed);
		yield return Settle(frames);
		yield return Capture(id);
	}

	private IEnumerator MenuScreen(string id, string scene, Action load)
	{
		Stage(id, "load");
		yield return Load(load, () => SceneIs(scene) && !Loader.isLoadingLevel);
		Stage(id, "settle");
		UnityEngine.Random.InitState(Seed);
		ScreenshotCapture.RestartParticles();
		yield return Settle(ScreenFrames);
		yield return Capture(id);
	}

	private IEnumerator SettingsPanel(string id)
	{
		if (!SceneIs("MainMenu"))
		{
			yield return MenuScreen("ui/main_menu", "MainMenu", () => Singleton<GameManager>.Instance.LoadMainMenu(false));
		}
		Stage(id, "open");
		DesktopSettingsPanel.Open();
		yield return Settle(PanelFrames);
		yield return Capture(id);
		DesktopSettingsPanel.Close();
		yield return Settle(2);
	}

	// The construction screen once the level preview has finished, then the
	// same level a moment after the contraption was started.
	private IEnumerator Level(string id, bool run, Action load)
	{
		string runId = id + "/run";
		Stage(Selected(id) ? id : runId, "load");
		yield return Load(load, () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
		ScreenshotCapture.RemoveDailyLootCrates();
		Stage(m_stageShot, "preview");
		yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, PreviewTimeoutFrames);
		ScreenshotCapture.RemoveDailyLootCrates();
		UnityEngine.Random.InitState(Seed);
		ScreenshotCapture.RestartParticles();
		yield return Settle(BuildFrames);
		if (Selected(id))
		{
			yield return Capture(id);
		}
		LevelManager levelManager = WPFMonoBehaviour.levelManager;
		if (!run || !Selected(runId))
		{
			yield break;
		}
		if (levelManager == null || levelManager.gameState != LevelManager.GameState.Building)
		{
			Fail(runId, "build", "the level is not in its construction screen");
			yield break;
		}
		Stage(runId, "auto-build");
		// An empty grid cannot start, so the level's own one-star blueprint is
		// built first, as the blueprint button would.
		if (levelManager.m_oneStarContraption != null)
		{
			UnityEngine.Random.InitState(Seed);
			levelManager.SetGameState(LevelManager.GameState.AutoBuilding);
			yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.Building, AutoBuildTimeoutFrames);
		}
		if (levelManager == null || levelManager.ContraptionProto == null || !levelManager.ContraptionProto.ValidateContraption())
		{
			Fail(runId, "auto-build", "no contraption that can start");
			yield break;
		}
		Stage(runId, "start");
		UnityEngine.Random.InitState(Seed);
		ScreenshotCapture.RestartParticles();
		Log("starting the contraption");
		EventManager.Send(new UIEvent(UIEvent.Type.Play));
		Stage(runId, "run");
		yield return Settle(RunFrames);
		yield return Capture(runId);
	}

	// The daily challenge sets itself up once the network and the clock
	// answer, at a different moment in every run, and draws from the global
	// UnityEngine.Random when it does. Waiting for it here, with game time
	// still held, keeps those draws out of the targets.
	private IEnumerator WaitForDailyChallenge()
	{
		float deadline = Time.realtimeSinceStartup + DailyChallengeTimeoutSeconds;
		while (!(Singleton<DailyChallenge>.IsInstantiated() && Singleton<DailyChallenge>.Instance.Initialized))
		{
			if (Time.realtimeSinceStartup > deadline)
			{
				Log("warning: the daily challenge did not set itself up; later targets may differ between runs");
				yield break;
			}
			yield return null;
		}
	}

	// The daily challenge's loot crates go to levels chosen by date and by
	// chance. They are removed from the level so that every run shows, and
	// simulates, the same level.
	private static void RemoveDailyLootCrates()
	{
		foreach (LootCrate lootCrate in FindObjectsByType<LootCrate>())
		{
			Destroy(lootCrate.gameObject);
		}
	}

	// Starts a load with game time held almost still, and once it is done
	// lets exactly one step of game time pass since the load began.
	private IEnumerator Load(Action load, Func<bool> loaded)
	{
		double start = Time.timeAsDouble;
		Time.captureDeltaTime = FrozenStep;
		load();
		yield return WaitFor(loaded, LoadTimeoutFrames);
		yield return Thaw(start);
	}

	private IEnumerator Thaw(double start)
	{
		Time.captureDeltaTime = (float)((double)Step - (Time.timeAsDouble - start));
		yield return null;
		Time.captureDeltaTime = Step;
	}

	// Runs a target's coroutine, nested ones included, so that an exception
	// thrown by game code (an event handler, say) ends that target only.
	private IEnumerator Guard(IEnumerator routine, string id)
	{
		while (true)
		{
			object current;
			try
			{
				if (!routine.MoveNext())
				{
					yield break;
				}
				current = routine.Current;
			}
			catch (Exception exception)
			{
				Debug.LogException(exception);
				Fail(m_stageShot ?? id, m_stage, exception.GetType().Name + ": " + exception.Message);
				yield break;
			}
			IEnumerator nested = current as IEnumerator;
			yield return (nested != null) ? Guard(nested, id) : current;
		}
	}

	// The scene and level state of the frame that is captured, for capture.json.
	private void NoteRenderedState()
	{
		m_renderedScene = SceneManager.GetActiveScene().name;
		m_renderedState = (WPFMonoBehaviour.levelManager != null) ? WPFMonoBehaviour.levelManager.gameState.ToString() : string.Empty;
	}

	// Which shot the harness is working towards and how far it got, for the
	// "failed" list.
	private void Stage(string shot, string stage)
	{
		m_stageShot = shot;
		m_stage = stage;
	}

	private void Fail(string shot, string stage, string reason)
	{
		Log("failed " + shot + " at " + stage + ": " + reason);
		m_failures.Add(string.Format("{{\"id\":\"{0}\",\"stage\":\"{1}\",\"reason\":\"{2}\"}}", ScreenshotCapture.Json(shot), ScreenshotCapture.Json(stage), ScreenshotCapture.Json(reason)));
	}

	private IEnumerator WaitForWindow()
	{
		for (int i = 0; i < 600; i++)
		{
			if (UnityEngine.Screen.width == m_width && UnityEngine.Screen.height == m_height)
			{
				yield break;
			}
			yield return null;
		}
		Log("warning: window is " + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height + ", not " + m_width + "x" + m_height);
	}

	private IEnumerator WaitFor(Func<bool> condition, int maxFrames)
	{
		for (int i = 0; i < maxFrames; i++)
		{
			if (condition())
			{
				yield break;
			}
			yield return null;
		}
		m_timedOut = true;
		Log("warning: timed out after " + maxFrames + " frames in " + SceneManager.GetActiveScene().name);
	}

	// Also measures the real time a frame takes while the target settles, a
	// rough cost of the scene (offscreen in the Editor: the Editor's own
	// frame, cameras included).
	private IEnumerator Settle(int frames)
	{
		System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
		for (int i = 0; i < frames; i++)
		{
			yield return null;
		}
		m_frameMilliseconds = (frames > 0) ? stopwatch.Elapsed.TotalMilliseconds / (double)frames : 0.0;
	}

	private IEnumerator Capture(string id)
	{
		Texture2D texture = null;
		if (m_offscreen)
		{
			yield return CaptureOffscreen(delegate (Texture2D result)
			{
				texture = result;
			});
		}
		else
		{
			// ScreenCapture reads the back buffer after every camera, IMGUI and
			// the UI Toolkit panels have drawn into it, in the right
			// orientation on every graphics API.
			yield return new WaitForEndOfFrame();
			NoteRenderedState();
			texture = ScreenCapture.CaptureScreenshotAsTexture();
		}
		int width = texture.width;
		int height = texture.height;
		byte[] png = texture.EncodeToPNG();
		Destroy(texture);
		string file = id + ".png";
		string path = Path.Combine(m_directory, file);
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		File.WriteAllBytes(path, png);
		string state = m_renderedState;
		m_entries.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{{\"id\":\"{0}\",\"file\":\"{1}\",\"scene\":\"{2}\",\"levelState\":\"{3}\",\"width\":{4},\"height\":{5},\"frame\":{6},\"timedOut\":{7},\"frameMs\":{8:0.###}}}", ScreenshotCapture.Json(id), ScreenshotCapture.Json(file), ScreenshotCapture.Json(m_renderedScene), state, width, height, Time.frameCount, m_timedOut ? "true" : "false", m_frameMilliseconds));
		m_timedOut = false;
		Log("captured " + id);
	}

	// Renders what the screen cameras show into a render texture, the way the
	// screen gets it: every Base camera that targets the screen, lowest depth
	// first, each with its camera stack, into one target with the pipeline's
	// MSAA (URP takes a render texture target's sample count from the
	// texture). The UI Toolkit panels are then pointed at the result for one
	// frame, so they draw over it as they would over the screen.
	private IEnumerator CaptureOffscreen(Action<Texture2D> done)
	{
		yield return new WaitForEndOfFrame();
		NoteRenderedState();
		int width = UnityEngine.Screen.width;
		int height = UnityEngine.Screen.height;
		UniversalRenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
		int samples = (pipeline != null) ? pipeline.msaaSampleCount : QualitySettings.antiAliasing;
		RenderTexture composite = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, Mathf.Max(1, samples));
		RenderTexture final = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
		RenderTexture active = RenderTexture.active;
		RenderTexture.active = composite;
		GL.Clear(true, true, Color.black);
		RenderTexture.active = active;
		foreach (Camera camera in ScreenshotCapture.ScreenCameras())
		{
			camera.targetTexture = composite;
			camera.Render();
			camera.targetTexture = null;
		}
		Graphics.Blit(composite, final);
		RenderTexture.ReleaseTemporary(composite);
		List<PanelSettings> panels = new List<PanelSettings>();
		foreach (UIDocument document in FindObjectsByType<UIDocument>())
		{
			if (document.panelSettings != null && document.panelSettings.targetTexture == null && !panels.Contains(document.panelSettings))
			{
				panels.Add(document.panelSettings);
			}
		}
		foreach (PanelSettings panelSettings in panels)
		{
			panelSettings.targetTexture = final;
		}
		yield return null;
		yield return new WaitForEndOfFrame();
		foreach (PanelSettings panelSettings in panels)
		{
			panelSettings.targetTexture = null;
		}
		active = RenderTexture.active;
		RenderTexture.active = final;
		Texture2D texture = new Texture2D(width, height, TextureFormat.RGB24, false);
		texture.ReadPixels(new Rect(0f, 0f, (float)width, (float)height), 0, 0, false);
		texture.Apply(false);
		RenderTexture.active = active;
		RenderTexture.ReleaseTemporary(final);
		done(texture);
	}

	// Enabled Base cameras that draw to the screen, in the order the screen
	// gets them (by depth; ties keep their order). Overlay cameras are drawn
	// by their Base camera's stack.
	private static List<Camera> ScreenCameras()
	{
		List<Camera> list = new List<Camera>();
		foreach (Camera camera in Camera.allCameras)
		{
			UniversalAdditionalCameraData data;
			if (camera.targetTexture == null && (!camera.TryGetComponent<UniversalAdditionalCameraData>(out data) || data.renderType == CameraRenderType.Base))
			{
				list.Add(camera);
			}
		}
		List<Camera> sorted = new List<Camera>(list);
		sorted.Sort(delegate (Camera a, Camera b)
		{
			int order = a.depth.CompareTo(b.depth);
			return (order != 0) ? order : list.IndexOf(a).CompareTo(list.IndexOf(b));
		});
		return sorted;
	}

	// The development FPS counter shows the real frame rate, which differs
	// from run to run.
	private static void HideFrameCounter()
	{
		foreach (FPSCounter fpsCounter in FindObjectsByType<FPSCounter>())
		{
			fpsCounter.enabled = false;
		}
	}

	private void Finish()
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("{\n\"pipeline\":\"").Append(ScreenshotCapture.Json(ScreenshotCapture.PipelineName())).Append("\",\n");
		stringBuilder.Append("\"unity\":\"").Append(ScreenshotCapture.Json(Application.unityVersion)).Append("\",\n");
		stringBuilder.Append("\"graphicsDevice\":\"").Append(ScreenshotCapture.Json(SystemInfo.graphicsDeviceType.ToString())).Append("\",\n");
		stringBuilder.Append("\"mode\":\"").Append(m_offscreen ? "offscreen" : "screen").Append("\",\n");
		stringBuilder.Append("\"size\":\"").Append(m_width).Append('x').Append(m_height).Append("\",\n");
		stringBuilder.Append("\"options\":{\"msaa\":").Append(GraphicsOptions.Msaa).Append(",\"rcas\":").Append(GraphicsOptions.Rcas ? "true" : "false").Append(",\"bicubic\":").Append(GraphicsOptions.Bicubic ? "true" : "false").Append("},\n");
		stringBuilder.Append("\"expected\":[");
		for (int i = 0; i < m_expected.Count; i++)
		{
			stringBuilder.Append((i > 0) ? "," : string.Empty).Append('"').Append(ScreenshotCapture.Json(m_expected[i])).Append('"');
		}
		stringBuilder.Append("],\n");
		stringBuilder.Append("\"failed\":[").Append(string.Join(",", m_failures.ToArray())).Append("],\n");
		stringBuilder.Append("\"captures\":[\n").Append(string.Join(",\n", m_entries.ToArray())).Append("\n]\n}\n");
		File.WriteAllText(Path.Combine(m_directory, "capture.json"), stringBuilder.ToString());
		Log("done, " + m_entries.Count + " captures");
#if UNITY_EDITOR
		Environment.SetEnvironmentVariable("RS_CAPTURE_ARGS", null);
		UnityEditor.EditorApplication.isPlaying = false;
#else
		Application.Quit();
#endif
	}

	private void ApplyGraphicsOverrides()
	{
		// Real frames as fast as they come; game time is fixed per frame.
		GraphicsOptions.VSync = false;
		GraphicsOptions.FrameRateCap = 0;
		string msaa = ScreenshotCapture.Argument("-rs-capture-msaa");
		if (msaa != null)
		{
			GraphicsOptions.Msaa = int.Parse(msaa);
		}
		string rcas = ScreenshotCapture.Argument("-rs-capture-rcas");
		if (rcas != null)
		{
			GraphicsOptions.Rcas = rcas != "0";
		}
		string bicubic = ScreenshotCapture.Argument("-rs-capture-bicubic");
		if (bicubic != null)
		{
			GraphicsOptions.Bicubic = bicubic != "0";
		}
	}

	// Particle systems pick a new random seed each time they play. Restarting
	// them all with one fixed seed when a target is ready makes their state at
	// the capture frame the same in every run.
	private static void RestartParticles()
	{
		ParticleSystem[] array = FindObjectsByType<ParticleSystem>();
		for (int i = 0; i < array.Length; i++)
		{
			ParticleSystem particleSystem = array[i];
			bool isPlaying = particleSystem.isPlaying;
			particleSystem.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
			particleSystem.useAutoRandomSeed = false;
			particleSystem.randomSeed = (uint)Seed;
			if (isPlaying)
			{
				particleSystem.Play(false);
			}
		}
	}

	// Only for the capture build: its bundle identifier ends in ".capture" (see
	// CaptureBuild), so this can never touch a player's real progress.
	private static void DeleteSaveData()
	{
		if (!Application.identifier.EndsWith(".capture", StringComparison.Ordinal))
		{
			Debug.LogError("-rs-capture-fresh ignored: " + Application.identifier + " is not a capture build.");
			return;
		}
		PlayerPrefs.DeleteAll();
		PlayerPrefs.Save();
		DirectoryInfo directoryInfo = new DirectoryInfo(WPFPrefs.PersistentDataPath);
		if (!directoryInfo.Exists)
		{
			return;
		}
		foreach (FileInfo fileInfo in directoryInfo.GetFiles())
		{
			fileInfo.Delete();
		}
		foreach (DirectoryInfo directoryInfo2 in directoryInfo.GetDirectories())
		{
			directoryInfo2.Delete(true);
		}
	}

	private bool Selected(string id)
	{
		return string.IsNullOrEmpty(m_filter) || Regex.IsMatch(id, m_filter);
	}

	private bool SceneIs(string scene)
	{
		return SceneManager.GetActiveScene().name == scene;
	}

	private void Log(string message)
	{
		Debug.LogWarning("[capture] " + message);
	}

	private static string PipelineName()
	{
		return (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.GetType().Name : "BuiltIn";
	}

	private static void ParseSize(string text, out int width, out int height)
	{
		width = 1920;
		height = 1080;
		if (string.IsNullOrEmpty(text))
		{
			return;
		}
		string[] array = text.ToLowerInvariant().Split('x');
		if (array.Length != 2 || !int.TryParse(array[0], out width) || !int.TryParse(array[1], out height))
		{
			Debug.LogError("-rs-capture-size must look like 1920x1080, not " + text);
			width = 1920;
			height = 1080;
		}
	}

	// The player reads the command line. In the Editor (CaptureInEditor) the
	// same arguments come one per line in RS_CAPTURE_ARGS, which survives the
	// domain reload on entering Play mode.
	private static string[] Arguments()
	{
		string environment = Environment.GetEnvironmentVariable("RS_CAPTURE_ARGS");
		if (Application.isEditor)
		{
			return string.IsNullOrEmpty(environment) ? new string[0] : environment.Split('\n');
		}
		return Environment.GetCommandLineArgs();
	}

	private static string Argument(string name)
	{
		string[] commandLineArgs = ScreenshotCapture.Arguments();
		for (int i = 0; i < commandLineArgs.Length - 1; i++)
		{
			if (commandLineArgs[i] == name)
			{
				return commandLineArgs[i + 1];
			}
		}
		return null;
	}

	private static bool HasFlag(string name)
	{
		return Array.IndexOf(ScreenshotCapture.Arguments(), name) >= 0;
	}

	private static string Json(string text)
	{
		return text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", string.Empty);
	}

	// One physics step (Time.fixedDeltaTime, 0.02 s) per frame.
	private const float Step = 0.02f;

	// Game time per frame while a scene loads.
	private const float FrozenStep = 1e-7f;

	private const int Seed = 0x5EED;

	private const int SplashFrames = 1;

	private const int ScreenFrames = 100;

	private const int PanelFrames = 20;

	private const int BuildFrames = 50;

	private const int RunFrames = 25;

	private const int LoadTimeoutFrames = 3000;

	private const int PreviewTimeoutFrames = 1500;

	private const int AutoBuildTimeoutFrames = 3000;

	private const float DailyChallengeTimeoutSeconds = 30f;

	private string m_directory;

	private string m_filter;

	private int m_width;

	private int m_height;

	private bool m_timedOut;

	private bool m_offscreen;

	private double m_frameMilliseconds;

	private readonly List<string> m_entries = new List<string>();

	private readonly List<string> m_failures = new List<string>();

	private readonly List<string> m_expected = new List<string>();

	private string m_stageShot;

	private string m_stage = "start-up";

	private string m_renderedScene = string.Empty;

	private string m_renderedState = string.Empty;

	private sealed class Target
	{
		public Target(string id, Func<IEnumerator> run) : this(id, null, run)
		{
		}

		public Target(string id, string runId, Func<IEnumerator> run)
		{
			this.id = id;
			this.runId = runId;
			this.run = run;
		}

		public readonly string id;

		public readonly string runId;

		public readonly Func<IEnumerator> run;
	}
}
#endif
