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
// The game's own code is not changed for any of this.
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
		UnityEngine.Object.DontDestroyOnLoad(gameObject);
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
		if (Time.frameCount % 500 == 0)
		{
			this.Log("frame " + Time.frameCount + " in " + SceneManager.GetActiveScene().name + ", " + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height);
		}
	}

	private IEnumerator Start()
	{
		double start = Time.timeAsDouble;
		Directory.CreateDirectory(this.m_directory);
		this.Log("capture to " + this.m_directory + " at " + this.m_width + "x" + this.m_height);
		yield return this.WaitForWindow();
		yield return this.Splash();
		yield return this.WaitFor(() => this.SceneIs("MainMenu") && !Loader.isLoadingLevel && UserSettings.IsReady, LoadTimeoutFrames);
		yield return this.WaitForDailyChallenge();
		yield return this.Thaw(start);
		this.ApplyGraphicsOverrides();
		List<Target> targets = this.BuildTargets();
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
			File.WriteAllText(Path.Combine(this.m_directory, "targets.txt"), stringBuilder.ToString());
			this.Finish();
			yield break;
		}
		foreach (Target target in targets)
		{
			if (!this.Selected(target.id) && (target.runId == null || !this.Selected(target.runId)))
			{
				continue;
			}
			this.Log("target " + target.id);
			ScreenshotCapture.HideFrameCounter();
			UnityEngine.Random.InitState(Seed);
			yield return this.Guard(target.run(), target.id);
		}
		this.Finish();
	}

	// The splash screen is only shown while the game starts up, so it is taken
	// before anything else, a fixed number of frames after the window has its size.
	private IEnumerator Splash()
	{
		const string id = "ui/splash";
		if (!this.Selected(id))
		{
			yield break;
		}
		ScreenshotCapture.HideFrameCounter();
		UnityEngine.Random.InitState(Seed);
		yield return this.Settle(SplashFrames);
		yield return this.Capture(id);
	}

	private List<Target> BuildTargets()
	{
		GameManager gameManager = Singleton<GameManager>.Instance;
		GameData gameData = gameManager.gameData;
		List<Target> list = new List<Target>();
		list.Add(new Target("ui/main_menu", () => this.MenuScreen("ui/main_menu", "MainMenu", () => gameManager.LoadMainMenu(false))));
		list.Add(new Target("ui/settings_panel", () => this.SettingsPanel("ui/settings_panel")));
		list.Add(new Target("ui/episode_selection", () => this.MenuScreen("ui/episode_selection", "EpisodeSelection", () => gameManager.LoadEpisodeSelection(false))));
		for (int i = 0; i < gameData.m_episodeLevels.Count; i++)
		{
			string name = gameData.m_episodeLevels[i].Name;
			string id = "ui/level_selection/" + name;
			list.Add(new Target(id, () => this.MenuScreen(id, name, () => gameManager.LoadLevelSelection(name, false))));
		}
		list.Add(new Target("ui/level_selection/SandboxLevelSelection", () => this.MenuScreen("ui/level_selection/SandboxLevelSelection", "SandboxLevelSelection", () => Singleton<Loader>.Instance.LoadLevel("SandboxLevelSelection", GameManager.GameState.SandboxLevelSelection, false, true))));
		list.Add(new Target("ui/level_selection/RaceLevelSelection", () => this.MenuScreen("ui/level_selection/RaceLevelSelection", "RaceLevelSelection", () => gameManager.LoadRaceLevelSelection())));
		list.Add(new Target("ui/cake_race_menu", () => this.MenuScreen("ui/cake_race_menu", "CakeRaceMenu", () => gameManager.LoadCakeRaceMenu(false))));
		list.Add(new Target("ui/cheats_panel", () => this.MenuScreen("ui/cheats_panel", "CheatsPanel", () => gameManager.LoadCheatsPanel())));
		for (int i = 0; i < gameData.m_episodeLevels.Count; i++)
		{
			Episode episode = gameData.m_episodeLevels[i];
			for (int j = 0; j < episode.LevelInfos.Count; j++)
			{
				string episodeName = episode.Name;
				int index = j;
				string id = string.Format("level/{0}/{1:00}", episode.Name, j + 1);
				list.Add(new Target(id, id + "/run", () => this.Level(id, () => gameManager.LoadLevelSelectionAndLevel(episodeName, index))));
			}
		}
		foreach (SandboxLevels.LevelData levelData in gameData.m_sandboxLevels.Levels)
		{
			string identifier = levelData.m_identifier;
			string id = "level/sandbox/" + identifier;
			list.Add(new Target(id, id + "/run", () => this.Level(id, () => gameManager.LoadSandboxLevel(identifier, 0))));
		}
		foreach (RaceLevels.LevelData levelData in gameData.m_raceLevels.Levels)
		{
			string identifier = levelData.m_identifier;
			string id = "level/race/" + identifier;
			list.Add(new Target(id, id + "/run", () => this.Level(id, () => gameManager.LoadRaceLevel(identifier))));
		}
		return list;
	}

	private IEnumerator MenuScreen(string id, string scene, Action load)
	{
		yield return this.Load(load, () => this.SceneIs(scene) && !Loader.isLoadingLevel);
		UnityEngine.Random.InitState(Seed);
		ScreenshotCapture.RestartParticles();
		yield return this.Settle(ScreenFrames);
		yield return this.Capture(id);
	}

	private IEnumerator SettingsPanel(string id)
	{
		if (!this.SceneIs("MainMenu"))
		{
			yield return this.MenuScreen("ui/main_menu", "MainMenu", () => Singleton<GameManager>.Instance.LoadMainMenu(false));
		}
		DesktopSettingsPanel.Open();
		yield return this.Settle(PanelFrames);
		yield return this.Capture(id);
		DesktopSettingsPanel.Close();
		yield return this.Settle(2);
	}

	// The construction screen once the level preview has finished, then the
	// same level a moment after the contraption was started.
	private IEnumerator Level(string id, Action load)
	{
		yield return this.Load(load, () => this.SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
		ScreenshotCapture.RemoveDailyLootCrates();
		yield return this.WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, PreviewTimeoutFrames);
		ScreenshotCapture.RemoveDailyLootCrates();
		UnityEngine.Random.InitState(Seed);
		ScreenshotCapture.RestartParticles();
		yield return this.Settle(BuildFrames);
		if (this.Selected(id))
		{
			yield return this.Capture(id);
		}
		string runId = id + "/run";
		LevelManager levelManager = WPFMonoBehaviour.levelManager;
		if (!this.Selected(runId) || levelManager == null || levelManager.gameState != LevelManager.GameState.Building)
		{
			yield break;
		}
		// An empty grid cannot start, so the level's own one-star blueprint is
		// built first, as the blueprint button would.
		if (levelManager.m_oneStarContraption != null)
		{
			UnityEngine.Random.InitState(Seed);
			levelManager.SetGameState(LevelManager.GameState.AutoBuilding);
			yield return this.WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.Building, AutoBuildTimeoutFrames);
		}
		if (levelManager == null || levelManager.ContraptionProto == null || !levelManager.ContraptionProto.ValidateContraption())
		{
			this.Log("skipped " + runId + ": no contraption that can start");
			yield break;
		}
		UnityEngine.Random.InitState(Seed);
		ScreenshotCapture.RestartParticles();
		this.Log("starting the contraption");
		EventManager.Send(new UIEvent(UIEvent.Type.Play));
		yield return this.Settle(RunFrames);
		yield return this.Capture(runId);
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
				this.Log("warning: the daily challenge did not set itself up; later targets may differ between runs");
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
		foreach (LootCrate lootCrate in UnityEngine.Object.FindObjectsByType<LootCrate>())
		{
			UnityEngine.Object.Destroy(lootCrate.gameObject);
		}
	}

	// Starts a load with game time held almost still, and once it is done
	// lets exactly one step of game time pass since the load began.
	private IEnumerator Load(Action load, Func<bool> loaded)
	{
		double start = Time.timeAsDouble;
		Time.captureDeltaTime = FrozenStep;
		load();
		yield return this.WaitFor(loaded, LoadTimeoutFrames);
		yield return this.Thaw(start);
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
				this.Log("target " + id + " failed: " + exception.GetType().Name);
				this.m_failures.Add(id);
				yield break;
			}
			IEnumerator nested = current as IEnumerator;
			yield return (nested != null) ? this.Guard(nested, id) : current;
		}
	}

	private IEnumerator WaitForWindow()
	{
		for (int i = 0; i < 600; i++)
		{
			if (UnityEngine.Screen.width == this.m_width && UnityEngine.Screen.height == this.m_height)
			{
				yield break;
			}
			yield return null;
		}
		this.Log("warning: window is " + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height + ", not " + this.m_width + "x" + this.m_height);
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
		this.m_timedOut = true;
		this.Log("warning: timed out after " + maxFrames + " frames in " + SceneManager.GetActiveScene().name);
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
		this.m_frameMilliseconds = (frames > 0) ? stopwatch.Elapsed.TotalMilliseconds / (double)frames : 0.0;
	}

	private IEnumerator Capture(string id)
	{
		Texture2D texture = null;
		if (this.m_offscreen)
		{
			yield return this.CaptureOffscreen(delegate(Texture2D result)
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
			texture = ScreenCapture.CaptureScreenshotAsTexture();
		}
		int width = texture.width;
		int height = texture.height;
		byte[] png = texture.EncodeToPNG();
		UnityEngine.Object.Destroy(texture);
		string file = id + ".png";
		string path = Path.Combine(this.m_directory, file);
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		File.WriteAllBytes(path, png);
		string state = (WPFMonoBehaviour.levelManager != null) ? WPFMonoBehaviour.levelManager.gameState.ToString() : string.Empty;
		this.m_entries.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{{\"id\":\"{0}\",\"file\":\"{1}\",\"scene\":\"{2}\",\"levelState\":\"{3}\",\"width\":{4},\"height\":{5},\"frame\":{6},\"timedOut\":{7},\"frameMs\":{8:0.###}}}", ScreenshotCapture.Json(id), ScreenshotCapture.Json(file), ScreenshotCapture.Json(SceneManager.GetActiveScene().name), state, width, height, Time.frameCount, this.m_timedOut ? "true" : "false", this.m_frameMilliseconds));
		this.m_timedOut = false;
		this.Log("captured " + id);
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
		foreach (UIDocument document in UnityEngine.Object.FindObjectsByType<UIDocument>())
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
		sorted.Sort(delegate(Camera a, Camera b)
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
		foreach (FPSCounter fpsCounter in UnityEngine.Object.FindObjectsByType<FPSCounter>())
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
		stringBuilder.Append("\"mode\":\"").Append(this.m_offscreen ? "offscreen" : "screen").Append("\",\n");
		stringBuilder.Append("\"size\":\"").Append(this.m_width).Append('x').Append(this.m_height).Append("\",\n");
		stringBuilder.Append("\"options\":{\"msaa\":").Append(GraphicsOptions.Msaa).Append(",\"rcas\":").Append(GraphicsOptions.Rcas ? "true" : "false").Append(",\"bicubic\":").Append(GraphicsOptions.Bicubic ? "true" : "false").Append("},\n");
		stringBuilder.Append("\"failed\":[");
		for (int i = 0; i < this.m_failures.Count; i++)
		{
			stringBuilder.Append((i > 0) ? "," : string.Empty).Append('"').Append(ScreenshotCapture.Json(this.m_failures[i])).Append('"');
		}
		stringBuilder.Append("],\n");
		stringBuilder.Append("\"captures\":[\n").Append(string.Join(",\n", this.m_entries.ToArray())).Append("\n]\n}\n");
		File.WriteAllText(Path.Combine(this.m_directory, "capture.json"), stringBuilder.ToString());
		this.Log("done, " + this.m_entries.Count + " captures");
#if UNITY_EDITOR
		Environment.SetEnvironmentVariable("RS_CAPTURE_ARGS", null);
		UnityEditor.EditorApplication.isPlaying = false;
#else
		Application.Quit();
#endif
	}

	private void ApplyGraphicsOverrides()
	{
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
		ParticleSystem[] array = UnityEngine.Object.FindObjectsByType<ParticleSystem>();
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
		DirectoryInfo directoryInfo = new DirectoryInfo(Application.persistentDataPath);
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
		return string.IsNullOrEmpty(this.m_filter) || Regex.IsMatch(id, this.m_filter);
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
		return text.Replace("\\", "\\\\").Replace("\"", "\\\"");
	}

	// One physics step (Time.fixedDeltaTime, 0.02 s) per frame.
	private const float Step = 0.02f;

	// Game time per frame while a scene loads.
	private const float FrozenStep = 1e-7f;

	private const int Seed = 0x5EED;

	private const int SplashFrames = 3;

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
