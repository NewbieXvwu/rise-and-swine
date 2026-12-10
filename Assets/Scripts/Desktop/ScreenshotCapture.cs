#if DEVELOPMENT_BUILD || UNITY_EDITOR || RS_CAPTURE
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Localization;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using Unity.IntegerTime;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Button = RiseAndSwine.Ui.Button;
using InputEvent = RiseAndSwine.Core.InputEvent;

namespace RiseAndSwine.Desktop
{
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
	// Capture mode pins the clocks and render state that vary between runs:
	// - Time.captureDeltaTime = 0.02, so every frame advances game time by exactly
	//   one physics step whatever the real frame rate is;
	// - a load through Load(), which takes a different number of frames each run,
	//   advances game time by one clock tick per frame, and one frame afterwards
	//   brings it to exactly one step past the moment the load began, in whole
	//   ticks. Every capture after the first thaw therefore happens at the same
	//   Time.time in every run, with the same physics step phase. The main menu
	//   and Cake Race menu load with Time.timeScale = 0 instead, and ui/splash is
	//   taken before the first thaw, at whatever time startup reached.
	// - GameTime.CaptureRealtime makes the realtime deltas (RealtimeSkeletonAnimation,
	//   the menu shine, scrolling textures) advance by captureDeltaTime too, so
	//   they no longer differ by wall-clock time between runs. The optional
	//   -rs-capture-pin-realtime also pins Update during startup;
	// - UnityEngine.Random is seeded before the first scene loads, so every run
	//   starts from the same main menu, and reseeded before every target, so
	//   blinking, facial expressions and the other random visuals replay the same
	//   sequence;
	// - every particle system gets a fixed seed before its first player-loop
	//   particle update (a system that already simulated in Update is reset, so
	//   that one frame is redone), and particle systems are restarted when a
	//   target is ready;
	// - the run uses its own save data (the capture build has its own bundle
	//   identifier, see CaptureBuild) and -rs-capture-fresh wipes it first.
	// The clock override and render setup are active only during capture. Sound
	// is muted, VSync is off and the development console is kept closed.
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
	//   -rs-capture-locale <id>    play in this locale (en-EN, zh-CN...) instead of
	//                              the system's, through the settings override
	//   -rs-capture-level-source <bytes|baked>
	//                              (Editor) load every level from this source
	//                              (LevelLoader.DataSource)
	//   -rs-capture-offline        (Editor) skip login and live network checks
	//   -rs-capture-list           write the target ids to targets.txt and quit
	//
	// The text/ targets show the world text that the TextMesh -> TextMeshPro
	// conversion touches (docs/plans/animation-and-text.md, T1), and
	// text-samples.json gives the screen rectangle of each such text in every
	// capture, for tools/screenshots/text_pairs.py to cut out and compare.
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
			// Validate every argument before installing the capture clock or the
			// player-loop step: a typo must leave the game untouched instead of
			// leaving it at one clock tick per frame with the particle step
			// installed.
			string fullDirectory = Path.GetFullPath(directory);
			string filter = ScreenshotCapture.Argument("-rs-capture-filter");
			if (!ScreenshotCapture.ValidFilter(filter))
			{
				return;
			}
			if (!ScreenshotCapture.TryParseSize(ScreenshotCapture.Argument("-rs-capture-size"), out int width, out int height))
			{
				return;
			}
			string msaa = ScreenshotCapture.Argument("-rs-capture-msaa");
			if (msaa != null && !int.TryParse(msaa, out _))
			{
				Debug.LogError("-rs-capture-msaa must be an integer, not " + msaa);
				return;
			}
			if (ScreenshotCapture.HasFlag("-rs-capture-fresh"))
			{
				ScreenshotCapture.DeleteSaveData();
			}
			// The main menu shuffles its decorative contraptions and picks their
			// part skins at random as soon as it loads, before any target has
			// reseeded. Unseeded, every run builds a different one, and the level
			// a filtered run loads first inherits its random draws and the physics
			// engine's state.
			UnityEngine.Random.InitState(Seed);
			GameObject gameObject = new GameObject("RS Screenshot Capture");
			DontDestroyOnLoad(gameObject);
			ScreenshotCapture capture = gameObject.AddComponent<ScreenshotCapture>();
#if UNITY_EDITOR
			// The level baker pilot compares levels loaded from their baked
			// prefabs with the binary loader's (LevelLoader.DataSource).
			string levelSource = ScreenshotCapture.Argument("-rs-capture-level-source");
			if (!string.IsNullOrEmpty(levelSource))
			{
				capture.m_restoresDataSource = true;
				capture.m_previousDataSource = LevelLoader.EditorDataSourceOverride;
				LevelLoader.EditorDataSourceOverride = (LevelLoader.DataSource)Enum.Parse(typeof(LevelLoader.DataSource), levelSource, true);
				Debug.Log("Screenshot capture: every level loads from " + LevelLoader.EditorDataSourceOverride);
			}
			// Online data (leaderboards, offers) changes between runs.
			if (ScreenshotCapture.HasFlag("-rs-capture-offline"))
			{
				capture.m_previousNetworkOverrides = (HatchManager.SkipOnlineLoginForTests, NetworkManager.SkipNetworkChecksForTests);
				HatchManager.SkipOnlineLoginForTests = true;
				NetworkManager.SkipNetworkChecksForTests = true;
				// The settings popup shows the install ID as the support ID, new
				// in every fresh run; offline, a fixed one keeps the text the same
				// in-memory without writing Editor or user PlayerPrefs.
				// Never online: every run would log into one shared guest account.
				InstallId.SetAutomationOverride("0123456789abcdef0123456789abcdef");
			}
#endif
			capture.m_directory = fullDirectory;
			capture.m_filter = filter;
			capture.m_offscreen = Application.isEditor || ScreenshotCapture.HasFlag("-rs-capture-offscreen");
			capture.m_width = width;
			capture.m_height = height;
			// Held still until the main menu is up, like every later load.
			GameTime.CapturePinRealtime = ScreenshotCapture.HasFlag("-rs-capture-pin-realtime");
			ScreenshotCapture.Freeze();
			// The first thaw counts from here, not from the first frame of Start:
			// startup takes a different number of frames in every run.
			capture.m_epoch = Time.timeAsRational;
			if (!ScreenshotCapture.InstallParticleSeeding())
			{
				// Keep capturing, but make capture.json say the run is unusable:
				// without the seeding step particles differ between runs.
				capture.m_failures.Add(ScreenshotCapture.Failure("capture", "bootstrap", "particle seeding could not be installed, so the capture is not deterministic"));
			}
			Application.runInBackground = true;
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
			Directory.CreateDirectory(m_directory);
			Log("capture to " + m_directory + " at " + m_width + "x" + m_height);
			yield return WaitForWindow();
			// The graphics options are saved settings, readable once UserSettings
			// has loaded, which happens within the first frames of the splash.
			yield return WaitFor(() => UserSettings.IsReady, LoadTimeoutFrames);
			if (m_timedOut)
			{
				FinishStartupFailure("settings", "user settings did not load");
				yield break;
			}
			ApplyGraphicsOverrides();
			ApplyLocale();
			yield return Splash();
			yield return WaitFor(() => SceneIs("MainMenu") && !Loader.isLoadingLevel, LoadTimeoutFrames);
			if (m_timedOut)
			{
				FinishStartupFailure("main-menu", "the initial main menu did not load");
				yield break;
			}
			yield return WaitForDailyChallenge();
			if (m_timedOut)
			{
				FinishStartupFailure("daily-challenge", "the daily challenge did not initialize");
				yield break;
			}
			// The splash screen needs its realtime configuration timeout to elapse.
			GameTime.CaptureRealtime = true;
			// Splash and the waits before the main menu run on the frozen clock;
			// thaw to one step past the epoch Bootstrap recorded, so the time every
			// later target sees does not depend on how many frames startup took.
			yield return Thaw(m_epoch);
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
				m_targetFailed = false;
				m_timedOut = false;
				Stage(target.id, "start");
				ScreenshotCapture.HideFrameCounter();
				UnityEngine.Random.InitState(Seed);
				SimulationMode simulationMode = Physics.simulationMode;
				yield return Guard(target.run(), target.id);
				if (Physics.simulationMode != simulationMode)
				{
					Physics.simulationMode = simulationMode;
				}
			}
			Finish();
		}

		private void FinishStartupFailure(string stage, string reason)
		{
			const string id = "startup";
			m_expected.Add(id);
			Fail(id, stage, reason);
			Finish();
		}

		private void OnDestroy()
		{
#if UNITY_EDITOR
			if (m_previousNetworkOverrides is { } previous)
			{
				HatchManager.SkipOnlineLoginForTests = previous.skipLogin;
				NetworkManager.SkipNetworkChecksForTests = previous.skipNetworkChecks;
				InstallId.SetAutomationOverride(null);
			}
			if (m_restoresDataSource)
			{
				LevelLoader.EditorDataSourceOverride = m_previousDataSource;
			}
#endif
			GameTime.CapturePinRealtime = false;
			GameTime.CaptureRealtime = false;
			GameTime.CaptureRealtimeFrozen = false;
			// Reset both views of the capture clock: GameTime reads the float one.
			Time.captureDeltaTimeRational = new RationalTime(0, Time.timeAsRational.Ticks);
			Time.captureDeltaTime = 0f;
			ScreenshotCapture.UninstallParticleSeeding();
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
			if (ScreenshotCapture.HasFlag("-rs-capture-mods"))
			{
				list.Add(new Target("mods/settings_profile", () => ModsPage("mods/settings_profile", ModsSection.CaptureSample.Profile)));
				list.Add(new Target("mods/settings_blocked", () => ModsPage("mods/settings_blocked", ModsSection.CaptureSample.Blocked)));
				list.Add(new Target("mods/settings_web", () => ModsPage("mods/settings_web", ModsSection.CaptureSample.Web)));
			}
			if (ScreenshotCapture.HasFlag("-rs-capture-hardcases"))
			{
				list.Add(new Target("hardcases/episode_selection_mid_toggle", () => EpisodeSelectionMidToggle()));
			}
			if (ScreenshotCapture.HasFlag("-rs-capture-batch3"))
			{
				list.Add(new Target("batch3/season_end_dialog", () => SeasonEndDialog()));
			}
			if (ScreenshotCapture.HasFlag("-rs-capture-batch4"))
			{
				list.Add(new Target("batch4/cake_race_banner_mid", () => RaceCompleted("batch4/cake_race_banner_mid", ScreenFrames, true)));
				list.Add(new Target("batch4/cake_race_banner_settled", () => RaceCompleted("batch4/cake_race_banner_settled", ScreenFrames * 3, true)));
				list.Add(new Target("batch4/loot_wheel_prize", () => LootWheelPrize("batch4/loot_wheel_prize")));
			}
#if UNITY_EDITOR
			if (ScreenshotCapture.HasFlag("-rs-capture-batch5"))
			{
				list.Add(new Target("batch5/cake_race_end_mid", () => CakeRaceEnd("batch5/cake_race_end_mid", ScreenFrames * 2)));
				list.Add(new Target("batch5/cake_race_end_settled", () => CakeRaceEnd("batch5/cake_race_end_settled", ScreenFrames * 8)));
			}
			if (ScreenshotCapture.HasFlag("-rs-capture-batch6"))
			{
				list.Add(new Target("batch6/episode_night", () => EpisodeNight("batch6/episode_night")));
				list.Add(new Target("batch6/cake_race_meters", () => CakeRaceEnd("batch6/cake_race_meters", ScreenFrames * 2, CakeRaceShot.Meters)));
			}
			if (ScreenshotCapture.HasFlag("-rs-capture-batch7"))
			{
				list.Add(new Target("batch7/cake_race_timer", () => CakeRaceEnd("batch7/cake_race_timer", ScreenFrames / 4, CakeRaceShot.Timer)));
				list.Add(new Target("batch7/cake_race_timesup", () => CakeRaceEnd("batch7/cake_race_timesup", ScreenFrames / 4, CakeRaceShot.TimesUp)));
			}
			if (ScreenshotCapture.HasFlag("-rs-capture-batch7c"))
			{
				list.Add(new Target("batch7c/episode_groundhogday", () => EpisodeIndex("batch7c/episode_groundhogday", 0)));
				list.Add(new Target("batch7c/episode_roadhogs", () => EpisodeIndex("batch7c/episode_roadhogs", 6)));
			}
			if (ScreenshotCapture.HasFlag("-rs-capture-batch8"))
			{
				list.Add(new Target("batch8/episode_loot_crate", () => EpisodeIndex("batch8/episode_loot_crate", 0)));
				foreach (LootCrateType crateType in new[] { LootCrateType.Bronze, LootCrateType.Cardboard, LootCrateType.Glass, LootCrateType.Gold, LootCrateType.Marble, LootCrateType.Metal, LootCrateType.Wood })
				{
					LootCrateType type = crateType;
					string id = "batch8/crate_" + type.ToString().ToLowerInvariant();
					list.Add(new Target(id, () => LootCrateOpening(id, type, lift: false)));
				}
				list.Add(new Target("batch8/crate_reward", () => LootCrateOpening("batch8/crate_reward", LootCrateType.Wood, lift: false, reveal: true)));
				list.Add(new Target("batch8/horn", () => CakeRaceEnd("batch8/horn", ScreenFrames * 8)));
				list.Add(new Target("batch8/plateau", () => EpisodeIndex("batch8/plateau", 2)));
			}
			if (ScreenshotCapture.HasFlag("-rs-capture-workshop-lamps"))
			{
				list.Add(new Target("batch10/workshop_lamps_incomplete", () => WorkshopMachine("batch10/workshop_lamps_incomplete")));
				list.Add(new Target("batch10/workshop_lamps_complete", () => WorkshopMachine("batch10/workshop_lamps_complete", true)));
			}
#endif
			if (ScreenshotCapture.HasFlag("-rs-capture-pilot-flash"))
			{
				list.Add(new Target("pilot/tile_flash", () => TileFlash()));
			}
			if (ScreenshotCapture.HasFlag("-rs-capture-pilot-tile"))
			{
				list.Add(new Target("pilot/tile_open", () => TileNatural("pilot/tile_open", 1)));
				list.Add(new Target("pilot/tile_1s", () => TileNatural("pilot/tile_1s", 50)));
			}
			for (int i = 0; i < LevelRegistry.MainEpisodes.Count; i++)
			{
				string name = LevelRegistry.MainEpisodes[i].SceneName();
				string id = "ui/level_selection/" + name;
				list.Add(new Target(id, () => MenuScreen(id, name, () => gameManager.LoadLevelSelection(name, false))));
			}
			// The game no longer opens this page (LoadSandboxLevelSelection opens
			// the episode selection's sandbox page). Its Little Pig Adventure
			// button carries an UnlockSandboxSequence, whose Awake unlocks that
			// sandbox as the scene loads; text/levels/LPAUnlock then finds no
			// locked button, so the unlocks are put back afterwards.
			list.Add(new Target("ui/level_selection/SandboxLevelSelection", () => KeepSandboxUnlocks(MenuScreen("ui/level_selection/SandboxLevelSelection", "SandboxLevelSelection", () => Singleton<Loader>.Instance.LoadLevel("SandboxLevelSelection", GameManager.GameState.SandboxLevelSelection, false, true)))));
			list.Add(new Target("ui/level_selection/RaceLevelSelection", () => MenuScreen("ui/level_selection/RaceLevelSelection", "RaceLevelSelection", () => gameManager.LoadRaceLevelSelection())));
			list.Add(new Target("ui/cake_race_menu", () => MenuScreen("ui/cake_race_menu", "CakeRaceMenu", () => gameManager.LoadCakeRaceMenu(false))));
			list.Add(new Target("ui/credits", () => CreditsScreen("ui/credits")));
			list.Add(new Target("ui/king_pig_feed", () => MenuScreen("ui/king_pig_feed", "KingPigFeed", () => Singleton<GameManager>.Instance.LoadKingPigFeed(false))));
			if (ScreenshotCapture.HasFlag("-rs-capture-batch1"))
			{
				list.Add(new Target("batch1/main_menu_settled", () => SettledMenu("batch1/main_menu_settled", "MainMenu", () => gameManager.LoadMainMenu(false))));
				list.Add(new Target("batch1/cake_race_menu_settled", () => SettledMenu("batch1/cake_race_menu_settled", "CakeRaceMenu", () => gameManager.LoadCakeRaceMenu(false))));
				list.Add(new Target("batch1/king_pig_feed_settled", () => SettledMenu("batch1/king_pig_feed_settled", "KingPigFeed", () => Singleton<GameManager>.Instance.LoadKingPigFeed(false))));
			}
			list.Add(new Target("ui/cheats_panel", () => MenuScreen("ui/cheats_panel", "CheatsPanel", () => gameManager.LoadCheatsPanel())));
			for (int i = 0; i < LevelRegistry.MainEpisodes.Count; i++)
			{
				EpisodeDefinition episode = LevelRegistry.MainEpisodes[i];
				for (int j = 0; j < LevelRegistry.LevelsOf(episode).Count; j++)
				{
					string episodeName = episode.SceneName();
					int index = j;
					string id = string.Format("level/{0}/{1:00}", episode.SceneName(), j + 1);
					list.Add(new Target(id, id + "/run", () => Level(id, true, () => gameManager.LoadLevelSelectionAndLevel(episodeName, index))));
				}
			}
			foreach (LevelDefinition sandboxLevel in LevelRegistry.LevelsOf(LevelRegistry.Sandbox))
			{
				string identifier = sandboxLevel.Identifier();
				string id = "level/sandbox/" + identifier;
				// Sandbox levels have no one-star blueprint, so there is nothing to
				// start and no /run shot to ask for.
				list.Add(new Target(id, () => Level(id, false, () => gameManager.LoadSandboxLevel(identifier, 0))));
			}
			foreach (LevelDefinition race in LevelRegistry.LevelsOf(LevelRegistry.Race))
			{
				string identifier = race.Identifier();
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
					list.Add(new Target(id, () => Cutscene(id, name)));
				}
			}
			// World text, last for the same reason.
			list.Add(new Target("text/tooltip", () => TooltipText("text/tooltip")));
			list.Add(new Target("text/main_menu_relocalized", () => RelocalizedMenu("text/main_menu_relocalized")));
			list.Add(new Target("text/part_buttons", () => PartButtonTexts("text/part_buttons", LevelRegistry.MainEpisodes[0].SceneName())));
			list.Add(new Target("text/king_pig_desserts", () => DessertTexts("text/king_pig_desserts")));
			list.Add(new Target("text/leaderboard", () => LeaderboardTexts("text/leaderboard", false)));
			list.Add(new Target("text/leaderboard_player", () => LeaderboardTexts("text/leaderboard_player", true)));
			// After the world texts, for the same reason: the two other
			// comic cutscenes and the loot wheel, which show textures that only
			// these screens draw.
			foreach (string name in new[] { "CakeRaceIntro", "DailyChallenge" })
			{
				string id = "cutscene/" + name;
				list.Add(new Target(id, () => Cutscene(id, name)));
			}
			list.Add(new Target("ui/loot_wheel", () => LootWheelPanel("ui/loot_wheel")));
			// The dialogs of the main menu, opened the way their buttons open them.
			// (The daily reward dialog destroys itself without the Amazon reward
			// system, which the game never starts here.)
			foreach (string dialog in new[] { "SettingsPopup", "ConfirmationPopup", "ConfirmationPopupRestore" })
			{
				string id = "text/menus/" + dialog;
				list.Add(new Target(id, () => MainMenuDialog(id, dialog)));
			}
			list.Add(new Target("text/menus/AboutPage", () => MainMenuCall("text/menus/AboutPage", menu => menu.ShowAboutScreen())));
			list.Add(new Target("text/menus/GetMoreScrap", () => MainMenuCall("text/menus/GetMoreScrap", menu => GetMoreScrap())));
			// The unlock dialogs of locked sandbox (in the episode selection's
			// sandbox page) and race level buttons, opened by tapping the button.
			Action sandbox = () => Singleton<GameManager>.Instance.LoadSandboxLevelSelection();
			list.Add(new Target("text/levels/SandboxUnlock", () => LockedButton("text/levels/SandboxUnlock", "EpisodeSelection", sandbox, button => button.Action is SandboxLevelButtonAction action && action.CurrentKind == SandboxLevelButtonAction.Kind.OpenSandboxUnlockDialog)));
			list.Add(new Target("text/levels/SkullUnlock", () => LockedButton("text/levels/SkullUnlock", "EpisodeSelection", sandbox, button => ScreenshotCapture.Opens<SpecialSandboxUnlockDialog>(button, dialog => dialog.Type == SpecialSandboxUnlockDialog.UnlockType.Skull))));
			list.Add(new Target("text/levels/StatueUnlock", () => LockedButton("text/levels/StatueUnlock", "EpisodeSelection", sandbox, button => ScreenshotCapture.Opens<SpecialSandboxUnlockDialog>(button, dialog => dialog.Type == SpecialSandboxUnlockDialog.UnlockType.Statue))));
			list.Add(new Target("text/levels/LPAUnlock", () => LockedButton("text/levels/LPAUnlock", "EpisodeSelection", sandbox, button => ScreenshotCapture.Opens<TextDialog>(button, dialog => dialog.name == "LPASandboxUnlock(Clone)"))));
			list.Add(new Target("text/levels/RoadHogsUnlock", () => LockedButton("text/levels/RoadHogsUnlock", "RaceLevelSelection", () => gameManager.LoadRaceLevelSelection(), button => ScreenshotCapture.Opens<TextDialog>(button, dialog => dialog.name == "RoadHogsUnlockDialog(Clone)"))));
			// The in-level screens over the first level and the first race level,
			// put in the game state that shows them; and the workshop. (No race
			// level's blueprint reaches its goal, so the race results are not
			// among them; the level/race/<id>/run shots show the race HUD.)
			string firstEpisode = LevelRegistry.MainEpisodes[0].SceneName();
			string firstRace = LevelRegistry.LevelsOf(LevelRegistry.Race)[0].Identifier();
			Action episodeLevel = () => gameManager.LoadLevelSelectionAndLevel(firstEpisode, 0);
			Action raceLevel = () => gameManager.LoadRaceLevel(firstRace);
			// The preview menu (the level's objectives), which the game shows while
			// building; the plain Preview state is only the intro camera.
			list.Add(new Target("text/ingame/Preview", () => LevelState("text/ingame/Preview", episodeLevel, LevelManager.GameState.Building, LevelManager.GameState.PreviewWhileBuilding)));
			list.Add(new Target("text/ingame/Pause", () => LevelState("text/ingame/Pause", episodeLevel, LevelManager.GameState.Building, LevelManager.GameState.PausedWhileBuilding)));
			list.Add(new Target("text/ingame/BuildToolbox", () => BuildToolbox("text/ingame/BuildToolbox", episodeLevel)));
			list.Add(new Target("text/ingame/Run", () => RunHud("text/ingame/Run", episodeLevel)));
			list.Add(new Target("text/ingame/MechanicGift", () => MechanicGift("text/ingame/MechanicGift", episodeLevel)));
			list.Add(new Target("text/ingame/Completed", () => LevelCompleted("text/ingame/Completed", episodeLevel, 3)));
			list.Add(new Target("text/ingame/BonusCompleted", () => BonusCompleted("text/ingame/BonusCompleted")));
			list.Add(new Target("text/ingame/RaceBuild", () => LevelState("text/ingame/RaceBuild", raceLevel, LevelManager.GameState.Building, null)));
			list.Add(new Target("text/ingame/Workshop", () => MenuScreen("text/ingame/Workshop", "Workshop", () => gameManager.LoadWorkshop(false))));
			list.Add(new Target("text/ingame/WorkshopMachine", () => WorkshopMachine("text/ingame/WorkshopMachine")));
			list.Add(new Target("text/ingame/CakeRace", () => CakeRaceHud("text/ingame/CakeRace", "Łukasz")));
			list.Add(new Target("text/ingame/SkullPopup", () => SecretPopup("text/ingame/SkullPopup", "scenario_72", false)));
			list.Add(new Target("text/ingame/StatuePopup", () => SecretPopup("text/ingame/StatuePopup", "episode_6_level_17", true)));
			list.Add(new Target("text/ingame/RoadHogsParts", () => RoadHogsParts("text/ingame/RoadHogsParts")));
			list.Add(new Target("text/ingame/PartListing", () => FoDBanner("text/ingame/PartListing")));
			list.Add(new Target("text/ingame/CakeRacePreview", () => CakeRacePreview("text/ingame/CakeRacePreview")));
			list.Add(new Target("text/ingame/RaceResult", () => RaceResult("text/ingame/RaceResult")));
			// The shop's pages and the confirmations it opens, the dialog a loot
			// crate opens into (its reward rows are LootReward), the daily
			// challenge dialog, and the cake race menu's crate slots (the only
			// screen that makes them).
			list.Add(new Target("text/shop/LootCrates", () => ShopPage("text/shop/LootCrates", null, null)));
			list.Add(new Target("text/shop/PowerUps", () => ShopPage("text/shop/PowerUps", "SuperGlue", null)));
			list.Add(new Target("text/shop/LootCrateConfirm", () => ShopPage("text/shop/LootCrateConfirm", null, shop => shop.ConfirmLootCratePurchase(nameof(ShopProduct.WoodenLootCrate)))));
			list.Add(new Target("text/shop/ProductConfirm", () => ShopPage("text/shop/ProductConfirm", "SuperGlue", shop => shop.ConfirmPurchase(nameof(ShopProduct.SuperGlueSingle), string.Empty, string.Empty, 1))));
			list.Add(new Target("text/shop/LootCrateOpen", () => LootCrateOpening("text/shop/LootCrateOpen", LootCrateType.Wood)));
			list.Add(new Target("text/shop/DailyChallenge", () => DailyChallenge("text/shop/DailyChallenge")));
			list.Add(new Target("text/shop/Slots", () => CakeRaceScreen("text/shop/Slots")));
			list.Add(new Target("text/shop/KingsFavorite", () => KingsFavorite("text/shop/KingsFavorite")));
			list.Add(new Target("text/cakerace/Menu", () => CakeRaceMenuScreen("text/cakerace/Menu")));
			list.Add(new Target("text/cakerace/Leaderboard", () => CakeRaceLeaderboard("text/cakerace/Leaderboard", false)));
			list.Add(new Target("text/cakerace/LeaderboardCups", () => CakeRaceLeaderboard("text/cakerace/LeaderboardCups", true)));
			list.Add(new Target("text/cakerace/SeasonEnd", () => CakeRaceSeasonEnd("text/cakerace/SeasonEnd")));
			list.Add(new Target("text/cakerace/Locked", () => CakeRaceLockedPopup("text/cakerace/Locked")));
			list.Add(new Target("text/cakerace/Unlocked", () => CakeRaceUnlockedPopup("text/cakerace/Unlocked")));
			list.Add(new Target("text/cakerace/Complete", () => CakeRaceEnd("text/cakerace/Complete", ScreenFrames * 8)));
			list.Add(new Target("text/shop/SlotUnlock", () => CakeRaceDialog("text/shop/SlotUnlock", slots => slots.ShowUnlockDialog(LootCrateType.Wood, 160, 3600, null, UnlockLootCrateSlotDialog.UnlockType.PurchaseLockedCrate))));
			list.Add(new Target("text/shop/NoFreeSlots", () => CakeRaceDialog("text/shop/NoFreeSlots", slots => slots.ShowNoFreeSlotsDialog(LootCrateType.Wood, null))));
			for (int page = 0; page < 18; page++)
			{
				int pageIndex = page;
				string id = $"text/credits/{page:00}";
				list.Add(new Target(id, () => CreditsScreen(id, pageIndex)));
			}
			// Last: once opened, the loot wheel comes back with every main menu.
			list.Add(new Target("text/menus/LootWheel", () => MainMenuDialog("text/menus/LootWheel", "LootWheel")));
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
				if (playback.State == null || playback.State.Data.FindAnimation("ElPorkado_Idle") == null)
				{
					continue;
				}
				playback.State.ClearTracks();
				playback.State.SetAnimation(0, "ElPorkado_Idle", true);
				playback.Update(4.87f);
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

		// A locked sandbox episode's tooltip, opened at its button the way
		// TooltipInfo.Show opens it, with that tooltip's two-line text. The
		// sandbox episode buttons are the episode selection's rotated page:
		// LoadSandboxLevelSelection loads EpisodeSelection turned to it, not the
		// SandboxLevelSelection scene.
		private IEnumerator TooltipText(string id)
		{
			Stage(id, "load");
			yield return Load(() => Singleton<GameManager>.Instance.LoadSandboxLevelSelection(), () => SceneIs("EpisodeSelection") && !Loader.isLoadingLevel);
			Stage(id, "open");
			TooltipInfo info = null;
			foreach (TooltipInfo candidate in FindObjectsByType<TooltipInfo>())
			{
				if (info == null || string.CompareOrdinal(ScreenshotCapture.PathOf(candidate.transform), ScreenshotCapture.PathOf(info.transform)) < 0)
				{
					info = candidate;
				}
			}
			if (info == null)
			{
				Fail(id, "open", "no TooltipInfo on the sandbox page of the episode selection");
				yield break;
			}
			var tooltip = Instantiate(Singleton<GameManager>.Instance.gameData.m_tooltipPrefab).GetComponent<Tooltip>();
			tooltip.transform.position = info.transform.position;
			tooltip.SetLocaleKey("INFO_PLAY_EPISODE_LEVELS");
			tooltip.SetTarget(info.transform);
			UnityEngine.Random.InitState(Seed);
			yield return Settle(ScreenFrames);
			yield return Capture(id);
		}

		// The main menu after the language changes under it (as the settings
		// panel changes it): its texts take the new locale's font and size. The
		// run's locale comes back afterwards.
		private IEnumerator RelocalizedMenu(string id)
		{
			yield return LoadMainMenu();
			string locale = Singleton<Localizer>.Instance.CurrentLocale;
			Stage(id, "switch");
			Singleton<Localizer>.Instance.SetLocaleOverride(locale == "zh-TW" ? "fr-FR" : "zh-TW");
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames);
			yield return Capture(id);
			Singleton<Localizer>.Instance.SetLocaleOverride(locale);
			yield return Settle(2);
		}

		// The part counters of a level's construction screen, and a star-limited
		// part button next to the first part, filled the way PartSelector fills it.
		private IEnumerator PartButtonTexts(string id, string episode)
		{
			Stage(id, "load");
			yield return Load(() => Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel(episode, 0), () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
			ScreenshotCapture.RemoveDailyLootCrates();
			Stage(id, "preview");
			yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, PreviewTimeoutFrames);
			PartSelector selector = FindAnyObjectByType<PartSelector>();
			PartCounter first = null;
			foreach (PartCounter counter in FindObjectsByType<PartCounter>())
			{
				// The top button of the first column, whatever order the
				// objects come in.
				Vector3 position = counter.transform.parent.position;
				if (first == null || position.x < first.transform.parent.position.x || (position.x == first.transform.parent.position.x && position.y > first.transform.parent.position.y))
				{
					first = counter;
				}
			}
			if (selector == null || first == null)
			{
				Fail(id, "preview", "no part buttons");
				yield break;
			}
			Transform button = first.transform.parent;
			GameObject unavailable = Instantiate(selector.m_unavailablePartButtonPrefab, button.parent);
			unavailable.transform.localPosition = button.localPosition + Vector3.up * 2.4f;
			ScreenshotCapture.SetText(unavailable.transform.Find("Starlimit").gameObject, "15");
			ScreenshotCapture.SetSortingOrder(unavailable, 1);
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(BuildFrames);
			yield return Capture(id);
		}

		// King Pig's dessert buttons, with two desserts in stock.
		private IEnumerator DessertTexts(string id)
		{
			GameData gameData = Singleton<GameManager>.Instance.gameData;
			GameProgress.SetDessertCount(gameData.m_desserts[0].GetComponent<Dessert>().saveId, 3);
			GameProgress.SetDessertCount(gameData.m_desserts[1].GetComponent<Dessert>().saveId, 12);
			yield return MenuScreen(id, "KingPigFeed", () => Singleton<GameManager>.Instance.LoadKingPigFeed(false));
		}

		// The cake race leaderboard once it has loaded, every row refilled with
		// the same names, scores and ranks (one past 100, whose label shrinks), so
		// that the shot does not follow the online leaderboard; the list stays
		// where the game scrolled it, under the top edge of its frame. Or the local
		// player's page, with the coins won.
		private IEnumerator LeaderboardTexts(string id, bool playerPage)
		{
			GameProgress.SetInt(ProgressKeys.CakeRaceCoinsWon, 2500, GameProgress.Location.Local);
			Stage(id, "load");
			yield return LoadCakeRaceMenu();
			Stage(id, "open");
			FindAnyObjectByType<CakeRaceMenu>().OpenLeaderboardDialog();
			yield return WaitFor(() => FindObjectsByType<LeaderboardEntry>().Length > 5, LoadTimeoutFrames);
			yield return Settle(ScreenFrames);
			LeaderboardDialog dialog = FindAnyObjectByType<LeaderboardDialog>();
			var entries = new List<LeaderboardEntry>(FindObjectsByType<LeaderboardEntry>(FindObjectsInactive.Include));
			entries.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
			for (int i = 0; i < entries.Count; i++)
			{
				int rank = i < entries.Count - 1 ? i : 122;
				entries[i].SetInfo("rs-capture-" + i, "Player " + (i + 1), 2000000 - i * 7531, rank);
			}
			if (playerPage)
			{
				dialog.ShowPlayerInfo("Player", 12345, 4, HatchManager.CurrentPlayer.PlayFabID);
				yield return Settle(PanelFrames);
				// Drag the page up to the trophies and the coins won, as a finger would.
				foreach (VerticalScroller scroller in FindObjectsByType<VerticalScroller>())
				{
					if (scroller.name == "PlayerInfoContainer")
					{
						var from = new Vector3(UnityEngine.Screen.width * 0.5f, UnityEngine.Screen.height * 0.1f);
						var to = from + Vector3.up * (UnityEngine.Screen.height * 0.8f);
						scroller.OnPress(from);
						scroller.OnDrag(to);
						scroller.OnDrag(to);
						scroller.OnRelease();
					}
				}
			}
			UnityEngine.Random.InitState(Seed);
			yield return Settle(ScreenFrames);
			yield return Capture(id);
		}

		// A dialog of the main menu, a root object: a TextDialog opens itself
		// (the loot wheel's is below its root), a confirmation is shown.
		private IEnumerator MainMenuDialog(string id, string name)
		{
			yield return MainMenuCall(id, menu =>
			{
				foreach (Transform root in FindObjectsByType<Transform>(FindObjectsInactive.Include))
				{
					if (root.parent != null || root.name != name)
					{
						continue;
					}
					TextDialog dialog = root.GetComponentInChildren<TextDialog>(true);
					if (dialog != null)
					{
						dialog.Open();
					}
					else
					{
						root.gameObject.SetActive(true);
					}
					return;
				}
				throw new InvalidOperationException("The main menu has no " + name);
			});
		}

		// A level in a game state: once it reaches the first one, the second is
		// set as the game would set it (a pause, the results...).
		private IEnumerator LevelState(string id, Action load, LevelManager.GameState reached, LevelManager.GameState? next)
		{
			Stage(id, "load");
			yield return Load(load, () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
			ScreenshotCapture.RemoveDailyLootCrates();
			Stage(id, "state");
			yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == reached, PreviewTimeoutFrames);
			if (WPFMonoBehaviour.levelManager == null || WPFMonoBehaviour.levelManager.gameState != reached)
			{
				Fail(id, "state", "the level did not reach " + reached);
				yield break;
			}
			if (next.HasValue)
			{
				WPFMonoBehaviour.levelManager.SetGameState(next.Value);
			}
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(next.HasValue ? ScreenFrames : BuildFrames);
			yield return Capture(id);
		}

		// A level's results: its one-star blueprint built and run until the goal
		// is reached, as the Level targets start it.
		private IEnumerator LevelCompleted(string id, Action load, int desserts = 0, int settleFrames = ScreenFrames * 3)
		{
			Stage(id, "load");
			yield return Load(load, () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
			ScreenshotCapture.RemoveDailyLootCrates();
			yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, PreviewTimeoutFrames);
			LevelManager levelManager = WPFMonoBehaviour.levelManager;
			if (levelManager == null || levelManager.gameState != LevelManager.GameState.Building || levelManager.OneStarContraption == null)
			{
				Fail(id, "build", "no construction screen or no one-star blueprint");
				yield break;
			}
			Stage(id, "auto-build");
			UnityEngine.Random.InitState(Seed);
			levelManager.SetGameState(LevelManager.GameState.AutoBuilding);
			yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.Building, AutoBuildTimeoutFrames);
			Stage(id, "run");
			// The results read the dessert count at completion; the count is
			// otherwise only raised by collecting desserts in the run.
			if (desserts > 0)
			{
				levelManager.CollectedDessertsCount = desserts;
			}
			UnityEngine.Random.InitState(Seed);
			EventManager.Send(new UIEvent(UIEvent.Type.Play));
			yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.Completed, LoadTimeoutFrames);
			if (levelManager == null || levelManager.gameState != LevelManager.GameState.Completed)
			{
				Fail(id, "run", "the blueprint did not reach the goal");
				yield break;
			}
			ScreenshotCapture.RestartParticles();
			// The results count up and stamp their stars for about five seconds.
			yield return Settle(settleFrames);
			yield return Capture(id);
		}

		// The build screen with the toolbox open: the power-up amount labels and
		// the schematics numbers only show there. The power-up tutorial would
		// cover the toolbox on a fresh save, so the capture skips it.
		private IEnumerator BuildToolbox(string id, Action load)
		{
			Stage(id, "load");
			yield return Load(load, () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
			ScreenshotCapture.RemoveDailyLootCrates();
			yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, PreviewTimeoutFrames);
			if (WPFMonoBehaviour.levelManager == null || WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.Building)
			{
				Fail(id, "build", "the level did not reach the build screen");
				yield break;
			}
			Stage(id, "toolbox");
			WPFMonoBehaviour.levelManager.ShowPowerupTutorial = true;
			ToolboxButton toolbox = FindAnyObjectByType<ToolboxButton>(FindObjectsInactive.Include);
			if (toolbox == null)
			{
				Fail(id, "toolbox", "no toolbox button on the build screen");
				yield break;
			}
			if (!toolbox.ToolboxOpen)
			{
				toolbox.OnPressed();
			}
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames);
			yield return Capture(id);
		}

		// A level's HUD while its contraption runs: the stars, desserts and score
		// counters and the reward timers, which the build and race captures do not
		// show.
		private IEnumerator RunHud(string id, Action load)
		{
			Stage(id, "load");
			yield return Load(load, () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
			ScreenshotCapture.RemoveDailyLootCrates();
			yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, PreviewTimeoutFrames);
			LevelManager levelManager = WPFMonoBehaviour.levelManager;
			if (levelManager == null)
			{
				Fail(id, "build", "no level");
				yield break;
			}
			Stage(id, "auto-build");
			UnityEngine.Random.InitState(Seed);
			if (levelManager.OneStarContraption != null)
			{
				levelManager.SetGameState(LevelManager.GameState.AutoBuilding);
				yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.Building, AutoBuildTimeoutFrames);
			}
			Stage(id, "run");
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			EventManager.Send(new UIEvent(UIEvent.Type.Play));
			yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.Running, PreviewTimeoutFrames);
			if (levelManager == null || levelManager.gameState != LevelManager.GameState.Running)
			{
				Fail(id, "run", "the contraption did not start");
				yield break;
			}
			yield return Settle(ScreenFrames);
			yield return Capture(id);
		}

		// The mechanic gift screen. Its gift comes from System.Random, so the
		// capture allows one gift only and every run shows that button's label;
		// the other gifts' labels are inactive unless they are the chosen one.
		private IEnumerator MechanicGift(string id, Action load)
		{
			Stage(id, "load");
			yield return Load(load, () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
			ScreenshotCapture.RemoveDailyLootCrates();
			yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, PreviewTimeoutFrames);
			if (WPFMonoBehaviour.levelManager == null)
			{
				Fail(id, "build", "no level");
				yield break;
			}
			Stage(id, "gift");
			WPFMonoBehaviour.levelManager.LevelAllowsSuperGlue = true;
			WPFMonoBehaviour.levelManager.LevelAllowsSuperMagnet = false;
			WPFMonoBehaviour.levelManager.LevelAllowsTurboCharge = false;
			WPFMonoBehaviour.levelManager.SetGameState(LevelManager.GameState.MechanicGiftScreen);
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames);
			yield return Capture(id);
		}

		// The results of the first row's last level with the row's other levels
		// seeded to three stars: three-starring a row unlocks its joker level, so
		// the bonus-level panel and its level number are drawn. Desserts are
		// seeded for the dessert reward, and the stars are put back afterwards.
		private IEnumerator BonusCompleted(string id)
		{
			EpisodeDefinition episode = LevelRegistry.MainEpisodes[0];
			IReadOnlyList<LevelDefinition> levels = LevelRegistry.LevelsOf(episode);
			if (levels.Count < 4)
			{
				Fail(id, "load", "episode 1 has no row of four levels");
				yield break;
			}
			var stars = new int[4];
			for (int i = 0; i < 4; i++)
			{
				stars[i] = GameProgress.GetInt(ProgressKeys.LevelStars(levels[i].SceneName()), 0, GameProgress.Location.Local, null);
				if (i < 3)
				{
					// The completion writes the current level's own star count, so
					// only the row's earlier levels can be seeded.
					GameProgress.SetInt(ProgressKeys.LevelStars(levels[i].SceneName()), 3, GameProgress.Location.Local);
				}
			}
			string episodeName = episode.SceneName();
			yield return LevelCompleted(id, () => Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel(episodeName, 3), 3, ScreenFrames * 4);
			for (int i = 0; i < 4; i++)
			{
				GameProgress.SetInt(ProgressKeys.LevelStars(levels[i].SceneName()), stars[i], GameProgress.Location.Local);
			}
		}

		// A race level's results screen, the only place ResultTime is drawn: a
		// cake race on R-1 is started and then completed, and the results are
		// captured once their rewards have settled.
		private IEnumerator RaceCompleted(string id, int settleFrames = -1, bool timeOut = false)
		{
			try
			{
				Stage(id, "load");
				yield return Load(() =>
				{
					CakeRaceMode.OpponentReplay = new CakeRace.CakeRaceReplay("capture", "Hogster", 42, false, new Dictionary<int, int>());
					LevelManager.GameModeIndex = 1;
					Singleton<GameManager>.Instance.LoadRaceLevel("R-1");
				}, () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
				ScreenshotCapture.RemoveDailyLootCrates();
				yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode, PreviewTimeoutFrames);
				LevelManager levelManager = WPFMonoBehaviour.levelManager;
				if (levelManager == null || !(levelManager.CurrentGameMode is CakeRaceMode))
				{
					Fail(id, "build", "R-1 did not load as a cake race");
					yield break;
				}
				Stage(id, "auto-build");
				UnityEngine.Random.InitState(Seed);
				if (levelManager.OneStarContraption != null)
				{
					levelManager.SetGameState(LevelManager.GameState.AutoBuilding);
					yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.Building, AutoBuildTimeoutFrames);
				}
				Stage(id, "run");
				UnityEngine.Random.InitState(Seed);
				ScreenshotCapture.RestartParticles();
				EventManager.Send(new UIEvent(UIEvent.Type.Play));
				yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.Running, PreviewTimeoutFrames);
				if (levelManager == null || levelManager.gameState != LevelManager.GameState.Running)
				{
					Fail(id, "run", "the cake race did not start");
					yield break;
				}
				Stage(id, "complete");
				if (timeOut)
				{
					var mode = (CakeRaceMode)levelManager.CurrentGameMode;
					typeof(CakeRaceMode).GetProperty("RaceTimeLeft").SetValue(mode, 0.01f);
					yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.CakeRaceCompleted, PreviewTimeoutFrames * 4);
				}
				else
				{
					levelManager.SetGameState(LevelManager.GameState.Completed);
				}
				ScreenshotCapture.RestartParticles();
				yield return Settle(settleFrames < 0 ? ScreenFrames * 3 : settleFrames);
				yield return Capture(id);
			}
			finally
			{
				ResetCakeRaceMode();
			}
		}

		// A cake race's preview menu: its personal-best dialog only exists in that
		// mode (CakeRacePersonalBestDialog hides itself otherwise), so the normal
		// level preview never shows those three labels.
		private IEnumerator CakeRacePreview(string id)
		{
			try
			{
				Stage(id, "load");
				yield return Load(() =>
				{
					CakeRaceMode.OpponentReplay = new CakeRace.CakeRaceReplay("capture", "Hogster", 42, false, new Dictionary<int, int>());
					LevelManager.GameModeIndex = 1;
					Singleton<GameManager>.Instance.LoadRaceLevel("R-1");
				}, () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
				ScreenshotCapture.RemoveDailyLootCrates();
				yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, PreviewTimeoutFrames);
				if (WPFMonoBehaviour.levelManager == null || !(WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode))
				{
					Fail(id, "build", "R-1 did not load as a cake race");
					yield break;
				}
				Stage(id, "preview");
				WPFMonoBehaviour.levelManager.SetGameState(LevelManager.GameState.PreviewWhileBuilding);
				UnityEngine.Random.InitState(Seed);
				ScreenshotCapture.RestartParticles();
				yield return Settle(ScreenFrames);
				yield return Capture(id);
			}
			finally
			{
				ResetCakeRaceMode();
			}
			Stage(id, "close");
			yield return LoadMainMenu();
		}

		// The real cake-race end screen. A cake race needs a Pig in the
		// contraption before the Running transition calls FindPig(), so R-1's
		// blueprint is built (BuildCakeRaceBlueprint), and the race is timed out
		// to reach the end screen.
		private IEnumerator CakeRaceEnd(string id, int settleFrames, CakeRaceShot shot = CakeRaceShot.EndScreen)
		{
			try
			{
				Stage(id, "load");
				yield return Load(() =>
				{
					// A fixed score for the opponent: with both scores zero the meter's fill
					// ratio is undefined and the opponent name under it lands at a
					// different x on every run.
					CakeRaceMode.OpponentReplay = new CakeRace.CakeRaceReplay("capture", "Hogster", 42, false, new Dictionary<int, int> { { 0, 120 }, { 1, 90 }, { 2, 60 } });
					LevelManager.GameModeIndex = 1;
					ScreenshotCapture.PinCakeRaceTrack("R-1");
					Singleton<GameManager>.Instance.LoadRaceLevel("R-1");
				}, () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
				ScreenshotCapture.RemoveDailyLootCrates();
				yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building && WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode, PreviewTimeoutFrames);
				LevelManager levelManager = WPFMonoBehaviour.levelManager;
				if (levelManager == null || !(levelManager.CurrentGameMode is CakeRaceMode))
				{
					Fail(id, "build", "R-1 did not load as a cake race");
					yield break;
				}
				Stage(id, "build");
				UnityEngine.Random.InitState(Seed);
				if (!BuildCakeRaceBlueprint(id, levelManager))
				{
					yield break;
				}
				yield return WaitFor(() => levelManager == null || (levelManager.gameState == LevelManager.GameState.Building && levelManager.ContraptionProto != null && levelManager.ContraptionProto.FindPig() != null), PreviewTimeoutFrames);
				if (levelManager == null || levelManager.ContraptionProto == null || levelManager.ContraptionProto.FindPig() == null)
				{
					Fail(id, "build", "the race contraption has no Pig");
					yield break;
				}
				Stage(id, "run");
				UnityEngine.Random.InitState(Seed);
				ScreenshotCapture.RestartParticles();
				EventManager.Send(new UIEvent(UIEvent.Type.Play));
				yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.Running, PreviewTimeoutFrames);
				if (levelManager == null || levelManager.gameState != LevelManager.GameState.Running)
				{
					Fail(id, "run", "the cake race did not start");
					yield break;
				}
				if (shot == CakeRaceShot.Meters)
				{
					Stage(id, "meters");
					ScreenshotCapture.RestartParticles();
					yield return Settle(settleFrames);
					yield return Capture(id);
					yield break;
				}
				if (shot == CakeRaceShot.Timer || shot == CakeRaceShot.TimesUp)
				{
					// Give the clock a short budget and start it the way CakeRaceMode
					// does when the Pig first moves; the HUD schedules its critical
					// mode from the timer-started event.
					var timerMode = (CakeRaceMode)levelManager.CurrentGameMode;
					typeof(CakeRaceMode).GetField("timeRunning", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(timerMode, true);
					typeof(CakeRaceMode).GetProperty("RaceTimeLeft").SetValue(timerMode, 12f);
					EventManager.Send(new UIEvent(UIEvent.Type.CakeRaceTimerStarted));
					if (shot == CakeRaceShot.Timer)
					{
						yield return WaitFor(() => timerMode == null || timerMode.RaceTimeLeft <= 2.2f, PreviewTimeoutFrames * 6);
						Stage(id, "critical");
					}
					else
					{
						yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.CakeRaceExploding, PreviewTimeoutFrames * 6);
						Stage(id, "times-up");
					}
					ScreenshotCapture.RestartParticles();
					yield return Settle(settleFrames);
					yield return Capture(id);
					yield break;
				}
				Stage(id, "time-out");
				var mode = (CakeRaceMode)levelManager.CurrentGameMode;
				// Update only decrements once the Pig has moved; a forced race may not
				// move, so start the timer explicitly and let the real time-out path run.
				typeof(CakeRaceMode).GetField("timeRunning", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(mode, true);
				typeof(CakeRaceMode).GetProperty("RaceTimeLeft").SetValue(mode, 0.01f);
				yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.CakeRaceCompleted, PreviewTimeoutFrames * 6);
				if (levelManager == null || levelManager.gameState != LevelManager.GameState.CakeRaceCompleted)
				{
					Fail(id, "time-out", "the cake race did not complete");
					yield break;
				}
				Stage(id, "end-screen");
				yield return WaitFor(() => FindAnyObjectByType<CakeRaceComplete>() != null, PreviewTimeoutFrames);
				ScreenshotCapture.RestartParticles();
				yield return Settle(settleFrames);
				yield return Capture(id);
			}
			finally
			{
				ResetCakeRaceMode();
			}
		}

		private enum CakeRaceShot
		{
			EndScreen,
			Meters,
			Timer,
			TimesUp,
		}

		private static void ResetCakeRaceMode()
		{
			LevelManager.GameModeIndex = 0;
			CakeRaceMode.OpponentReplay = null;
		}

		// The level's first cake race track, whatever track the last race left
		// selected. Its tutorial book reads the track as it wakes, before the
		// game mode would pick one.
		private static void PinCakeRaceTrack(string level)
		{
			CakeRace.CakeRaceInfo? info;
			if (WPFMonoBehaviour.gameData.m_cakeRaceData.GetInfo(level, 0, out info) && info.HasValue)
			{
				CakeRaceMode.CurrentCakeRaceInfo = info.Value;
			}
		}

		// Builds the level's one-star blueprint onto a cake race's grid part by
		// part. The auto-build cannot: it takes each part from the construction
		// UI, which in a cake race holds only the track's own parts, and on R-1
		// it throws every frame at the first part the track lacks and never
		// finishes. Every part built in a cake race reads the king's favorite,
		// which a forced cake race never fetches, so a missing one becomes the Pig.
		private bool BuildCakeRaceBlueprint(string id, LevelManager levelManager)
		{
			if (levelManager.OneStarContraption == null)
			{
				Fail(id, "build", "the level has no one-star blueprint");
				return false;
			}
			// A forced cake race does not run the menu flow that spawns the
			// favourite-part singleton.
			if (!Singleton<CakeRaceKingsFavorite>.IsInstantiated())
			{
				new GameObject("CakeRaceKingsFavorite").AddComponent<CakeRaceKingsFavorite>();
			}
			if (ScreenshotCapture.KingsFavoritePart() == null)
			{
				GameObject favoritePart = WPFMonoBehaviour.gameData.GetPart(BasePart.PartType.Pig);
				BasePart favoriteComponent = favoritePart != null ? favoritePart.GetComponentInChildren<BasePart>(true) : null;
				if (favoriteComponent != null)
				{
					ScreenshotCapture.SetKingsFavorite(favoriteComponent);
				}
			}
			foreach (ContraptionDataset.ContraptionDatasetUnit unit in WPFPrefs.LoadContraptionDataset(levelManager.OneStarContraption).ContraptionDatasetList)
			{
				GameObject prefab = WPFMonoBehaviour.gameData.GetPart((BasePart.PartType)unit.partType);
				if (prefab == null)
				{
					Debug.LogError("[capture] no prefab for part " + unit.partType);
					continue;
				}
				levelManager.BuildPart(unit, prefab.GetComponent<BasePart>());
				levelManager.ContraptionProto.RefreshNeighbours(unit.x, unit.y);
			}
			return true;
		}

		private static BasePart KingsFavoritePart()
		{
			CakeRaceKingsFavorite favorite = Singleton<CakeRaceKingsFavorite>.Instance;
			return favorite != null ? favorite.CurrentFavorite : null;
		}

		private static void SetKingsFavorite(BasePart part)
		{
			CakeRaceKingsFavorite favorite = Singleton<CakeRaceKingsFavorite>.Instance;
			if (favorite != null)
			{
				typeof(CakeRaceKingsFavorite).GetField("<CurrentFavorite>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(favorite, part);
			}
		}

		// A race level's results screen, where ResultTime is drawn: the game only
		// fills it in when the level manager is a race level, and a cake race sets
		// m_raceLevel false, so this starts R-1 as a race and completes it.
		private IEnumerator RaceResult(string id)
		{
			Stage(id, "load");
			yield return Load(() => Singleton<GameManager>.Instance.LoadRaceLevel("R-1"), () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
			ScreenshotCapture.RemoveDailyLootCrates();
			yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, PreviewTimeoutFrames);
			LevelManager levelManager = WPFMonoBehaviour.levelManager;
			if (levelManager == null || !levelManager.IsRaceLevel)
			{
				Fail(id, "build", "R-1 did not load as a race level");
				yield break;
			}
			Stage(id, "auto-build");
			UnityEngine.Random.InitState(Seed);
			if (levelManager.OneStarContraption != null)
			{
				levelManager.SetGameState(LevelManager.GameState.AutoBuilding);
				yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.Building, AutoBuildTimeoutFrames);
			}
			Stage(id, "run");
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			EventManager.Send(new UIEvent(UIEvent.Type.Play));
			yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.Running, PreviewTimeoutFrames);
			if (levelManager == null || levelManager.gameState != LevelManager.GameState.Running)
			{
				Fail(id, "run", "the race did not start");
				yield break;
			}
			Stage(id, "complete");
			levelManager.SetGameState(LevelManager.GameState.Completed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames * 3);
			yield return Capture(id);
		}

		// The Free of Dosh banner on the part listing, whose 15 labels are static;
		// the customization screen opens the listing the same way.
		private IEnumerator FoDBanner(string id)
		{
			yield return LoadMainMenu();
			Stage(id, "open");
			PartListing listing = PartListing.Create();
			try
			{
				listing.Open(null);
				UnityEngine.Random.InitState(Seed);
				ScreenshotCapture.RestartParticles();
				yield return Settle(ScreenFrames);
				yield return Capture(id);
			}
			finally
			{
				Stage(id, "close");
				listing.Close();
			}
			yield return Settle(2);
		}

		// The workshop's machine buttons. A fresh profile meets the workshop
		// introduction over the machine first (the workshop target captures it),
		// so the introduction is taken down here and the machine's own buttons
		// show.
		private IEnumerator WorkshopMachine(string id, bool completeCollection = false)
		{
			Stage(id, "load");
			yield return Load(() => Singleton<GameManager>.Instance.LoadWorkshop(false), () => SceneIs("Workshop") && !Loader.isLoadingLevel);
			Stage(id, "intro");
			yield return Settle(10);
			WorkshopIntro intro = FindAnyObjectByType<WorkshopIntro>(FindObjectsInactive.Include);
			if (intro != null)
			{
				intro.gameObject.SetActive(false);
			}
			// The machine's own intro animation runs after the dialog is gone and
			// keeps its buttons locked until it ends.
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames * 5);
			if (completeCollection)
			{
				foreach (BasePart.PartTier tier in new[] { BasePart.PartTier.Common, BasePart.PartTier.Rare, BasePart.PartTier.Epic })
				{
					foreach (BasePart part in CustomizationManager.GetAllTierParts(tier, CustomizationManager.PartFlags.Craftable))
					{
						GameProgress.SetBool(ProgressKeys.CustomPartUnlocked(part.name), true, GameProgress.Location.Local);
					}
				}
				CustomizationsFullCheck check = FindAnyObjectByType<CustomizationsFullCheck>();
				if (check == null)
				{
					Fail(id, "collection", "the Workshop has no customization completion display");
					yield break;
				}
				check.Check();
				yield return Settle(2);
			}
			yield return Capture(id);
		}

		// The cake race HUD: a race level started as a cake race, with an opponent
		// name above the static atlas (U+0141), so the capture shows the font's
		// dynamic fallback, the countdown and both scores. The opponent replay
		// collects no cakes, so its meter stays at zero. The race runs R-1's
		// blueprint on the track CakeRaceEnd uses (see BuildCakeRaceBlueprint).
		private IEnumerator CakeRaceHud(string id, string opponentName)
		{
			bool favoriteSet = false;
			BasePart previousFavorite = null;
			string contraptionPath = null;
			byte[] previousContraption = null;
			try
			{
				Stage(id, "load");
				yield return Load(() =>
				{
					CakeRaceMode.OpponentReplay = new CakeRace.CakeRaceReplay("capture", opponentName, 42, false, new Dictionary<int, int>());
					LevelManager.GameModeIndex = 1;
					ScreenshotCapture.PinCakeRaceTrack("R-1");
					Singleton<GameManager>.Instance.LoadRaceLevel("R-1");
				}, () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
				ScreenshotCapture.RemoveDailyLootCrates();
				yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, PreviewTimeoutFrames);
				LevelManager levelManager = WPFMonoBehaviour.levelManager;
				if (levelManager == null || levelManager.gameState != LevelManager.GameState.Building || !(levelManager.CurrentGameMode is CakeRaceMode))
				{
					Fail(id, "build", "R-1 did not load as a cake race");
					yield break;
				}
				Stage(id, "build");
				UnityEngine.Random.InitState(Seed);
				// Later targets (the cake race preview, the king's favorite) must
				// not see the favorite this one sets.
				previousFavorite = ScreenshotCapture.KingsFavoritePart();
				favoriteSet = true;
				if (!BuildCakeRaceBlueprint(id, levelManager))
				{
					yield break;
				}
				yield return WaitFor(() => levelManager == null || (levelManager.gameState == LevelManager.GameState.Building && levelManager.ContraptionProto != null && levelManager.ContraptionProto.FindPig() != null), PreviewTimeoutFrames);
				if (levelManager == null || levelManager.ContraptionProto == null || levelManager.ContraptionProto.FindPig() == null)
				{
					Fail(id, "build", "the race contraption has no Pig");
					yield break;
				}
				Stage(id, "run");
				// Starting the race saves the contraption to the track's slot, and
				// the next cake race on R-1 (the preview, the end screen) would
				// build it before its own shot.
				contraptionPath = Path.Combine(WPFPrefs.PersistentDataPath, "contraptions", WPFPrefs.ContraptionFileName(levelManager.CurrentGameMode.GetCurrentContraptionName()));
				previousContraption = File.Exists(contraptionPath) ? File.ReadAllBytes(contraptionPath) : null;
				UnityEngine.Random.InitState(Seed);
				ScreenshotCapture.RestartParticles();
				EventManager.Send(new UIEvent(UIEvent.Type.Play));
				yield return WaitFor(() => levelManager == null || levelManager.gameState == LevelManager.GameState.Running, PreviewTimeoutFrames);
				if (levelManager == null || levelManager.gameState != LevelManager.GameState.Running)
				{
					Fail(id, "run", "the cake race did not start");
					yield break;
				}
				ScreenshotCapture.RestartParticles();
				yield return Settle(ScreenFrames);
				yield return Capture(id);
			}
			finally
			{
				if (contraptionPath != null)
				{
					if (previousContraption != null)
					{
						File.WriteAllBytes(contraptionPath, previousContraption);
					}
					else if (File.Exists(contraptionPath))
					{
						File.Delete(contraptionPath);
					}
				}
				if (favoriteSet)
				{
					ScreenshotCapture.SetKingsFavorite(previousFavorite);
				}
				ResetCakeRaceMode();
			}
			Stage(id, "close");
			yield return LoadMainMenu();
		}

		// The skull or statue popup, which a hidden collectable opens over the
		// level that hides it. The level is found by its scene name and the
		// collectable is collected directly, as touching it would, so the popup
		// shows its own count and animation.
		private IEnumerator SecretPopup(string id, string sceneName, bool statue)
		{
			Stage(id, "load");
			Action load = null;
			for (int i = 0; i < LevelRegistry.MainEpisodes.Count && load == null; i++)
			{
				EpisodeDefinition episode = LevelRegistry.MainEpisodes[i];
				IReadOnlyList<LevelDefinition> levels = LevelRegistry.LevelsOf(episode);
				for (int j = 0; j < levels.Count; j++)
				{
					if (levels[j].SceneName() != sceneName)
					{
						continue;
					}
					string episodeName = episode.SceneName();
					int index = j;
					load = () => Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel(episodeName, index);
					break;
				}
			}
			if (load == null)
			{
				Fail(id, "load", "no episode level has the scene " + sceneName);
				yield break;
			}
			yield return Load(load, () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
			yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, PreviewTimeoutFrames);
			Stage(id, "collect");
			bool found;
			if (statue)
			{
				SecretStatue secret = FindAnyObjectByType<SecretStatue>(FindObjectsInactive.Include);
				found = secret != null;
				if (found)
				{
					secret.OnCollected();
				}
			}
			else
			{
				SecretPlace secret = FindAnyObjectByType<SecretPlace>(FindObjectsInactive.Include);
				found = secret != null;
				if (found)
				{
					secret.OnCollected();
				}
			}
			if (!found)
			{
				Fail(id, "collect", "the level has no " + (statue ? "SecretStatue" : "SecretPlace"));
				yield break;
			}
			// The popup appears half a second later and fades in over about a
			// second; halfway is its readable point.
			yield return Settle(ScreenFrames / 2);
			yield return Capture(id);
		}

		// The Road Hogs parts unlock dialog, which a locked part tier in the part
		// selector opens; the cost label is set the way the selector sets it.
		private IEnumerator RoadHogsParts(string id)
		{
			yield return LoadMainMenu();
			Stage(id, "open");
			UnlockRoadHogsParts dialog = Instantiate(WPFMonoBehaviour.gameData.m_unlockPartTierDialog).GetComponent<UnlockRoadHogsParts>();
			try
			{
				dialog.transform.position = Singleton<GuiManager>.Instance.FindCamera().transform.position + Vector3.forward * 10f;
				dialog.Cost = "[snout] 250";
				dialog.Open();
				UnityEngine.Random.InitState(Seed);
				ScreenshotCapture.RestartParticles();
				yield return Settle(ScreenFrames);
				yield return Capture(id);
			}
			finally
			{
				Stage(id, "close");
				dialog.Close();
				Destroy(dialog.gameObject);
			}
			yield return Settle(2);
		}

		// A locked button's dialog, opened by activating the button as a tap
		// does: its callback sets what the dialog shows (price, level, icons)
		// before opening it. The first such button by hierarchy path.
		private IEnumerator LockedButton(string id, string scene, Action load, Func<Button, bool> pick)
		{
			Stage(id, "load");
			yield return Load(load, () => SceneIs(scene) && !Loader.isLoadingLevel);
			Stage(id, "open");
			yield return Settle(2);
			Button found = null;
			foreach (Button button in FindObjectsByType<Button>())
			{
				if (button.MethodToCall != null && pick(button) && (found == null || string.CompareOrdinal(ScreenshotCapture.PathOf(button.transform), ScreenshotCapture.PathOf(found.transform)) < 0))
				{
					found = button;
				}
			}
			if (found == null)
			{
				Fail(id, "open", "no such locked button in " + scene);
				yield break;
			}
			found.Activate();
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames);
			yield return Capture(id);
		}

		// Whether a button opens a dialog of the type that the filter takes.
		private static bool Opens<T>(Button button, Func<T, bool> filter) where T : TextDialog
		{
			bool opens = (button.Action is TextDialogAction textAction && textAction.CurrentKind == TextDialogAction.Kind.Open) ||
				(button.Action is SpecialSandboxUnlockDialogAction specialAction && specialAction.CurrentKind == SpecialSandboxUnlockDialogAction.Kind.Open);
			T dialog = opens ? button.Action.Target as T : null;
			return dialog != null && filter(dialog);
		}

		// The workshop's offer to buy missing scrap, set up as WorkshopMenu sets
		// it up.
		private static void GetMoreScrap()
		{
			GameObject dialogObject = Instantiate(Singleton<GameManager>.Instance.gameData.m_getMoreScrapDialog);
			dialogObject.transform.position = new Vector3(0f, 0f, -15f);
			GetMoreScrapDialog dialog = dialogObject.GetComponent<GetMoreScrapDialog>();
			dialog.SetScrapAmount(120, BasePart.PartTier.Rare);
			dialog.ConfirmButtonText = "[snout] 360";
			dialog.ShowConfirmEnabled = () => true;
			dialog.Close();
			dialog.Open();
		}

		// A page of the shop, opened the way the main menu's shop button opens it,
		// then optionally a dialog the shop itself opens. The page is closed again
		// so the next target starts from the main menu alone (the shop lives on a
		// persistent object).
		private IEnumerator ShopPage(string id, string page, Action<Shop> open)
		{
			yield return LoadMainMenu();
			Stage(id, "open");
			Shop shop = Singleton<ShopManager>.Instance.GetShop();
			try
			{
				FindAnyObjectByType<MainMenu>().OpenShop();
				if (page != null)
				{
					shop.Open(null, page);
				}
				if (open != null)
				{
					open(shop);
				}
				UnityEngine.Random.InitState(Seed);
				ScreenshotCapture.RestartParticles();
				yield return Settle(ScreenFrames);
				yield return Capture(id);
			}
			finally
			{
				Stage(id, "close");
				if (shop != null && shop.gameObject.activeSelf)
				{
					shop.Close();
				}
			}
			yield return Settle(2);
		}

		// The shop and crate slots use this dialog. Pressing its crate reveals the
		// LootReward rows through the same animation callbacks as in the game.
		private IEnumerator LootCrateOpening(string id, LootCrateType crateType, bool lift = true, bool reveal = false)
		{
			// The dialog is drawn by the level's HUD camera in the game; on the
			// main menu camera it sits too high and the reward labels fall off the
			// bottom of the screen. Load the first episode level and leave it in
			// the building state, where the game opens a crate.
			yield return Load(() => Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel(LevelRegistry.MainEpisodes[0].SceneName(), 0), () => SceneIs("LevelStub") && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null);
			ScreenshotCapture.RemoveDailyLootCrates();
			yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, PreviewTimeoutFrames);
			if (WPFMonoBehaviour.levelManager == null || WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.Building)
			{
				Fail(id, "load", "the level did not reach the building state");
				yield break;
			}
			Stage(id, "open");
			// The crate's rewards are drawn from the global random state, so seed
			// before it is spawned (opening it awards progress, which is why this
			// target runs in its own capture run).
			UnityEngine.Random.InitState(Seed);
			// The spawner already places the dialog 2.5 units in front of the HUD
			// camera, which is where the game shows it.
			LootCrateOpenDialog dialog = LootCrate.SpawnLootCrateOpeningDialog(crateType, 1, WPFMonoBehaviour.hudCamera, null, new LootCrate.AnalyticData("capture", "0", LootCrate.AdWatched.NotApplicaple));
			// The reward column sits below the crate; lift the dialog so both
			// reward labels are inside the viewport and the pixel comparison sees
			// the whole text.
			if (dialog == null)
			{
				Fail(id, "open", "no loot crate dialog");
				yield break;
			}
			try
			{
				if (lift && WPFMonoBehaviour.hudCamera != null)
				{
					dialog.transform.position += Vector3.up * (WPFMonoBehaviour.hudCamera.orthographicSize * 0.12f);
				}
				ScreenshotCapture.RestartParticles();
				yield return Settle(ScreenFrames);
				if (reveal)
				{
					Stage(id, "reveal");
					LootCrateButton button = dialog.GetComponentInChildren<LootCrateButton>();
					const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
					var canBeHit = typeof(LootCrateButton).GetField("canBeHit", flags);
					var opened = typeof(LootCrateOpenDialog).GetField("crateOpened", flags);
					yield return WaitFor(() => (bool)canBeHit.GetValue(button), PreviewTimeoutFrames);
					Collider collider = button.GetComponent<Collider>();
					for (int press = 0; press < 12 && collider.enabled; press++)
					{
						button.SendInput(new InputEvent(InputEvent.EventType.Press, button.transform.position));
						yield return Settle(ScreenFrames);
					}
					yield return WaitFor(() => (bool)opened.GetValue(dialog), PreviewTimeoutFrames);
					if (!(bool)opened.GetValue(dialog)) Fail(id, "reveal", "the crate did not open");
					else yield return Capture(id);
				}
				else yield return Capture(id);
			}
			finally
			{
				Stage(id, "close");
				if (dialog != null)
				{
					try
					{
						dialog.Close();
					}
					finally
					{
						Destroy(dialog.gameObject);
					}
				}
			}
			yield return Settle(2);
		}

		// The daily challenge dialog, which the main menu's button opens.
		private IEnumerator DailyChallenge(string id)
		{
			yield return LoadMainMenu();
			Stage(id, "open");
			DailyChallengeDialog dialog = DailyChallengeDialog.Create();
			try
			{
				dialog.Open();
				// The countdown is a live timer; give it a fixed 1h 30m so two runs show
				// the same text (the dialog notices the changed minute and refreshes).
				yield return Settle(30);
				Singleton<TimeManager>.Instance.RemoveTimer(ProgressTimerIds.DailyChallenge);
				Singleton<TimeManager>.Instance.CreateTimer(ProgressTimerIds.DailyChallenge, Singleton<TimeManager>.Instance.CurrentTime.AddSeconds(5430), null);
				yield return Settle(10);
				UnityEngine.Random.InitState(Seed);
				ScreenshotCapture.RestartParticles();
				yield return Settle(ScreenFrames);
				yield return Capture(id);
			}
			finally
			{
				Stage(id, "close");
				dialog.Close();
			}
			yield return Settle(2);
		}

		// The cake race menu itself, after its loading lock (CakeRaceLock) has
		// gone: the lock is animated in while the menu's data loads, at a
		// different moment in every run, and covers the crate slots.
		private IEnumerator CakeRaceScreen(string id)
		{
			Stage(id, "load");
			yield return LoadCakeRaceMenu();
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames);
			yield return Capture(id);
		}

		// The King's Favourite popup the cake race menu's bubble opens: its
		// description carries the {0} bonus placeholder and a localized
		// multiplier, which the shop conversion moved to TextMeshPro.
		private IEnumerator KingsFavorite(string id)
		{
			Stage(id, "load");
			yield return LoadCakeRaceMenu();
			if (!Singleton<CakeRaceKingsFavorite>.IsInstantiated())
			{
				Fail(id, "favorite", "the cake race favorite singleton is not available");
				yield break;
			}
			CakeRaceKingsFavorite favorite = Singleton<CakeRaceKingsFavorite>.Instance;
			if (favorite.CurrentFavorite == null)
			{
				// Offline the seed fetch never fills it; a fixed regular part keeps
				// the capture deterministic.
				List<BasePart> parts = CustomizationManager.GetAllTierParts(BasePart.PartTier.Regular, CustomizationManager.PartFlags.None);
				if (parts.Count == 0)
				{
					Fail(id, "favorite", "no regular part for the king's favorite");
					yield break;
				}
				typeof(CakeRaceKingsFavorite).GetProperty("CurrentFavorite").SetValue(favorite, parts[0]);
			}
			KingsFavoriteBubble bubble = FindAnyObjectByType<KingsFavoriteBubble>(FindObjectsInactive.Include);
			if (bubble == null)
			{
				Fail(id, "favorite", "the cake race menu has no king's favorite bubble");
				yield break;
			}
			Stage(id, "open");
			try
			{
				bubble.OpenDialog();
				UnityEngine.Random.InitState(Seed);
				ScreenshotCapture.RestartParticles();
				yield return Settle(ScreenFrames * 2);
				yield return Capture(id);
			}
			finally
			{
				Stage(id, "close");
				foreach (KingsFavoriteDialog dialog in FindObjectsByType<KingsFavoriteDialog>(FindObjectsInactive.Include, FindObjectsSortMode.None))
				{
					dialog.Close();
					Destroy(dialog.gameObject);
				}
			}
			yield return Settle(2);
		}

		// The cake race menu without its loading lock: the lock overlay dims the
		// screen and can still be up when the weekly data fetch is slow (it was on
		// half the runs at ScreenFrames).
		private IEnumerator CakeRaceMenuScreen(string id)
		{
			// The weekly panel's win count is a local save key; a fixed value keeps
			// the progress text the same between the before and after runs.
			GameProgress.SetInt(ProgressKeys.CakeRaceTotalWins, 7, GameProgress.Location.Local);
			CakeRaceMenu.WinCount = 7;
			yield return LoadCakeRaceMenu();
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames * 8);
			yield return Capture(id);
		}

		private IEnumerator CakeRaceLeaderboard(string id, bool cups)
		{
			GameProgress.SetInt(ProgressKeys.CakeRaceTotalWins, 7, GameProgress.Location.Local);
			CakeRaceMenu.WinCount = 7;
			yield return LoadCakeRaceMenu();
			CakeRaceMenu menu = FindAnyObjectByType<CakeRaceMenu>(FindObjectsInactive.Include);
			if (menu == null)
			{
				Fail(id, "menu", "no cake race menu");
				yield break;
			}
			Stage(id, "open");
			menu.OpenLeaderboardDialog();
			yield return WaitFor(() => FindObjectsByType<LeaderboardEntry>(FindObjectsInactive.Include).Length > 5, LoadTimeoutFrames);
			LeaderboardDialog dialog = FindAnyObjectByType<LeaderboardDialog>();
			// Fill every row through the dialog's own entry data path, so the rows
			// do not depend on the offline PlayFab data (whose guest names and
			// ranks change between runs).
			List<LeaderboardEntry> entries = new List<LeaderboardEntry>(FindObjectsByType<LeaderboardEntry>(FindObjectsInactive.Include));
			entries.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
			for (int i = 0; i < entries.Count; i++)
			{
				int rank = (i < entries.Count - 1) ? i + 1 : 122;
				entries[i].SetInfo("rs-capture-" + i, "Player " + (i + 1), 2000000 - i * 7531, rank);
				entries[i].SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), rank), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), rank));
			}
			if (cups)
			{
				// The cup page is a separate view of the same dialog; the six cup
				// panels only become active when it is shown.
				Type viewType = typeof(LeaderboardDialog).GetNestedType("LeaderboardView", System.Reflection.BindingFlags.NonPublic);
				object cupView = viewType == null ? null : Enum.Parse(viewType, "CupInfo");
				System.Reflection.MethodInfo changeView = typeof(LeaderboardDialog).GetMethod("ChangeView", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
				if (cupView == null || changeView == null)
				{
					Fail(id, "open", "the leaderboard has no cup view");
					yield break;
				}
				System.Reflection.MethodInfo cupTitle = typeof(LeaderboardDialog).GetMethod("GetCakeRaceCupsTitle", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
				changeView.Invoke(dialog, new object[] { cupView, cupTitle == null ? string.Empty : (string)cupTitle.Invoke(dialog, null) });
			}
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames * 8);
			yield return Capture(id);
		}

		// The season settlement dialog. A settlement the game already shows is kept
		// as it is, so the shot carries the save's season, rank and reward; without
		// one (the fresh save every automated capture run starts from) a fixture
		// shows fixed data: the menu's own popup prefab at the position the menu
		// uses when the season closes.
		private IEnumerator CakeRaceSeasonEnd(string id)
		{
			Stage(id, "load");
			yield return LoadCakeRaceMenu(allowPendingSeasonReward: true);
			CakeRaceMenu menu = FindAnyObjectByType<CakeRaceMenu>();
			Stage(id, "open");
			GameObject captureDialog = null;
			try
			{
				// An existing settlement already owns the screen and is captured as
				// it is. The fixture is only for a menu without one, such as the
				// fresh save an automated capture run starts from.
				if (menu == null || menu.ActiveSeasonEndDialog == null)
				{
					GameObject popup = menu == null ? null : (GameObject)typeof(CakeRaceMenu).GetField("seasonEndDialogPopup", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(menu);
					if (popup == null)
					{
						Fail(id, "open", "no season end popup on the cake race menu");
						yield break;
					}
					captureDialog = Instantiate(popup, Vector3.zero, Quaternion.identity);
					captureDialog.transform.position += Vector3.back * 20f;
					LeaderboardSeasonEndDialog dialog = captureDialog.GetComponent<LeaderboardSeasonEndDialog>();
					dialog.SetSeason(42);
					dialog.SetCrateRankAndReward(LootCrateType.Wood, 3, 100);
					dialog.Open();
				}
				UnityEngine.Random.InitState(Seed);
				ScreenshotCapture.RestartParticles();
				yield return Settle(ScreenFrames * 4);
				yield return Capture(id);
			}
			finally
			{
				if (captureDialog != null)
				{
					Destroy(captureDialog);
				}
			}
		}

		// The "cake race locked" dialog the main menu shows when the player is
		// under the required level.
		private IEnumerator CakeRaceLockedPopup(string id)
		{
			yield return LoadCakeRaceMenu();
			GameObject popup = WPFMonoBehaviour.gameData.m_cakeRaceLockedPopup;
			if (popup == null)
			{
				Fail(id, "menu", "no cake race locked popup in GameData");
				yield break;
			}
			Stage(id, "open");
			GameObject go = Instantiate(popup, Vector3.zero, Quaternion.identity);
			go.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * 5f;
			CakeRaceLockedDialog dialog = go.GetComponent<CakeRaceLockedDialog>();
			dialog.SetLevelRequirement(20);
			dialog.Open();
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames * 4);
			yield return Capture(id);
		}

		// The "cake race unlocked" dialog, opened after a race unlocks it.
		private IEnumerator CakeRaceUnlockedPopup(string id)
		{
			yield return LoadCakeRaceMenu();
			GameObject popup = WPFMonoBehaviour.gameData.m_cakeRaceUnlockedPopup;
			if (popup == null)
			{
				Fail(id, "menu", "no cake race unlocked popup in GameData");
				yield break;
			}
			Stage(id, "open");
			GameObject go = Instantiate(popup, Vector3.zero, Quaternion.identity);
			go.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * 5f;
			go.GetComponent<CakeRaceUnlockedDialog>().Open();
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames * 4);
			yield return Capture(id);
		}

		// Waits, bounded, until the menu's loading lock is gone.
		// A dialog that the cake race menu's crate slots open: the unlock dialog,
		// or the one it shows when every slot is full.
		private IEnumerator CakeRaceDialog(string id, Action<LootCrateSlots> open)
		{
			yield return LoadCakeRaceMenu();
			Stage(id, "open");
			try
			{
				open(FindAnyObjectByType<LootCrateSlots>());
				UnityEngine.Random.InitState(Seed);
				ScreenshotCapture.RestartParticles();
				yield return Settle(ScreenFrames);
				yield return Capture(id);
			}
			finally
			{
				Stage(id, "close");
				foreach (UnlockLootCrateSlotDialog dialog in FindObjectsByType<UnlockLootCrateSlotDialog>(FindObjectsInactive.Include, FindObjectsSortMode.None))
				{
					dialog.Close();
				}
			}
			yield return Settle(2);
		}

		// The main menu, then a call that opens something on it.
		private IEnumerator MainMenuCall(string id, Action<MainMenu> open)
		{
			yield return LoadMainMenu(holdContraption: true);
			Stage(id, "open");
			open(FindAnyObjectByType<MainMenu>());
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(MenuFrames);
			yield return Capture(id);
		}

		// Sets a world-space label.
		private static void SetText(GameObject owner, string text)
		{
			owner.GetComponent<TMPro.TMP_Text>().text = text;
		}

		private static void SetSortingOrder(GameObject root, int order)
		{
			foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
			{
				renderer.sortingOrder = order;
			}
		}

		private static string PathOf(Transform transform)
		{
			string path = transform.name;
			while (transform.parent != null)
			{
				transform = transform.parent;
				path = transform.name + "/" + path;
			}
			return path;
		}

		private static string SiblingPath(Transform transform)
		{
			string index = transform.GetSiblingIndex().ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
			return transform.parent == null ? index : SiblingPath(transform.parent) + "/" + index;
		}

		private static bool TryTextBounds(Renderer renderer, out Bounds bounds)
		{
			bounds = default;
			if (!renderer.enabled || renderer.GetComponent<TMPro.TMP_Text>() == null)
			{
				return false;
			}
			bounds = renderer.bounds;
			foreach (TMPro.TMP_SubMesh subMesh in renderer.GetComponentsInChildren<TMPro.TMP_SubMesh>())
			{
				// Its own sprites and fallback glyphs, not a shadow's below it.
				if (subMesh.textComponent != null && subMesh.textComponent.gameObject == renderer.gameObject)
				{
					bounds.Encapsulate(subMesh.renderer.bounds);
				}
			}
			return true;
		}

		// Where each text is on the screen (tools/screenshots/text_pairs.py cuts
		// them out), in image pixels from the top left: the bounds of its renderers, including sprites and fallback glyphs,
		// seen through the camera that draws
		// its layer.
		private void RecordTextSamples(string id)
		{
			foreach (Renderer renderer in FindObjectsByType<Renderer>())
			{
				string path = ScreenshotCapture.PathOf(renderer.transform);
				if (!TryTextBounds(renderer, out Bounds bounds))
				{
					continue;
				}
				Camera camera = ScreenshotCapture.CameraForLayer(renderer.gameObject.layer);
				if (camera == null)
				{
					continue;
				}
				Vector3 min = camera.WorldToScreenPoint(bounds.min);
				Vector3 max = camera.WorldToScreenPoint(bounds.max);
				m_textSamples.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{{\"capture\":\"{0}\",\"path\":\"{1}\",\"x\":{2:0.#},\"y\":{3:0.#},\"width\":{4:0.#},\"height\":{5:0.#}}}",
					ScreenshotCapture.Json(id), ScreenshotCapture.Json(path), Mathf.Min(min.x, max.x), UnityEngine.Screen.height - Mathf.Max(min.y, max.y), Mathf.Abs(max.x - min.x), Mathf.Abs(max.y - min.y)));
			}
		}

		private static Camera CameraForLayer(int layer)
		{
			Camera found = null;
			foreach (Camera camera in Camera.allCameras)
			{
				if (camera.targetTexture == null && (camera.cullingMask & (1 << layer)) != 0 && (found == null || camera.depth > found.depth))
				{
					found = camera;
				}
			}
			return found;
		}

		// The night selector is the fourth episode card; the default page shows
		// the first three, so move the selector to the card before capturing.
		private IEnumerator EpisodeNight(string id)
		{
			Stage(id, "load");
			yield return Load(() => Singleton<GameManager>.Instance.LoadEpisodeSelection(false), () => SceneIs("EpisodeSelection") && !Loader.isLoadingLevel);
			CompactEpisodeSelector selector = FindAnyObjectByType<CompactEpisodeSelector>();
			if (selector == null)
			{
				Fail(id, "load", "no CompactEpisodeSelector");
				yield break;
			}
			selector.MoveToTargetIndex(3);
			Stage(id, "settle");
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames * 2);
			yield return Capture(id);
		}

		private IEnumerator EpisodeIndex(string id, int index)
		{
			Stage(id, "load");
			yield return Load(() => Singleton<GameManager>.Instance.LoadEpisodeSelection(false), () => SceneIs("EpisodeSelection") && !Loader.isLoadingLevel);
			CompactEpisodeSelector selector = FindAnyObjectByType<CompactEpisodeSelector>();
			if (selector == null)
			{
				Fail(id, "load", "no CompactEpisodeSelector");
				yield break;
			}
			selector.MoveToTargetIndex(index);
			Stage(id, "settle");
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames * 2);
			yield return Capture(id);
		}

		// The credits list at its top, for the realtime-pin verification and the
		// credits text cutover.
		private IEnumerator CreditsScreen(string id, int page = 0)
		{
			yield return LoadMainMenu(holdContraption: true);
			MainMenu menu = FindAnyObjectByType<MainMenu>();
			if (menu == null)
			{
				Fail(id, "credits", "no main menu");
				yield break;
			}
			Stage(id, "open");
			menu.OpenCredits();
			CreditsScroller scroller = FindAnyObjectByType<CreditsScroller>();
			if (scroller == null)
			{
				Fail(id, "credits", "no credits scroller");
				yield break;
			}
			// Start positions the list on its first active frame. The target entry
			// already seeds Random, and rewinding the pig and shadow needs no new seed.
			yield return null;
			scroller.m_disableScrolling = true;
			foreach (AnimationPlayback playback in scroller.transform.root.GetComponentsInChildren<AnimationPlayback>())
			{
				if (playback.IsPlaying)
				{
					playback.Rewind();
				}
			}
			ScreenshotCapture.RestartParticles();
			Camera camera = WPFMonoBehaviour.hudCamera;
			Stage(id, "framing");
			if (camera == null)
			{
				Fail(id, "framing", "no HUD camera");
				yield break;
			}
			float top = float.MinValue;
			foreach (Renderer renderer in scroller.GetComponentsInChildren<Renderer>())
			{
				if (TryTextBounds(renderer, out Bounds bounds))
				{
					top = Mathf.Max(top, bounds.max.y);
				}
			}
			if (top == float.MinValue)
			{
				Fail(id, "framing", "no active credit text renderer");
				yield break;
			}
			float pageOffset = page * camera.orthographicSize * 2f;
			scroller.transform.position += Vector3.up * (camera.transform.position.y + camera.orthographicSize - 1f - top + pageOffset);
			yield return Settle(MenuFrames);
			yield return Capture(id);
		}

		// Runs a target and puts back every sandbox's unlock state that it
		// changed, so the targets after it start from the same save.
		private static IEnumerator KeepSandboxUnlocks(IEnumerator target)
		{
			IReadOnlyList<LevelDefinition> levels = LevelRegistry.LevelsOf(LevelRegistry.Sandbox);
			var unlocked = new bool[levels.Count];
			for (int i = 0; i < levels.Count; i++)
			{
				unlocked[i] = GameProgress.GetSandboxUnlocked(levels[i].Identifier());
			}
			try
			{
				yield return target;
			}
			finally
			{
				for (int i = 0; i < levels.Count; i++)
				{
					if (GameProgress.GetSandboxUnlocked(levels[i].Identifier()) != unlocked[i])
					{
						GameProgress.SetSandboxUnlocked(levels[i].Identifier(), unlocked[i]);
					}
				}
			}
		}

		private IEnumerator MenuScreen(string id, string scene, Action load)
		{
			Stage(id, "load");
			yield return LoadScreen(scene, load, holdContraption: scene == "MainMenu");
			Stage(id, "settle");
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(scene == "MainMenu" ? MenuFrames : ScreenFrames);
			yield return Capture(id);
		}

		// Loads the main menu and lets it settle for a target that needs it as a
		// background. Unlike MenuScreen it writes no capture: calling MenuScreen
		// with "ui/main_menu" from a later target overwrote the ui/main_menu PNG
		// whenever both targets ran in one capture.
		private IEnumerator ShowMainMenu(string id)
		{
			Stage(id, "menu");
			yield return LoadMainMenu(holdContraption: true);
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames);
		}

		private IEnumerator SettledMenu(string id, string scene, Action load)
		{
			Stage(id, "load");
			yield return LoadScreen(scene, load);
			Stage(id, "settle");
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames + 120);
			yield return Capture(id);
		}

		private IEnumerator EpisodeSelectionMidToggle()
		{
			const string id = "hardcases/episode_selection_mid_toggle";
			if (!Selected(id))
			{
				yield break;
			}
			m_expected.Add(id);
			Stage(id, "load");
			yield return Load(() => Singleton<GameManager>.Instance.LoadEpisodeSelection(false), () => SceneIs("EpisodeSelection") && !Loader.isLoadingLevel);
			Stage(id, "settle");
			UnityEngine.Random.InitState(Seed);
			ScreenshotCapture.RestartParticles();
			yield return Settle(ScreenFrames);
			CompactEpisodeSelector selector = FindAnyObjectByType<CompactEpisodeSelector>();
			if (!selector)
			{
				Fail(id, "toggle", "no CompactEpisodeSelector");
				yield break;
			}
			selector.ReleaseRotation(false);
			yield return Settle(3);
			Stage(id, "mid");
			yield return Capture(id);
		}

		// The Mods page of the settings panel with a fixed sample state (ModsSection.CaptureSample).
		private IEnumerator ModsPage(string id, ModsSection.CaptureSample sample)
		{
			yield return ShowMainMenu(id);
			Stage(id, "open");
			ModsSection.UseCaptureSample(sample);
			try
			{
				DesktopSettingsPanel.OpenMods();
				yield return Settle(PanelFrames);
				yield return Capture(id);
			}
			finally
			{
				DesktopSettingsPanel.Close();
				ModsSection.UseCaptureSample(ModsSection.CaptureSample.None);
			}
			yield return Settle(2);
		}

		private IEnumerator SettingsPanel(string id)
		{
			yield return ShowMainMenu(id);
			Stage(id, "open");
			try
			{
				DesktopSettingsPanel.Open();
				yield return Settle(PanelFrames);
				yield return Capture(id);
			}
			finally
			{
				DesktopSettingsPanel.Close();
			}
			yield return Settle(2);
		}

		// In the game the player reaches a cutscene from its episode, whose bundle
		// is loaded by then; the comic pages that live in the bundles would be
		// drawn blank in a cutscene loaded on its own.
		private IEnumerator Cutscene(string id, string scene)
		{
			Stage(id, "bundles");
			List<string> bundleIds = new List<string>();
			foreach (EpisodeDefinition episode in LevelRegistry.MainEpisodes)
			{
				string bundleId = episode.DefaultBundle;
				if (Bundle.HasBundle(bundleId))
				{
					bundleIds.Add(bundleId);
					Bundle.LoadBundleAsync(bundleId, null);
				}
			}
			yield return WaitFor(() => bundleIds.TrueForAll(Bundle.IsBundleLoaded), LoadTimeoutFrames);
			yield return MenuScreen(id, scene, () => Singleton<Loader>.Instance.LoadLevel(scene, GameManager.GameState.Cutscene, false, true));
		}

		// The season-end dialog with a fixed season, rank and reward.
		private IEnumerator SeasonEndDialog()
		{
			yield return LoadCakeRaceMenu();
			var menu = FindAnyObjectByType<CakeRaceMenu>();
			var field = typeof(CakeRaceMenu).GetField("seasonEndDialogPopup", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
			GameObject prefab = (GameObject)field.GetValue(menu);
			GameObject dialog = Instantiate(prefab, Vector3.zero, Quaternion.identity);
			dialog.transform.position += Vector3.back * 20f;
			LeaderboardSeasonEndDialog end = dialog.GetComponent<LeaderboardSeasonEndDialog>();
			end.SetSeason(12);
			end.SetCrateRankAndReward(LootCrateType.Wood, 3, 100);
			UnityEngine.Random.InitState(Seed);
			yield return Settle(ScreenFrames);
			yield return Capture("batch3/season_end_dialog");
		}

		private IEnumerator LootWheelPrize(string id)
		{
			yield return ShowMainMenu(id);
			LootWheelPopup popup = UnityEngine.Object.FindAnyObjectByType<LootWheelPopup>(FindObjectsInactive.Include);
			LootWheel wheel = popup != null ? popup.GetComponentInChildren<LootWheel>(true) : null;
			if (wheel == null)
			{
				Fail(id, "open", "the main menu has no loot wheel");
				yield break;
			}
			UnityEngine.Random.InitState(Seed);
			try
			{
				try { popup.Open(); } catch (UnassignedReferenceException exception) { Log("warning: " + exception.Message); }
				yield return WaitFor(() => wheel.Initialized, LoadTimeoutFrames);
				var slotsField = typeof(LootWheel).GetField("wheelSlots", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
				var slots = (System.Array)slotsField.GetValue(wheel);
				object slot = slots.GetValue(0);
				var show = typeof(LootWheel).GetMethod("ShowRewardRoutine", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
				show.Invoke(wheel, new object[] { slot, 100, LootWheelRewards.RewardType.Scrap, null });
				yield return Settle(2);
				yield return Capture(id);
			}
			finally
			{
				popup.Close();
			}
			yield return Settle(2);
		}

		private IEnumerator LootWheelPanel(string id)
		{
			yield return ShowMainMenu(id);
			Stage(id, "open");
			LootWheelPopup popup = UnityEngine.Object.FindAnyObjectByType<LootWheelPopup>(FindObjectsInactive.Include);
			LootWheel wheel = popup != null ? popup.GetComponentInChildren<LootWheel>(true) : null;
			if (wheel == null)
			{
				Fail(id, "open", "the main menu has no loot wheel");
				yield break;
			}
			UnityEngine.Random.InitState(Seed);
			try
			{
				try
				{
					popup.Open();
				}
				catch (UnassignedReferenceException exception)
				{
					// Open() ends with a sound, CommonAudio.jokerLevelUnlocked, that
					// the game data leaves unassigned; the popup is open by then.
					Log("warning: " + exception.Message);
				}
				yield return WaitFor(() => wheel.Initialized, LoadTimeoutFrames);
				ScreenshotCapture.RestartParticles();
				yield return Settle(PanelFrames);
				yield return Capture(id);
			}
			finally
			{
				popup.Close();
			}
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
			if (levelManager.OneStarContraption != null)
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
					m_timedOut = true;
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
			RationalTime start = Time.timeAsRational;
			try
			{
				ScreenshotCapture.Freeze();
				load();
				yield return WaitFor(loaded, LoadTimeoutFrames);
				yield return Thaw(start);
			}
			finally
			{
				Time.captureDeltaTime = Step;
			}
			if (m_timedOut)
			{
				throw new InvalidOperationException("The requested scene or level did not finish loading");
			}
		}

		private static bool CakeRaceMenuReady(bool allowPendingSeasonReward)
		{
			CakeRaceMenu menu = FindAnyObjectByType<CakeRaceMenu>();
			if (menu == null || !menu.isActiveAndEnabled)
			{
				return false;
			}
			if (!menu.HasLockScreen)
			{
				throw new InvalidOperationException("Cake Race has no assigned lock screen or loading indicator");
			}
			if (!menu.HasInitializedLock)
			{
				return false;
			}
			// This target needs a clear menu. The season-end target may keep a
			// settlement that is already on screen, but a reward still waiting for
			// another popup or for input cannot finish under the freeze, so it must
			// fail rather than get the fixture laid over that popup. The loading and
			// lock checks below apply either way.
			if (menu.HasPendingSeasonReward && !(allowPendingSeasonReward && menu.ActiveSeasonEndDialog != null))
			{
				throw new InvalidOperationException("Cake Race is waiting for a season reward to be presented or dismissed");
			}
			if (menu.IsLoading)
			{
				return false;
			}
			if (menu.IsLocked)
			{
				throw new InvalidOperationException("Cake Race stayed locked after loading");
			}
			return true;
		}

		private IEnumerator LoadMainMenu(bool holdContraption = false)
		{
			return LoadScreen("MainMenu", () => Singleton<GameManager>.Instance.LoadMainMenu(false), holdContraption);
		}

		private IEnumerator LoadCakeRaceMenu(bool allowPendingSeasonReward = false)
		{
			return LoadScreen("CakeRaceMenu", () => Singleton<GameManager>.Instance.LoadCakeRaceMenu(false), allowPendingSeasonReward: allowPendingSeasonReward);
		}

		private IEnumerator LoadScreen(string scene, Action load, bool holdContraption = false, bool allowPendingSeasonReward = false)
		{
			bool Loaded() => SceneIs(scene) && !Loader.isLoadingLevel;
			if (scene != "MainMenu" && scene != "CakeRaceMenu")
			{
				yield return Load(load, Loaded);
				yield break;
			}

			// OceanFoamAnimation and the race clouds accumulate even the tiny load
			// step. Freeze both clocks until the scene and its content are ready.
			float timeScale = Time.timeScale;
			GameTime.CaptureRealtimeFrozen = true;
			Time.timeScale = 0f;
			try
			{
				load();
				yield return WaitFor(() => Loaded() && (scene == "MainMenu"
					? FindAnyObjectByType<MenuContraptionController>() != null
					: CakeRaceMenuReady(allowPendingSeasonReward)), LoadTimeoutFrames);
			}
			finally
			{
				Time.timeScale = timeScale;
				GameTime.CaptureRealtimeFrozen = false;
			}
			if (m_timedOut)
			{
				throw new InvalidOperationException(scene + " did not become ready");
			}
			if (holdContraption)
			{
				// PhysX contact order can move the decorative vehicle differently
				// enough to shift the camera that follows it. Settle the UI with
				// the vehicle at its spawn pose and restore simulation after the shot.
				Physics.simulationMode = SimulationMode.Script;
			}
			yield return null;
		}

		// Game time advances by one clock tick per frame, the least capture time
		// can (zero switches it off).
		private static void Freeze()
		{
			RationalTime.TicksPerSecond ticks = Time.timeAsRational.Ticks;
			// GameTime reads the float view, so keep it at the same one-tick
			// delta; assigning the rational view last leaves the delta exact.
			Time.captureDeltaTime = (float)((double)ticks.Denominator / ticks.Numerator);
			Time.captureDeltaTimeRational = new RationalTime(1, ticks);
		}

		// Brings game time to exactly one step past start, counted in whole clock
		// ticks: a float remainder converts to one tick more or less depending on
		// how many frames the load took, and that tick then stays in Time.time for
		// the rest of the run.
		private IEnumerator Thaw(RationalTime start)
		{
			Time.captureDeltaTime = Step;
			RationalTime step = Time.captureDeltaTimeRational;
			RationalTime now = Time.timeAsRational;
			if (!step.Ticks.Equals(now.Ticks) || !start.Ticks.Equals(now.Ticks))
			{
				throw new InvalidOperationException("The capture step and game time count different clock ticks");
			}
			long remaining = step.Count - (now.Count - start.Count);
			if (remaining <= 0)
			{
				throw new InvalidOperationException("Game time moved a whole step while it was held");
			}
			Time.captureDeltaTimeRational = new RationalTime(remaining, now.Ticks);
			yield return null;
			Time.captureDeltaTime = Step;
		}

		// Runs a target's coroutine, nested ones included, so that an exception
		// thrown by game code (an event handler, say) ends that target only.
		private IEnumerator Guard(IEnumerator routine, string id)
		{
			try
			{
				while (!m_targetFailed)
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
					yield return current is IEnumerator nested ? Guard(nested, id) : current;
				}
			}
			finally
			{
				try
				{
					(routine as IDisposable)?.Dispose();
				}
				catch (Exception exception)
				{
					// A failed child already recorded the stage that stopped the shot.
					Debug.LogException(exception);
					if (!m_targetFailed)
					{
						Fail(m_stageShot ?? id, m_stage, exception.GetType().Name + ": " + exception.Message);
					}
				}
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
			m_targetFailed = true;
			Log("failed " + shot + " at " + stage + ": " + reason);
			m_failures.Add(ScreenshotCapture.Failure(shot, stage, reason));
		}

		private static string Failure(string shot, string stage, string reason)
		{
			return string.Format("{{\"id\":\"{0}\",\"stage\":\"{1}\",\"reason\":\"{2}\"}}", ScreenshotCapture.Json(shot), ScreenshotCapture.Json(stage), ScreenshotCapture.Json(reason));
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
			if (m_timedOut && !m_targetFailed)
			{
				Fail(id, m_stage, "The target did not become ready before the capture timeout");
			}
			if (m_targetFailed)
			{
				yield break;
			}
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
			RecordTextSamples(id);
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
			List<(Renderer renderer, int order)> menuOrder = null;
			List<Renderer> nudgedTies = null;
			try
			{
				if (m_renderedScene == "MainMenu" || m_renderedScene == "CakeRaceMenu")
				{
					menuOrder = PinMenuRenderOrder();
				}
				else if (WPFMonoBehaviour.levelManager != null)
				{
					nudgedTies = PinLevelSortTies();
				}
				foreach (Camera camera in ScreenshotCapture.ScreenCameras())
				{
					camera.targetTexture = composite;
					camera.Render();
					camera.targetTexture = null;
				}
			}
			finally
			{
				if (menuOrder != null)
				{
					foreach ((Renderer renderer, int order) in menuOrder)
					{
						if (renderer != null)
						{
							renderer.sortingOrder = order;
						}
					}
				}
				if (nudgedTies != null)
				{
					foreach (Renderer renderer in nudgedTies)
					{
						if (renderer != null)
						{
							renderer.ResetBounds();
						}
					}
				}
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

		private static List<(Renderer renderer, int order)> PinMenuRenderOrder()
		{
			// The orthographic menu cameras see coplanar translucent meshes. Use
			// hierarchy order to break ties between draws such as layered text shadows.
			// TMP's hidden fallback meshes are absent from FindObjectsByType. Sort
			// them with the visible renderers so fallback glyphs stay above buttons.
			var fallbackRenderers = FindObjectsByType<TMPro.TextMeshPro>()
				.SelectMany(text => text.GetComponentsInChildren<TMPro.TMP_SubMesh>())
				.Select(mesh => mesh.renderer);
			var order = FindObjectsByType<Renderer>().Concat(fallbackRenderers).Distinct()
				.Where(renderer => renderer.enabled && renderer.sharedMaterial != null && renderer.sharedMaterial.renderQueue >= RenderQueueRange.transparent.lowerBound)
				.OrderBy(renderer => renderer.sortingOrder)
				.ThenBy(renderer => renderer.sharedMaterial.renderQueue)
				.ThenByDescending(renderer => renderer.bounds.center.z)
				.ThenBy(renderer => PathOf(renderer.transform), StringComparer.Ordinal)
				.ThenBy(renderer => SiblingPath(renderer.transform), StringComparer.Ordinal)
				.Select(renderer => (renderer, renderer.sortingOrder))
				.ToList();
			for (int i = 0; i < order.Count; i++)
			{
				order[i].renderer.sortingOrder = i;
			}
			return order;
		}

		// The most a tied renderer moves, in world units, and the smallest step
		// still above float rounding, relative to the sort distance.
		private const float MaxTieNudge = 1e-4f;

		private const float TieNudgeResolution = 1e-6f;

		// Decides the exact ties of a level's transparent sort in hierarchy order
		// and changes nothing else. The pipeline breaks such a tie by the
		// renderers' EntityId, which Unity 6.7 hands out from freed slots, so for
		// objects made at run time it depends on what the session allocated
		// before. A level's objects are all made at run time, so the game itself
		// draws its ties either way: in the dark levels' backgrounds the fills of
		// two layers at the same depth (BGLayerFurther's and BGLayerFarBottom's
		// in 6-22 and the dark sandbox) swap over 6 to 20 % of the frame.
		//
		// Ranking every renderer, as the menus do, would also reorder draws that
		// do not tie: one sorting order per renderer cannot keep the order of a
		// renderer whose materials sit in different queues (the light pool's
		// mesh, 3001 and 3002) against another one between them. So only the
		// sort distance of the tied renderers moves: their world bounds are
		// pulled towards the camera by a fraction of the gap to the next
		// distance in the same sorting layer, order and queue, the first in
		// hierarchy order the least, so it draws first, and put back after the
		// shot. A tie is equal sorting layer, order, queue and bounds centre
		// depth, which is the pipeline's sort distance while every camera is
		// orthographic and looks along +z, as the level cameras do; with any
		// other camera nothing is pinned. Not moved, and so left to the
		// pipeline among themselves: renderers whose materials use more than one
		// queue, skinned meshes, and text, whose bounds WorldTextLayout sets.
		private List<Renderer> PinLevelSortTies()
		{
			List<Renderer> nudged = new List<Renderer>();
			Camera[] cameras = Camera.allCameras;
			foreach (Camera camera in cameras)
			{
				if (!camera.orthographic || camera.transform.forward != Vector3.forward)
				{
					Log("sort ties not pinned: camera " + camera.name + " is not orthographic along +z");
					return nudged;
				}
			}
			var draws = new List<(string bucket, float depth, Renderer renderer, bool movable)>();
			foreach (Renderer renderer in FindObjectsByType<Renderer>())
			{
				if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
				{
					continue;
				}
				int camera = Array.FindIndex(cameras, c => (c.cullingMask & (1 << renderer.gameObject.layer)) != 0);
				if (camera < 0)
				{
					continue;
				}
				List<int> queues = renderer.sharedMaterials
					.Where(material => material != null && material.renderQueue >= RenderQueueRange.transparent.lowerBound && material.renderQueue <= RenderQueueRange.transparent.upperBound)
					.Select(material => material.renderQueue)
					.Distinct()
					.ToList();
				bool movable = queues.Count == 1
					&& renderer.sharedMaterials.All(material => material != null && material.renderQueue == queues[0])
					&& !(renderer is SkinnedMeshRenderer)
					&& renderer.GetComponent<TMPro.TMP_Text>() == null
					&& renderer.GetComponent<TMPro.TMP_SubMesh>() == null;
				float depth = renderer.bounds.center.z - cameras[camera].transform.position.z;
				foreach (int queue in queues)
				{
					string bucket = camera + "/" + SortingLayer.GetLayerValueFromID(renderer.sortingLayerID) + "/" + renderer.sortingOrder + "/" + queue;
					draws.Add((bucket, depth, renderer, movable));
				}
			}
			foreach (var bucket in draws.GroupBy(draw => draw.bucket))
			{
				List<float> depths = bucket.Select(draw => draw.depth).Distinct().OrderBy(depth => depth).ToList();
				foreach (var tie in bucket.GroupBy(draw => draw.depth).Where(group => group.Count() > 1))
				{
					List<Renderer> movers = tie.Where(draw => draw.movable).Select(draw => draw.renderer)
						.OrderBy(renderer => PathOf(renderer.transform), StringComparer.Ordinal)
						.ThenBy(renderer => SiblingPath(renderer.transform), StringComparer.Ordinal)
						.ToList();
					if (movers.Count == 0)
					{
						continue;
					}
					// Nearer is a smaller distance; the movers must stay farther than
					// the next nearer distance of the bucket.
					int index = depths.IndexOf(tie.Key);
					float gap = index > 0 ? tie.Key - depths[index - 1] : 1f;
					float step = Mathf.Min(MaxTieNudge, gap / (2 * (movers.Count + 1)));
					if (step < Mathf.Max(1f, Mathf.Abs(tie.Key)) * TieNudgeResolution)
					{
						Log("sort tie at distance " + tie.Key + " not pinned: the next distance is too close");
						continue;
					}
					for (int i = 0; i < movers.Count; i++)
					{
						Bounds bounds = movers[i].bounds;
						bounds.center -= new Vector3(0f, 0f, (i + 1) * step);
						movers[i].bounds = bounds;
						nudged.Add(movers[i]);
					}
				}
			}
			return nudged;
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
			if (UserSettings.IsReady)
			{
				string locale = Singleton<Localizer>.IsInstantiated() ? Singleton<Localizer>.Instance.CurrentLocale : null;
				stringBuilder.Append("\"options\":{\"msaa\":").Append(GraphicsOptions.Msaa).Append(",\"rcas\":").Append(GraphicsOptions.Rcas ? "true" : "false").Append(",\"bicubic\":").Append(GraphicsOptions.Bicubic ? "true" : "false").Append(",\"sharpText\":false").Append(",\"locale\":\"").Append(ScreenshotCapture.Json(locale ?? string.Empty)).Append("\"},\n");
			}
			stringBuilder.Append("\"expected\":[");
			for (int i = 0; i < m_expected.Count; i++)
			{
				stringBuilder.Append((i > 0) ? "," : string.Empty).Append('"').Append(ScreenshotCapture.Json(m_expected[i])).Append('"');
			}
			stringBuilder.Append("],\n");
			stringBuilder.Append("\"failed\":[").Append(string.Join(",", m_failures.ToArray())).Append("],\n");
			stringBuilder.Append("\"captures\":[\n").Append(string.Join(",\n", m_entries.ToArray())).Append("\n]\n}\n");
			File.WriteAllText(Path.Combine(m_directory, "capture.json"), stringBuilder.ToString());
			File.WriteAllText(Path.Combine(m_directory, "text-samples.json"), "[\n" + string.Join(",\n", m_textSamples.ToArray()) + "\n]\n");
			Log("done, " + m_entries.Count + " captures");
			GameTime.CapturePinRealtime = false;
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

		// The locale override is a saved setting, like a player's choice in the
		// settings panel; the capture's own save data keeps it from leaking.
		private void ApplyLocale()
		{
			string locale = ScreenshotCapture.Argument("-rs-capture-locale");
			if (locale != null)
			{
				Singleton<Localizer>.Instance.SetLocaleOverride(locale);
				Log("locale " + Singleton<Localizer>.Instance.CurrentLocale);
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

		// A particle system draws its own random seed when it is created, from a
		// generator UnityEngine.Random does not drive, so the dust, debris and
		// smoke a run spawns would scatter differently in every run. This step
		// runs every frame just before the particle systems update and gives each
		// system that still picks its own seed the fixed one, before it first
		// simulates.
		private static void SeedNewParticleSystems()
		{
			foreach (ParticleSystem particleSystem in FindObjectsByType<ParticleSystem>())
			{
				if (!particleSystem.useAutoRandomSeed)
				{
					continue;
				}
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

		private static bool InstallParticleSeeding()
		{
			// A second Bootstrap must not insert the step twice.
			UninstallParticleSeeding();
			PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
			for (int i = 0; i < loop.subSystemList.Length; i++)
			{
				if (loop.subSystemList[i].type != typeof(PreLateUpdate))
				{
					continue;
				}
				PlayerLoopSystem phase = loop.subSystemList[i];
				if (phase.subSystemList == null)
				{
					Debug.LogError("The capture cannot seed particle systems: Unity's PreLateUpdate phase has no steps.");
					return false;
				}
				List<PlayerLoopSystem> systems = new List<PlayerLoopSystem>(phase.subSystemList);
				int index = systems.FindIndex(system => system.type == typeof(PreLateUpdate.ParticleSystemBeginUpdateAll));
				if (index < 0)
				{
					Debug.LogError("The capture cannot seed particle systems: PreLateUpdate has no ParticleSystemBeginUpdateAll step.");
					return false;
				}
				systems.Insert(index, new PlayerLoopSystem { type = typeof(ParticleSeeding), updateDelegate = SeedNewParticleSystems });
				phase.subSystemList = systems.ToArray();
				loop.subSystemList[i] = phase;
				PlayerLoop.SetPlayerLoop(loop);
#if UNITY_EDITOR
				// The player loop would keep calling into the unloaded domain.
				UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
#endif
				return true;
			}
			Debug.LogError("The capture cannot seed particle systems: Unity's player loop has no PreLateUpdate phase.");
			return false;
		}

		private static void UninstallParticleSeeding()
		{
#if UNITY_EDITOR
			UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
#endif
			PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
			bool changed = false;
			for (int i = 0; i < loop.subSystemList.Length; i++)
			{
				PlayerLoopSystem phase = loop.subSystemList[i];
				if (phase.subSystemList == null)
				{
					continue;
				}
				int count = phase.subSystemList.Length;
				phase.subSystemList = Array.FindAll(phase.subSystemList, system => system.type != typeof(ParticleSeeding));
				if (phase.subSystemList.Length == count)
				{
					continue;
				}
				loop.subSystemList[i] = phase;
				changed = true;
			}
			if (changed)
			{
				PlayerLoop.SetPlayerLoop(loop);
			}
		}

#if UNITY_EDITOR
		// A reload mid-capture cannot reinstall the step in the new domain, so the
		// capture loses particle determinism. Say so rather than continuing as if
		// the frames were still reproducible.
		private static void OnBeforeAssemblyReload()
		{
			UninstallParticleSeeding();
			Debug.LogError("The capture lost particle determinism: an assembly reload removed its seeding step, and a capture does not survive a reload. Restart the capture.");
		}
#endif

		// Names the seeding step in the player loop.
		private struct ParticleSeeding
		{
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

		private static bool ValidFilter(string filter)
		{
			if (string.IsNullOrEmpty(filter))
			{
				return true;
			}
			try
			{
				Regex.IsMatch(string.Empty, filter);
				return true;
			}
			catch (ArgumentException exception)
			{
				Debug.LogError("-rs-capture-filter is not a valid regular expression: " + exception.Message);
				return false;
			}
		}

		private static bool TryParseSize(string text, out int width, out int height)
		{
			width = 1920;
			height = 1080;
			if (string.IsNullOrEmpty(text))
			{
				return true;
			}
			string[] array = text.ToLowerInvariant().Split('x');
			if (array.Length != 2 || !int.TryParse(array[0], out width) || !int.TryParse(array[1], out height) || width <= 0 || height <= 0)
			{
				Debug.LogError("-rs-capture-size must look like 1920x1080, not " + text);
				width = 1920;
				height = 1080;
				return false;
			}
			return true;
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

		// One physics step per frame. 0.02f floors to 2822399 ticks at the
		// project's 141120000 ticks per second, exactly the fixed step
		// (2822399/141120000 s), while Time.fixedDeltaTime converts to one tick
		// less (see PhysicsReplay.cs), so do not replace this with
		// Time.fixedDeltaTime.
		private const float Step = 0.02f;

		private const int Seed = 0x5EED;

		private const int SplashFrames = 1;

		private const int ScreenFrames = 100;

		private const int MenuFrames = 25;

		private const int PanelFrames = 20;

		private const int BuildFrames = 50;

		private const int RunFrames = 25;

		private const int LoadTimeoutFrames = 3000;

		private const int PreviewTimeoutFrames = 1500;

		private const int AutoBuildTimeoutFrames = 3000;

		private const float DailyChallengeTimeoutSeconds = 30f;

		private RationalTime m_epoch;

		private string m_directory;

		private string m_filter;

		private int m_width;

		private int m_height;

		private bool m_timedOut;

		private bool m_targetFailed;

		private bool m_offscreen;

#if UNITY_EDITOR
		private (bool skipLogin, bool skipNetworkChecks)? m_previousNetworkOverrides;

		private bool m_restoresDataSource;

		private LevelLoader.DataSource? m_previousDataSource;
#endif

		private double m_frameMilliseconds;

		private readonly List<string> m_entries = new List<string>();

		private readonly List<string> m_failures = new List<string>();

		private readonly List<string> m_expected = new List<string>();

		private readonly List<string> m_textSamples = new List<string>();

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
}
#endif
