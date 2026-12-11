#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.ModLoader;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.TestSupport
{
	// Test-only driver for the PlayMode smoke test. The test assembly cannot
	// reference the predefined Assembly-CSharp, so it starts this runner through
	// reflection and polls Finished/Failure.
	//
	// The run uses the real scenes and the buttons' own components: it presses the
	// main menu's level button, the first episode button, the first level button,
	// the build screen's play button and the results screen's continue button. It
	// never calls GameManager.LoadLevelSelectionAndLevel, which would skip the UI.
	// On the results screen it checks the actions LevelComplete gave its
	// buttons (LevelCompleteButtonActionCheck) before it presses continue.
	//
	// The selections run (BeginSelections) loads the episode selection, with
	// its episodes and then its sandboxes shown, and the race and sandbox
	// level selections, and checks the actions code gave their buttons
	// against the MethodCaller.SetMethod calls it made before
	// (SelectionButtonActionCheck).
	//
	// The cake race run (BeginCakeRace) loads the cake race menu with a new
	// save, which is in the cake race tutorial, and again after the
	// tutorial's wins, and checks the leaderboard button that the menu's
	// OnEnable locks during the tutorial (CakeRaceMenuButtonActionCheck).
	//
	// The workshop reward run (BeginWorkshopReward) shows a crafting reward,
	// leaves the Workshop while it is up and then sends a level-up, the case
	// the owner-scoped event subscriptions note fixed in WorkshopMenu.
	public static class PlayModeSmokeTestSupport
	{
		private const string ProgressKey = "56SA%FG42Dv5#4aG67f2";
		private const string LevelSelectionScene = "Episode1LevelSelection";
		private const string ExpectedLevel = "Level_21";
		// Episode 2, whose opening cutscene the bundle check opens after a
		// level of episode 1.
		private const int OtherEpisodeIndex = 3;
		private const float StepTimeout = 30f;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_runner = null;
			s_previousMute = false;
			s_previousSilentMode = false;
			s_previousTestProfile = null;
			s_previousVanillaInstallId = null;
			s_previousSkipLogin = false;
			Finished = false;
			Failure = null;
			SavedLevel = null;
			SavedCompleted = false;
			SavedStars = 0;
			NoLoaderPathsAtMainMenu = false;
			s_unexpectedLogs.Clear();
			s_legacySandboxErrors = 0;
			s_legacySkullCountErrors = 0;
			s_inLegacySandboxScene = false;
			s_rewardMenu = null;
		}

		private static Runner s_runner;
		private static bool s_previousMute;
		private static bool s_previousSilentMode;
		private static string s_previousTestProfile;
		private static string s_previousVanillaInstallId;
		private static bool s_previousSkipLogin;

		public static bool Finished { get; private set; }

		public static string Failure { get; private set; }

		public static string SavedLevel { get; private set; }
		public static bool AutomationSessionOk => ModLoaderRuntime.Session.IsAutomation && ModLoaderRuntime.Session.LoadedModIds.Count == 0;
		public static bool NoLoaderPathsAtMainMenu { get; private set; }
		public static bool VanillaInstallIdUnchanged => string.Equals(InstallId.TryGetExistingVanillaInstallId(), s_previousVanillaInstallId, StringComparison.Ordinal);

		public static bool SavedCompleted { get; private set; }

		public static int SavedStars { get; private set; }

		public static void Begin(string profileDirectory, bool workshop)
		{
			Begin(profileDirectory, workshop ? Flow.Workshop : Flow.Level);
		}

		/// <summary>
		/// Starts the bundle check of the level and episode definitions note:
		/// enter level 1-1, go back to the episode selection, open episode 2's
		/// level selection and its opening cutscene, and require that the
		/// bundle loaded for the cutscene is episode 2's, which its pages are
		/// in, not that of the level played last.
		/// </summary>
		public static void BeginEpisodeCutscene(string profileDirectory)
		{
			Begin(profileDirectory, Flow.EpisodeCutscene);
		}

		// The selections run reports the errors and exceptions logged while it
		// runs itself (its test turns LogAssert's off), so that it can let
		// through the two the legacy sandbox level selection has always
		// thrown (see LegacySandboxSceneError) and fail on any other.
		public static void BeginSelections(string profileDirectory)
		{
			s_unexpectedLogs.Clear();
			s_legacySandboxErrors = 0;
			s_legacySkullCountErrors = 0;
			s_inLegacySandboxScene = false;
			Application.logMessageReceived -= RecordLog;
			Application.logMessageReceived += RecordLog;
			Begin(profileDirectory, Flow.Selections);
		}

		public static void BeginCakeRace(string profileDirectory)
		{
			Begin(profileDirectory, Flow.CakeRace);
		}

		public static void BeginWorkshopReward(string profileDirectory)
		{
			Begin(profileDirectory, Flow.WorkshopReward);
		}

		// The menu of the workshop reward run, kept past its destruction so End
		// can take back its mask layer if the run failed before the menu did.
		private static WorkshopMenu s_rewardMenu;

		private static readonly List<string> s_unexpectedLogs = new List<string>();

		private static int s_legacySandboxErrors;

		// The NullReferenceExceptions let through from the skull and statue
		// buttons' count label, and the start of that frame: the method that
		// holds the label's line and nothing else, named with nameof, so the
		// filter follows the line wherever the file moves it.
		private static int s_legacySkullCountErrors;

		private static readonly string s_skullCountLabelFrame = typeof(SandboxSkullLevelButton).FullName + "." + nameof(SandboxSkullLevelButton.ShowCollectedCount) + " (";

		private static bool s_inLegacySandboxScene;

		private static void RecordLog(string message, string stackTrace, LogType type)
		{
			if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)
			{
				return;
			}
			if (s_inLegacySandboxScene && LegacySandboxSceneError(type, message, stackTrace))
			{
				s_legacySandboxErrors++;
				return;
			}
			s_unexpectedLogs.Add(type + ": " + message + "\n" + stackTrace);
		}

		// SandboxLevelSelection.unity, which no menu opens any more, throws
		// exceptions of its own in Play mode, whichever buttons it has: its
		// UnlockSandboxSequence starts its unlock on the episode selection's
		// CompactEpisodeSelector, which that scene does not have; its skull
		// and statue buttons have no m_Text for SandboxSkullLevelButton.Start
		// to write; and SandboxLevelSpecialButton.Start finds no
		// SandboxSelector above its button, so the action's Set throws on the
		// missing target, as MethodCaller.SetMethod did. Each is matched by
		// its exception's exact text and the game method it is thrown from
		// (the first frame of the game's own code: Unity's checks for a
		// destroyed object come first in the MissingReferenceException), so
		// another exception, even from the same method, still fails the run.
		// SandboxSkullLevelButton.Start throws a plain NullReferenceException
		// from other lines too (a missing selector, a missing star count), so
		// its first frame must be the count label's method, and the run requires as
		// many of them as the scene has buttons without the label.
		private static bool LegacySandboxSceneError(LogType type, string message, string stackTrace)
		{
			if (type != LogType.Exception)
			{
				return false;
			}
			// A plain loop, not FirstOrDefault with a lambda: the compiler would
			// cache that lambda in a static field, which reflection can replace,
			// so compare_il.py --member-moves would have to assume any
			// Func<string, bool> runs here, on every log of the Editor.
			string firstFrame = string.Empty;
			foreach (string frame in stackTrace.Split('\n'))
			{
				if (frame.StartsWith("RiseAndSwine.", StringComparison.Ordinal))
				{
					firstFrame = frame;
					break;
				}
			}
			switch (message)
			{
				case "MissingReferenceException: The object of type 'RiseAndSwine.Menus.CompactEpisodeSelector' has been destroyed but you are still trying to access it.\nYour script should either check if it is null or you should not destroy the object. Parameter name: obj":
					return firstFrame.StartsWith("RiseAndSwine.Menus.UnlockSandboxSequence.Awake ", StringComparison.Ordinal);
				case "NullReferenceException: Object reference not set to an instance of an object":
					if (!firstFrame.StartsWith(s_skullCountLabelFrame, StringComparison.Ordinal))
					{
						return false;
					}
					s_legacySkullCountErrors++;
					return true;
				case "NullReferenceException: A press action was given no target.":
					return firstFrame.StartsWith("RiseAndSwine.Ui.PressAction.RequireTarget ", StringComparison.Ordinal) &&
						stackTrace.Contains("RiseAndSwine.Menus.SandboxLevelSpecialButton.Start ");
				default:
					return false;
			}
		}

		private static void Begin(string profileDirectory, Flow flow)
		{
			Finished = false;
			Failure = null;
			SavedLevel = null;
			NoLoaderPathsAtMainMenu = false;
			SavedCompleted = false;
			SavedStars = 0;
			s_previousMute = EditorUtility.audioMasterMute;
			EditorUtility.audioMasterMute = true;
			s_previousSilentMode = AudioOutput.SilentMode;
			AudioOutput.SilentMode = Environment.GetEnvironmentVariable("RS_REAL_AUDIO") != "1";
			s_previousSkipLogin = HatchManager.SkipOnlineLoginForTests;
			HatchManager.SkipOnlineLoginForTests = true;
			s_previousVanillaInstallId = InstallId.TryGetExistingVanillaInstallId();
			s_previousTestProfile = WPFPrefs.TestProfilePath;
			TestProfile.Use(profileDirectory);
			if (s_runner != null)
			{
				UnityEngine.Object.Destroy(s_runner.gameObject);
			}
			var host = new GameObject("PlayMode smoke");
			UnityEngine.Object.DontDestroyOnLoad(host);
			s_runner = host.AddComponent<Runner>();
			s_runner.Flow = flow;
		}

		public static void End()
		{
			Application.logMessageReceived -= RecordLog;
			if (s_runner != null)
			{
				UnityEngine.Object.Destroy(s_runner.gameObject);
				s_runner = null;
			}
			if (!ReferenceEquals(s_rewardMenu, null))
			{
				BackgroundMask.Show(false, s_rewardMenu, "Popup", null, Vector3.back, true);
				s_rewardMenu = null;
			}
			// The test must never reach the real profile, even if the game saves
			// once more while the Play session is winding down.
			var autoSave = typeof(GameProgress).GetProperty(
				"EnableAutoSave", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
			if (autoSave != null)
			{
				autoSave.SetValue(null, false);
			}
			WPFPrefs.TestProfilePath = s_previousTestProfile;
			HatchManager.SkipOnlineLoginForTests = s_previousSkipLogin;
			AudioOutput.SilentMode = s_previousSilentMode;
			EditorUtility.audioMasterMute = s_previousMute;
		}

		private enum Flow
		{
			Level,
			Workshop,
			Selections,
			CakeRace,
			EpisodeCutscene,
			WorkshopReward,
		}

		private sealed class Runner : MonoBehaviour
		{
			public Flow Flow;

			private void Start()
			{
				StartCoroutine(Run(Flow));
			}

			private static IEnumerator Run(Flow flow)
			{
				// Step nested iterators here, as PhysicsReplay does, so an exception
				// can be reported without yielding inside a try/catch.
				var stack = new Stack<IEnumerator>();
				stack.Push(Drive(flow));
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
					catch (Exception exception)
					{
						stack.Pop();
						while (stack.Count > 0)
						{
							(stack.Pop() as IDisposable)?.Dispose();
						}
						Failure = exception is TimeoutException
							? exception.Message
							: $"{exception.GetType().Name}: {exception.Message}\n{exception.StackTrace}";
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
				// The end of the script ends the transitions this test is
				// compared on, whatever the frames until the test reads them do.
				GameStateRecorder.Close();
				Finished = true;
			}

			private static IEnumerator Drive(Flow flow)
			{
				// The previous test may have left MainMenu loaded, and LoadScene only
				// replaces it on the next frame; wait for a new one.
				bool menuLoaded = false;
				UnityEngine.Events.UnityAction<Scene, LoadSceneMode> onLoaded = (scene, mode) => menuLoaded |= scene.name == "MainMenu";
				SceneManager.sceneLoaded += onLoaded;
				SceneManager.LoadScene("SplashScreen", LoadSceneMode.Single);
				yield return WaitFor(
					() => menuLoaded && UnityEngine.Object.FindAnyObjectByType<MainMenu>() != null,
					"the main menu", 60f);
				SceneManager.sceneLoaded -= onLoaded;
				// The previous test's scene, and its LevelManager's OnDestroy
				// request, are gone: from here the transitions are this test's.
				GameStateRecorder.Open();

				string saveDirectory = WPFPrefs.PersistentDataPath;
				NoLoaderPathsAtMainMenu = !Directory.Exists(ModProfileStore.GetModsDirectory(saveDirectory))
					&& !Directory.Exists(ModProfileStore.GetProfilesDirectory(saveDirectory))
					&& !File.Exists(Path.Combine(saveDirectory, ModProfileStore.CrashMarkerFileName));

				if (flow == Flow.Workshop)
				{
					yield return DriveWorkshop();
					yield break;
				}
				if (flow == Flow.WorkshopReward)
				{
					yield return DriveWorkshopReward();
					yield break;
				}
				if (flow == Flow.Selections)
				{
					yield return DriveSelections();
					yield break;
				}
				if (flow == Flow.CakeRace)
				{
					yield return DriveCakeRace();
					yield break;
				}

				Button playButton = FindButton(button =>
					button.Action is MainMenuAction action && action.CurrentKind == MainMenuAction.Kind.OpenLevelMenu);
				Require(playButton != null, "Could not find the main menu button that opens the episode selection.");
				playButton.Activate();

				yield return WaitFor(
					() => SceneManager.GetActiveScene().name == "EpisodeSelection" &&
						InActiveScene<EpisodeButton>().Any(button => button.Index == 0),
					"episode selection", 30f);

				EpisodeButton episode = InActiveScene<EpisodeButton>().FirstOrDefault(button => button.Index == 0);
				Require(episode != null, "Could not find the first episode button.");
				Button episodeButton = episode.GetComponent<Button>();
				Require(episodeButton != null, "The first episode button has no Button component.");
				episodeButton.Activate();

				yield return WaitFor(
					() =>
					{
						if (SceneManager.GetActiveScene().name != LevelSelectionScene)
						{
							return false;
						}
						LevelSelector activeSelector = UnityEngine.Object.FindAnyObjectByType<LevelSelector>();
						return activeSelector != null && activeSelector.Levels.Count > 0;
					},
					"episode 1 level selection", 30f);

				LevelSelector selector = UnityEngine.Object.FindAnyObjectByType<LevelSelector>();
				string levelButtonError = LevelButtonActionCheck.Check(selector);
				Require(levelButtonError == null, levelButtonError);
				Button levelButton = FindLevelButton(0);
				Require(levelButton != null, "Could not find the button for level 1-1.");
				// A first-time profile sends level 1-1 through the introduction
				// comic first. The smoke run is about the menu-to-save flow, so act
				// as a returning player: record the comic as watched, then press the
				// same level button, now wired to LoadLevel the way Awake wires it.
				LevelSelectorAction levelAction = (LevelSelectorAction)levelButton.Action;
				if (levelAction.CurrentKind == LevelSelectorAction.Kind.LoadOpeningCutscene)
				{
					GameProgress.SetInt(ProgressKeys.CutscenePlayed(selector.OpeningCutscene), 1, GameProgress.Location.Local);
					levelAction.Set(selector, LevelSelectorAction.Kind.LoadLevel, "0");
				}
				levelButton.Activate();

				// The other drivers end the preview's wait (LevelPreviewWait);
				// this one lets it run out, so the preview still has to advance
				// to the build screen on its own somewhere in the tests.
				yield return WaitFor(
					() =>
					{
						LevelManager activeManager = ActiveLevelManager();
						return activeManager != null && activeManager.gameState == LevelManager.GameState.Building;
					},
					"level 1-1 to reach the build screen", 30f);
				if (flow == Flow.EpisodeCutscene)
				{
					yield return DriveEpisodeCutscene();
					yield break;
				}

				LevelManager manager = ActiveLevelManager();
				Require(manager != null, "Level 1-1 did not create a LevelManager.");

				// Level 1-1 ships only the one-star contraption (the strict replay
				// baseline records its three-star entry as missing). That shipped
				// solution completes all three objectives, so the result screen
				// still records three stars.
				TextAsset blueprint = manager.ThreeStarContraptions
					.FirstOrDefault(asset => asset != null && asset != manager.OneStarContraption);
				if (blueprint == null)
				{
					blueprint = manager.OneStarContraption;
				}
				Require(blueprint != null, "Level 1-1 has no shipped contraption.");
				ContraptionDataset dataset = WPFPrefs.LoadContraptionDataset(blueprint);
				Require(dataset.ContraptionDatasetList.Count > 0, "The shipped contraption for level 1-1 is empty.");
				manager.ConstructionUI.ClearContraption();
				manager.CurrentGameMode.BuildContraption(dataset);
				Require(manager.ContraptionProto.FindPig() != null, "The shipped contraption did not build a pig.");
				RepairMissingExpressionAudio(manager);
				yield return null;

				Button startButton = FindButton(button =>
					button.EventToSend.HasEvent() &&
					button.EventToSend.EventType == EventProperty.EventType.UI &&
					button.EventToSend.UIEventType == UIEvent.Type.Play);
				Require(startButton != null, "Could not find the build screen's play button.");
				startButton.Activate();

				yield return WaitFor(
					() => manager.gameState == LevelManager.GameState.Running,
					"the level to start running", 30f);
				yield return null;

				// The same input the game's engine and rocket buttons send. The
				// shipped 1-1 blueprint needs its engine to move the cart.
				EventManager.Send(new UIEvent(UIEvent.Type.ActivateEngines));
				EventManager.Send(new UIEvent(UIEvent.Type.ActivateRockets));
				if (manager.ContraptionRunning != null)
				{
					foreach (SpringBoxingGlove glove in manager.ContraptionRunning.GetComponentsInChildren<SpringBoxingGlove>())
					{
						glove.ProcessTouch();
					}
				}

				yield return WaitFor(() => manager.HasCompleted, "level 1-1 to complete", 60f);
				yield return WaitFor(
					() => manager.gameState == LevelManager.GameState.Completed,
					"the level to show the results screen", 30f);

				string levelName = Singleton<GameManager>.Instance.CurrentSceneName;
				Require(levelName == ExpectedLevel, $"The completed level was {levelName}, expected {ExpectedLevel}.");
				SavedLevel = levelName;
				yield return WaitFor(
					() => GameProgress.GetInt(ProgressKeys.LevelStars(levelName), 0, GameProgress.Location.Local, null) > 0,
					"the result stars to be recorded", 30f);

				Button resultsContinueButton = null;
				yield return WaitFor(
					() =>
					{
						resultsContinueButton = FindButton(button =>
							button.EventToSend.HasEvent() &&
							button.EventToSend.EventType == EventProperty.EventType.UI &&
							button.EventToSend.UIEventType == UIEvent.Type.NextLevel);
						return resultsContinueButton != null;
					},
					"the results screen's continue button", 30f);
				// The screen has shown its rewards and controls, which is when
				// LevelComplete has given its buttons their actions.
				LevelComplete screen = UnityEngine.Object.FindAnyObjectByType<LevelComplete>();
				Require(screen != null, "The results screen has no LevelComplete.");
				string levelCompleteError = LevelCompleteButtonActionCheck.Check(screen, manager.InGameGUI.LevelCompleteMenuPrefab, out int levelCompleteButtons, out int changedButtons);
				Require(levelCompleteError == null, levelCompleteError);
				Require(levelCompleteButtons > 0, "LevelCompleteButtonActionCheck found no button on the results screen.");
				Debug.Log("LevelCompleteButtonActionCheck: " + levelCompleteButtons + " results screen button(s), " + changedButtons + " of them changed by LevelComplete, match their old MethodCallers.");
				resultsContinueButton.Activate();
				// The transitions this test is compared on end with the press: the
				// next level's loading, and level 1-1's teardown, take as many
				// frames as the loader needs.
				GameStateRecorder.Close();
				yield return WaitFor(
					() => Singleton<GameManager>.Instance.CurrentLevel == 1,
					"the game to continue to the next level", 30f);

				GameProgress.Save();
				string progressPath = Path.Combine(WPFPrefs.PersistentDataPath, "Progress.dat");
				Require(File.Exists(progressPath), "Progress.dat was not written to the temporary profile.");
				var saved = new SettingsData(progressPath, true, ProgressKey);
				saved.Load();
				SavedCompleted = saved.GetInt(ProgressKeys.LevelCompleted(levelName), 0) == 1;
				SavedStars = saved.GetInt(ProgressKeys.LevelStars(levelName), 0);
			}

			// From level 1-1 of episode 1: back to the episode selection, then
			// episode 2's opening cutscene. The cutscene sets no current level,
			// so Loader takes the bundle of the opened episode's level at the
			// index level 1-1 left; episode 1's would leave its pages blank.
			private static IEnumerator DriveEpisodeCutscene()
			{
				GameManager gameManager = Singleton<GameManager>.Instance;
				gameManager.LoadEpisodeSelection(false);
				yield return WaitFor(() => SceneManager.GetActiveScene().name == "EpisodeSelection" && !Loader.isLoadingLevel,
					"the episode selection after level 1-1", StepTimeout);
				EpisodeDefinition episode = LevelRegistry.MainEpisodes[OtherEpisodeIndex];
				string levelSelection = episode.SceneName();
				gameManager.LoadLevelSelection(levelSelection, false);
				LevelSelector selector = null;
				yield return WaitFor(
					() =>
					{
						selector = SceneManager.GetActiveScene().name == levelSelection && !Loader.isLoadingLevel
							? UnityEngine.Object.FindAnyObjectByType<LevelSelector>() : null;
						return selector != null && selector.Levels.Count > 0 && gameManager.CurrentEpisodeIndex == OtherEpisodeIndex;
					},
					levelSelection, StepTimeout);
				string cutscene = selector.OpeningCutscene;
				Require(!string.IsNullOrEmpty(cutscene), levelSelection + " has no opening cutscene.");
				selector.LoadOpeningCutscene("0");
				yield return WaitFor(() => SceneManager.GetActiveScene().name == cutscene && !Loader.isLoadingLevel,
					"the opening cutscene " + cutscene, StepTimeout);
				string bundle = gameManager.CurrentLevelBundle();
				Require(bundle == episode.DefaultBundle,
					$"The opening cutscene of {levelSelection} loaded the bundle {bundle}, not its episode's {episode.DefaultBundle}.");
				Require(Bundle.HasBundle(bundle), $"The bundle {bundle} of {cutscene} is not registered, so the check would prove nothing.");
				Require(Bundle.IsBundleLoaded(bundle), $"The bundle {bundle} was not loaded for {cutscene}.");
			}

			private static LevelManager ActiveLevelManager()
			{
				return UnityEngine.Object.FindAnyObjectByType<LevelManager>();
			}

			private static Button FindLevelButton(int index)
			{
				LevelSelector selector = UnityEngine.Object.FindAnyObjectByType<LevelSelector>();
				if (selector == null)
				{
					return null;
				}
				// A first-time profile turns the first level button into the
				// introduction cutscene; its continue button then loads level 0.
				foreach (LevelSelectorAction.Kind kind in new[] { LevelSelectorAction.Kind.LoadLevel, LevelSelectorAction.Kind.LoadOpeningCutscene })
				{
					foreach (Button button in selector.GetComponentsInChildren<Button>(true))
					{
						if (button.Action is LevelSelectorAction action && action.CurrentKind == kind &&
							action.LevelOrCutscene == index.ToString())
						{
							return button;
						}
					}
				}
				return null;
			}

			// How long a scene may take to load, and the frames a loaded
			// scene gets for its buttons' Start before the check.
			private const float SceneLoadTimeout = 30f;

			private const int SettleFrames = 8;

			private static IEnumerator DriveSelections()
			{
				GameManager manager = Singleton<GameManager>.Instance;
				manager.LoadEpisodeSelection(false);
				yield return WaitFor(
					() => SceneManager.GetActiveScene().name == "EpisodeSelection" && !Loader.isLoadingLevel &&
						UnityEngine.Object.FindAnyObjectByType<CompactEpisodeSelector>() != null,
					"episode selection", SceneLoadTimeout);
				yield return Frames(SettleFrames);
				// The episodes' buttons keep their data actions unless their
				// content is limited, which it is not here, so the episode face
				// may have none to compare; its sandboxes have.
				int episodeButtons = CheckSelectionButtons();
				// The sandboxes are the rotated-in set; SetRotation is what the
				// toggle button's rotation calls. Their buttons start once shown.
				CompactEpisodeSelector selector = UnityEngine.Object.FindAnyObjectByType<CompactEpisodeSelector>();
				selector.SetRotation(1f);
				yield return Frames(SettleFrames);
				RequireSelectionButtons(episodeButtons + CheckSelectionButtons(), "the episode selection");
				selector.SetRotation(-1f);
				yield return Frames(2);

				manager.LoadRaceLevelSelection();
				yield return WaitFor(
					() => SceneManager.GetActiveScene().name == "RaceLevelSelection" && !Loader.isLoadingLevel,
					"the race level selection", SceneLoadTimeout);
				yield return Frames(SettleFrames);
				RequireSelectionButtons(CheckSelectionButtons(), "the race level selection");

				// No menu leads here any more (LoadSandboxLevelSelection opens the
				// episode selection's sandboxes), but the scene ships and its
				// buttons were migrated, so load it as the screenshot capture does.
				Require(s_unexpectedLogs.Count == 0, "Errors were logged before the sandbox level selection:\n" + string.Join("\n", s_unexpectedLogs));
				s_inLegacySandboxScene = true;
				Singleton<Loader>.Instance.LoadLevel("SandboxLevelSelection", GameManager.GameState.SandboxLevelSelection, false, true);
				yield return WaitFor(
					() => SceneManager.GetActiveScene().name == "SandboxLevelSelection" && !Loader.isLoadingLevel,
					"the sandbox level selection", SceneLoadTimeout);
				yield return Frames(SettleFrames);
				RequireSelectionButtons(CheckSelectionButtons(), "the sandbox level selection");
				s_inLegacySandboxScene = false;
				Require(s_unexpectedLogs.Count == 0, "Errors were logged in the sandbox level selection:\n" + string.Join("\n", s_unexpectedLogs));
				// One count label exception per started skull or statue button
				// that has no label, and none from any other.
				int unlabelled = InActiveScene<SandboxSkullLevelButton>().Count(button => button.isActiveAndEnabled && button.CountText == null);
				Require(s_legacySkullCountErrors == unlabelled, "The sandbox level selection's skull and statue buttons threw " + s_legacySkullCountErrors +
					" count label exception(s), but " + unlabelled + " of them have no count label.");
				Debug.Log("PlayModeSmoke: the sandbox level selection threw its " + s_legacySandboxErrors + " known exception(s) of its own.");
			}

			// CakeRaceMenu.IsTutorial: fewer wins than this.
			private const int TutorialWins = 3;

			private static IEnumerator DriveCakeRace()
			{
				yield return LoadCakeRaceMenu(null);
				Require(CakeRaceMenu.IsTutorial, "A new save is not in the cake race tutorial.");
				CakeRaceMenu tutorialMenu = CheckCakeRaceMenu("in the tutorial");
				GameProgress.SetInt(ProgressKeys.CakeRaceTotalWins, TutorialWins, GameProgress.Location.Local);
				yield return LoadCakeRaceMenu(tutorialMenu);
				Require(!CakeRaceMenu.IsTutorial, "The save is still in the cake race tutorial after " + TutorialWins + " wins.");
				CheckCakeRaceMenu("after the tutorial");
			}

			// Waits for a cake race menu other than the one already loaded.
			private static IEnumerator LoadCakeRaceMenu(CakeRaceMenu previous)
			{
				Singleton<GameManager>.Instance.LoadCakeRaceMenu(false);
				yield return WaitFor(
					() => SceneManager.GetActiveScene().name == "CakeRaceMenu" && !Loader.isLoadingLevel &&
						InActiveScene<CakeRaceMenu>().Any(menu => menu != previous),
					"the cake race menu", SceneLoadTimeout);
				yield return Frames(SettleFrames);
			}

			private static CakeRaceMenu CheckCakeRaceMenu(string when)
			{
				CakeRaceMenu menu = InActiveScene<CakeRaceMenu>().Single();
				string error = CakeRaceMenuButtonActionCheck.Check(menu);
				Require(error == null, error);
				Debug.Log("CakeRaceMenuButtonActionCheck: the leaderboard button " + when + " matches its old MethodCaller.");
				return menu;
			}

			// The number of buttons the check compared in the active scene.
			private static int CheckSelectionButtons()
			{
				string error = SelectionButtonActionCheck.Check(out int checkedButtons);
				Require(error == null, error);
				return checkedButtons;
			}

			private static void RequireSelectionButtons(int checkedButtons, string scene)
			{
				Require(checkedButtons > 0, "SelectionButtonActionCheck found no button in " + scene + " that code gives an action.");
				Debug.Log("SelectionButtonActionCheck: " + checkedButtons + " button(s) in " + scene + " match their old SetMethod calls.");
			}

			private static IEnumerator Frames(int count)
			{
				for (int i = 0; i < count; i++)
				{
					yield return null;
				}
			}

			private static IEnumerator DriveWorkshop()
			{
				GameManager manager = Singleton<GameManager>.Instance;
				manager.LoadWorkshop(false);
				yield return WaitFor(() => SceneManager.GetActiveScene().name == "Workshop" && !Loader.isLoadingLevel,
					"the Workshop", 30f);
				yield return null;

				AlienCraftingMachineConverter converter = InActiveScene<AlienCraftingMachineConverter>().Single();
				var serialized = new SerializedObject(converter);
				var machine = (SpineCompactPlayback)serialized.FindProperty("m_craftingMachineAnimation").objectReferenceValue;
				Require(machine != null && machine.Valid && machine.Skeleton.SkinName == "Normal",
					"The Workshop did not initialize the normal crafting machine.");
				yield return CheckWorkshopLamps(machine);
				converter.ConvertToAlien();
				Require(machine.Valid && machine.Skeleton.SkinName == "Alien" &&
					machine.Skeleton.Drawn.Any(renderer => renderer.AttachmentName == "machine2_short"),
					"The alien conversion did not draw the Alien skin's machine.");

				CutoverScreenSmokeTestSupport.CheckSceneSpineReferences();

				yield return WaitForWorkshopIntro(InActiveScene<WorkshopMenu>().Single());
				manager.LoadMainMenu(false);
				yield return WaitFor(() => SceneManager.GetActiveScene().name == "MainMenu" && !Loader.isLoadingLevel,
					"the main menu after leaving the Workshop", 30f);
			}

			// Leaving the Workshop with a crafting reward up (the settings panel's
			// developer menu can load another scene then) used to leave the
			// reward's mask layer held and its LevelUpEvent handler connected:
			// the next level-up reached the dead menu, which threw out of
			// PlayerProgress.CheckLevelUp before the handlers after it.
			private static IEnumerator DriveWorkshopReward()
			{
				GameManager manager = Singleton<GameManager>.Instance;
				manager.LoadWorkshop(false);
				yield return WaitFor(() => SceneManager.GetActiveScene().name == "Workshop" && !Loader.isLoadingLevel,
					"the Workshop", StepTimeout);
				yield return null;

				WorkshopMenu menu = InActiveScene<WorkshopMenu>().Single();
				yield return WaitForWorkshopIntro(menu);
				int owned = OwnedEventTestSupport.OwnedEntries<LevelUpEvent>();
				s_rewardMenu = menu;
				// Any object will do as the reward; it is made in the Workshop scene
				// and goes with it.
				menu.ShowRewardForTests(new GameObject("Smoke reward"));
				// The reward connects its handler last, about nine seconds in.
				yield return WaitFor(() => OwnedEventTestSupport.OwnedEntries<LevelUpEvent>() > owned,
					"the reward to wait for a level-up", StepTimeout);
				Require(BackgroundMask.HeldByForTests(menu), "The reward did not take a mask layer.");

				manager.LoadMainMenu(false);
				yield return WaitFor(() => SceneManager.GetActiveScene().name == "MainMenu" && !Loader.isLoadingLevel,
					"the main menu after leaving the Workshop with the reward up", StepTimeout);
				Require(menu == null, "The WorkshopMenu outlived the Workshop scene.");
				Require(!BackgroundMask.HeldByForTests(menu), "Leaving the Workshop with the reward up left its mask layer held.");
				s_rewardMenu = null;

				bool reached = false;
				EventManager.OnEvent<LevelUpEvent> later = data => reached = true;
				EventManager.Connect(s_runner, later);
				try
				{
					// No receiver here reads the level: the loot wheel, the only other
					// one, is not open.
					EventManager.Send(new LevelUpEvent(2));
				}
				finally
				{
					EventManager.Disconnect(later);
				}
				Require(reached, "The level-up after leaving the Workshop did not reach the handler connected after the reward's.");
				Require(OwnedEventTestSupport.OwnedEntries<LevelUpEvent>() == owned,
					"The dead WorkshopMenu's LevelUpEvent handler did not leave the bus on the next level-up.");
			}

			// Init starts from Start and ends about two seconds later, on the
			// persistent CoroutineRunner, so it outlives the scene. A menu left
			// while Init still runs touches the destroyed menu when the next
			// Workshop scene's Awake clears the static isDestroyed flag it checks;
			// wait for Init's last step, which clears introPlaying.
			private static IEnumerator WaitForWorkshopIntro(WorkshopMenu menu)
			{
				System.Reflection.FieldInfo introPlaying = typeof(WorkshopMenu).GetField(
					"introPlaying", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
				Require(introPlaying != null, "WorkshopMenu no longer has an introPlaying field.");
				yield return WaitFor(() => !(bool)introPlaying.GetValue(menu),
					"the Workshop intro to finish", StepTimeout);
			}

			private static IEnumerator CheckWorkshopLamps(SpineCompactPlayback machine)
			{
				const string meter = "root/Machine_Base/Meter_Base/";
				CustomizationsFullCheck check = InActiveScene<CustomizationsFullCheck>().Single();
				var tiers = new[] { BasePart.PartTier.Common, BasePart.PartTier.Rare, BasePart.PartTier.Epic };
				Transform[] lamps = Enumerable.Range(1, 3).Select(index => machine.transform.Find(meter + "Lamp" + index)).ToArray();
				Require(lamps.All(lamp => lamp != null), "The Workshop is missing one or more lamp bones.");
				Vector3[] original = lamps.Select(lamp => lamp.position).ToArray();
				for (int index = 0; index < tiers.Length; index++)
				{
					string path = meter + lamps[index].name;
					Require(machine.Skeleton.Drawn.Any(renderer => renderer.BonePath == path), lamps[index].name + " must be drawn before completion.");
					foreach (BasePart part in CustomizationManager.GetAllTierParts(tiers[index], CustomizationManager.PartFlags.Craftable))
					{
						GameProgress.SetBool(ProgressKeys.CustomPartUnlocked(part.name), true, GameProgress.Location.Local);
					}
					check.Check();
					machine.Update(0f);
					Require((lamps[index].position - original[index]).sqrMagnitude < 0.001f, lamps[index].name + " moved before the next frame.");
					yield return null;
					machine.Update(0f);
					machine.LateUpdate();
					SpineCompactBoneOverride driver = lamps[index].GetComponent<SpineCompactBoneOverride>();
					Require(driver != null && driver.Source != null && driver.Source.position == new Vector3(10000f, 0f, 0f) &&
						Mathf.Abs(lamps[index].position.x - 10000f) < 0.05f && machine.GetComponent<MeshRenderer>().bounds.max.x > 9990f,
						lamps[index].name + " did not move its geometry offscreen on the next frame.");
					for (int remaining = index + 1; remaining < lamps.Length; remaining++)
					{
						Require((lamps[remaining].position - original[remaining]).sqrMagnitude < 0.001f, lamps[remaining].name + " moved before its tier was complete.");
					}
				}
				Require(check.AllCommon && check.AllRare && check.AllEpic, "The test profile did not complete the three tiers.");
			}

			private static Button FindButton(Func<Button, bool> predicate)
			{
				return InActiveScene<Button>().FirstOrDefault(button => button.isActiveAndEnabled && predicate(button));
			}

			private static IEnumerable<T> InActiveScene<T>() where T : Component
			{
				foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
				{
					foreach (T component in root.GetComponentsInChildren<T>(true))
					{
						yield return component;
					}
				}
			}

			private static IEnumerator WaitFor(Func<bool> condition, string stage, float timeout)
			{
				var limit = new TestTimeout(timeout);
				while (!condition())
				{
					if (limit.Expired())
					{
						throw new TimeoutException($"Timed out after {timeout:0}s waiting for {stage}.");
					}
					yield return null;
				}
			}

			private static void Require(bool condition, string message)
			{
				if (!condition)
				{
					throw new InvalidOperationException(message);
				}
			}

			private static void RepairMissingExpressionAudio(LevelManager manager)
			{
				// One extracted fear sound points at a missing prefab. Repair the
				// test contraption the same way the physics replay does so a null
				// audio reference cannot fail this smoke run.
				foreach (Pig pig in manager.ContraptionProto.GetComponentsInChildren<Pig>())
				{
					foreach (Pig.Expression expression in pig.ExpressionEntries)
					{
						AudioSource[] sounds = expression.Sound;
						if (sounds == null || sounds.All(sound => sound))
						{
							continue;
						}
						AudioSource replacement = sounds.FirstOrDefault(sound => sound);
						expression.Sound = replacement
							? sounds.Select(sound => sound ? sound : replacement).ToArray()
							: Array.Empty<AudioSource>();
					}
				}
			}
		}
	}
}
#endif
