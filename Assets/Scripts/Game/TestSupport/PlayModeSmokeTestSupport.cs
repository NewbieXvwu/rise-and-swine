#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RiseAndSwine.Audio;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.ModLoader;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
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
			Begin(profileDirectory, workshop ? Mode.Workshop : Mode.Level);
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
			Begin(profileDirectory, Mode.EpisodeCutscene);
		}

		private enum Mode
		{
			Level,
			Workshop,
			EpisodeCutscene,
		}

		private static void Begin(string profileDirectory, Mode mode)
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
			s_runner.RunMode = mode;
		}

		public static void End()
		{
			if (s_runner != null)
			{
				UnityEngine.Object.Destroy(s_runner.gameObject);
				s_runner = null;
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

		private sealed class Runner : MonoBehaviour
		{
			public Mode RunMode;

			private void Start()
			{
				StartCoroutine(Run(RunMode));
			}

			private static IEnumerator Run(Mode mode)
			{
				// Step nested iterators here, as PhysicsReplay does, so an exception
				// can be reported without yielding inside a try/catch.
				var stack = new Stack<IEnumerator>();
				stack.Push(Drive(mode));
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
				Finished = true;
			}

			private static IEnumerator Drive(Mode mode)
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

				string saveDirectory = WPFPrefs.PersistentDataPath;
				NoLoaderPathsAtMainMenu = !Directory.Exists(ModProfileStore.GetModsDirectory(saveDirectory))
					&& !Directory.Exists(ModProfileStore.GetProfilesDirectory(saveDirectory))
					&& !File.Exists(Path.Combine(saveDirectory, ModProfileStore.CrashMarkerFileName));

				if (mode == Mode.Workshop)
				{
					yield return DriveWorkshop();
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
					GameProgress.SetInt(selector.OpeningCutscene + "_played", 1, GameProgress.Location.Local);
					levelAction.Set(selector, LevelSelectorAction.Kind.LoadLevel, "0");
				}
				levelButton.Activate();

				yield return WaitFor(
					() =>
					{
						LevelManager activeManager = ActiveLevelManager();
						return activeManager != null && activeManager.gameState == LevelManager.GameState.Building;
					},
					"level 1-1 to reach the build screen", 30f);
				if (mode == Mode.EpisodeCutscene)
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
					() => GameProgress.GetInt(levelName + "_stars", 0, GameProgress.Location.Local, null) > 0,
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
				resultsContinueButton.Activate();
				yield return WaitFor(
					() => Singleton<GameManager>.Instance.CurrentLevel == 1,
					"the game to continue to the next level", 30f);

				GameProgress.Save();
				string progressPath = Path.Combine(WPFPrefs.PersistentDataPath, "Progress.dat");
				Require(File.Exists(progressPath), "Progress.dat was not written to the temporary profile.");
				var saved = new SettingsData(progressPath, true, ProgressKey);
				saved.Load();
				SavedCompleted = saved.GetInt(levelName + "_completed", 0) == 1;
				SavedStars = saved.GetInt(levelName + "_stars", 0);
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

				manager.LoadMainMenu(false);
				yield return WaitFor(() => SceneManager.GetActiveScene().name == "MainMenu" && !Loader.isLoadingLevel,
					"the main menu after leaving the Workshop", 30f);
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
						GameProgress.SetBool(part.name, true, GameProgress.Location.Local);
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
