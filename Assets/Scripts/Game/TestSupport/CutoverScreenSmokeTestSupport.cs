#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.TestSupport
{
	// Test-only driver for the cutover-screen PlayMode smoke test. The test
	// assembly cannot reference the predefined Assembly-CSharp, so it starts this
	// runner through reflection and polls Finished/Failure.
	//
	// The run uses the real screens and their own components: the main menu's
	// settings popup, credits, shop and shop dialogs, the episode and level
	// selectors (normal and sandbox), the King Pig feed, the cake race menu and
	// season dialog, the real loot crate dialog and its reward reveal, the cake
	// race end screen and the results screen of level 1-1. After each screen has
	// run some frames it asserts that the cutover components are still there and
	// initialised, that their serialized references are not null, and that no
	// error or exception was logged.
	public static class CutoverScreenSmokeTestSupport
	{
		internal static void CheckSceneSpineReferences()
		{
			string failure = FindBrokenSpineReferences();
			if (failure != null) throw new InvalidOperationException(failure);
		}

		private static string FindBrokenSpineReferences()
		{
			Type guard = Type.GetType("SpineCompactReferencesTests, RiseAndSwine.Tests.NameGuards", true);
			return (string)guard.GetMethod("CheckLoadedScenes").Invoke(null, null);
		}

		private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
		private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
		private const string LevelSelectionScene = "Episode1LevelSelection";
		private const string RaceLevel = "R-1";
		private const string RaceBlueprint = "Assets/TextAsset/Level_Race_01_contraption.bytes";
		private const int ScreenFrames = 24;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_runner = null;
			s_previousMute = false;
			s_previousSilentMode = false;
			s_previousProfile = null;
			s_previousSkipLogin = false;
			s_network = null;
			s_previousLastCheck = 0f;
			s_previousConnected = false;
			s_networkCaptured = false;
			Finished = false;
			Failure = null;
			Report = null;
		}

		private static Runner s_runner;
		private static bool s_previousMute;
		private static bool s_previousSilentMode;
		private static string s_previousProfile;
		private static bool s_previousSkipLogin;
		private static NetworkManager s_network;
		private static float s_previousLastCheck;
		private static bool s_previousConnected;
		private static bool s_networkCaptured;

		public static bool Finished { get; private set; }

		public static string Failure { get; private set; }

		public static string Report { get; private set; }

		public static void Begin(string profileDirectory)
		{
			Finished = false;
			Failure = null;
			Report = null;
			s_previousMute = EditorUtility.audioMasterMute;
			EditorUtility.audioMasterMute = true;
			s_previousSilentMode = AudioOutput.SilentMode;
			AudioOutput.SilentMode = Environment.GetEnvironmentVariable("RS_REAL_AUDIO") != "1";
			s_previousSkipLogin = HatchManager.SkipOnlineLoginForTests;
			HatchManager.SkipOnlineLoginForTests = true;
			s_previousProfile = WPFPrefs.TestProfilePath;
			TestProfile.Use(profileDirectory);
			s_networkCaptured = false;
			SeedNetworkOffline();
			if (s_runner != null)
			{
				UnityEngine.Object.Destroy(s_runner.gameObject);
			}
			var host = new GameObject("Cutover screen smoke");
			UnityEngine.Object.DontDestroyOnLoad(host);
			s_runner = host.AddComponent<Runner>();
		}

		public static void End()
		{
			if (s_runner != null)
			{
				UnityEngine.Object.Destroy(s_runner.gameObject);
				s_runner = null;
			}
			GameTime.Pause(false);
			Time.timeScale = 1f;
			DesktopSettingsPanel.Close();
			LevelManager.GameModeIndex = 0;
			CakeRaceMode.OpponentReplay = null;
			CakeRaceMode.CurrentReplay = null;
			var autoSave = typeof(GameProgress).GetProperty("EnableAutoSave", BindingFlags.Static | BindingFlags.NonPublic);
			if (autoSave != null)
			{
				autoSave.SetValue(null, false);
			}
			RestoreNetwork();
			WPFPrefs.TestProfilePath = s_previousProfile;
			HatchManager.SkipOnlineLoginForTests = s_previousSkipLogin;
			AudioOutput.SilentMode = s_previousSilentMode;
			EditorUtility.audioMasterMute = s_previousMute;
		}

		// The screen must not contact PlayFab. A cached negative network answer
		// makes NetworkManager.CheckAccess call back synchronously instead of
		// starting its UnityWebRequest, and keeps every offline branch on its
		// normal path.
		private static void SeedNetworkOffline()
		{
			if (s_network == null)
			{
				s_network = Singleton<NetworkManager>.Instance;
			}
			if (s_network == null)
			{
				return;
			}
			FieldInfo lastCheck = typeof(NetworkManager).GetField("lastCheck", PrivateInstance);
			FieldInfo connected = typeof(NetworkManager).GetField("connected", PrivateInstance);
			if (lastCheck == null || connected == null)
			{
				return;
			}
			if (!s_networkCaptured)
			{
				s_previousLastCheck = (float)lastCheck.GetValue(s_network);
				s_previousConnected = (bool)connected.GetValue(s_network);
				s_networkCaptured = true;
			}
			// A future timestamp keeps the cache warm for the whole run, including
			// a screen that loads more than the manager's ten-second interval.
			lastCheck.SetValue(s_network, (float)(Time.realtimeSinceStartupAsDouble + 3600d));
			connected.SetValue(s_network, false);
		}

		private static void RestoreNetwork()
		{
			if (s_network == null || !s_networkCaptured)
			{
				return;
			}
			FieldInfo lastCheck = typeof(NetworkManager).GetField("lastCheck", PrivateInstance);
			FieldInfo connected = typeof(NetworkManager).GetField("connected", PrivateInstance);
			if (lastCheck != null)
			{
				lastCheck.SetValue(s_network, s_previousLastCheck);
			}
			if (connected != null)
			{
				connected.SetValue(s_network, s_previousConnected);
			}
			s_networkCaptured = false;
		}

		private sealed class Runner : MonoBehaviour
		{
			private readonly StringBuilder m_report = new StringBuilder();
			private readonly List<string> m_errors = new List<string>();
			private string m_stage = "start";
			private int m_checkedErrors;

			private void OnEnable()
			{
				Application.logMessageReceived += HandleLog;
			}

			private void OnDisable()
			{
				Application.logMessageReceived -= HandleLog;
			}

			private void Start()
			{
				StartCoroutine(Run(Drive(), m_report));
			}

			private void HandleLog(string condition, string stackTrace, LogType type)
			{
				if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)
				{
					return;
				}
				m_errors.Add("[" + m_stage + "] " + type + ": " + condition + "\n" + stackTrace);
			}

			private static IEnumerator Run(IEnumerator drive, StringBuilder report)
			{
				// Step nested iterators here, as PlayModeSmokeTestSupport does, so an
				// exception is reported without yielding inside a try/catch.
				var stack = new Stack<IEnumerator>();
				stack.Push(drive);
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
							: exception.GetType().Name + ": " + exception.Message + "\n" + exception.StackTrace;
						Report = report.ToString();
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
				Report = report.ToString();
				Finished = true;
			}

			private IEnumerator Drive()
			{
				Stage("boot");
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
				yield return Settle(12);
				CheckNoErrors("the main menu");

				yield return MainMenuScreens();
				yield return ShopScreen();
				yield return EpisodeSelectionScreen();
				yield return LevelSelectionScreen();
				yield return KingPigScreen();
				yield return CakeRaceMenuScreen();
				yield return LootCrateScreen();
				yield return CakeRaceEndScreen();
				yield return LevelCompleteScreen();

				Stage("done");
				CheckNoErrors("the run");
			}

			private IEnumerator MainMenuScreens()
			{
				CheckSceneSpineReferences();
				CheckPersistentWheelClip();
				Stage("settings popup");
				SettingsPopup settings = UnityEngine.Object.FindAnyObjectByType<SettingsPopup>(FindObjectsInactive.Include);
				Require(settings != null, "The main menu has no SettingsPopup.");
				settings.Open();
				yield return Settle(ScreenFrames);
				ValidateActive("settings popup", new[] { settings.gameObject }, new Expect { Tmp = 3 });
				settings.Close();
				yield return Settle(2);
				CheckNoErrors("the settings popup");

				Stage("desktop settings panel");
				DesktopSettingsPanel.Open();
				yield return Settle(12);
				Require(DesktopSettingsPanel.IsOpen, "The desktop settings panel did not open.");
				DesktopSettingsPanel.Close();
				yield return Settle(2);
				CheckNoErrors("the desktop settings panel");

				Stage("credits");
				MainMenu menu = UnityEngine.Object.FindAnyObjectByType<MainMenu>();
				Require(menu != null, "The main menu is missing.");
				CreditsMenu credits = FindInactive<CreditsMenu>();
				Require(credits != null, "The main menu did not instantiate its credits.");
				menu.OpenCredits();
				yield return WaitFor(() => credits.gameObject.activeInHierarchy, "the credits", 15f);
				yield return Settle(ScreenFrames);
				ValidateActive("credits", new[] { credits.gameObject }, new Expect { Tmp = 400 });
				menu.CloseCredits();
				yield return Settle(2);
				CheckNoErrors("the credits");
			}

			private static void CheckPersistentWheelClip()
			{
				LootWheelPopup popup = UnityEngine.Object.FindAnyObjectByType<LootWheelPopup>(FindObjectsInactive.Include);
				Require(popup != null && popup.gameObject.scene.name == "DontDestroyOnLoad", "The MainMenu wheel did not move to DontDestroyOnLoad.");
				LootWheel wheel = popup.GetComponentInChildren<LootWheel>(true);
				SpineCompactPlayback player = wheel != null ? wheel.GetComponentInParent<SpineCompactPlayback>(true) : null;
				Require(player != null && player.Clip != null, "The MainMenu wheel has no compact player or clip.");
				using var serialized = new SerializedObject(player);
				SerializedProperty clip = serialized.FindProperty("m_Clip");
				TextAsset original = player.Clip;
				try
				{
					clip.objectReferenceValue = null;
					serialized.ApplyModifiedPropertiesWithoutUndo();
					string failure = FindBrokenSpineReferences();
					Require(failure != null && failure.Contains("DontDestroyOnLoad: LootWheel", StringComparison.Ordinal) &&
						failure.Contains("SpineCompactPlayback.m_Clip", StringComparison.Ordinal), "The guard missed the persistent wheel's missing clip.");
				}
				finally
				{
					clip.objectReferenceValue = original;
					serialized.ApplyModifiedPropertiesWithoutUndo();
				}
			}

			private IEnumerator ShopScreen()
			{
				Stage("shop");
				Require(Singleton<ShopManager>.IsInstantiated(), "The shop manager is missing.");
				Shop shop = Singleton<ShopManager>.Instance.GetShop();
				Require(shop != null, "The shop manager did not create its page.");
				Singleton<ShopManager>.Instance.OpenShopPage(null, null);
				yield return WaitFor(() => shop.gameObject.activeSelf, "the shop page", 15f);
				yield return Settle(ScreenFrames);
				ValidateActive("shop LootCrates", new[] { shop.gameObject }, new Expect { Tmp = 5 });
				CountPresent("shop (all pages)", new[] { shop.gameObject }, out int compactPresent, out int playbackPresent, out int tmpPresent, out int bakedPresent);
				Require(playbackPresent >= 4, "The shop has only " + playbackPresent + " AnimationPlayback components, expected four.");
				Require(tmpPresent >= 70, "The shop has only " + tmpPresent + " TMP texts, expected the converted shop text.");
				m_report.Append("shop present: compact=").Append(compactPresent).Append(" playback=").Append(playbackPresent)
					.Append(" tmp=").Append(tmpPresent).Append(" baked=").Append(bakedPresent).Append('\n');

				foreach (GameObject page in shop.m_pages)
				{
					if (page == null)
					{
						continue;
					}
					shop.ChangeShopPage(page.name, true);
					yield return Settle(8);
					ValidateActive("shop " + page.name, new[] { shop.gameObject }, new Expect { Tmp = 1 });
				}

				shop.ConfirmLootCratePurchase(nameof(ShopProduct.WoodenLootCrate));
				PurchaseProductConfirmDialog lootDialog = null;
				yield return WaitFor(
					() => (lootDialog = FindActive<PurchaseProductConfirmDialog>()) != null,
					"the loot crate confirmation", 15f);
				yield return Settle(ScreenFrames);
				ValidateActive("shop loot crate dialog", new[] { lootDialog.gameObject }, new Expect { Playback = 1, Tmp = 3 });
				lootDialog.Close();
				yield return Settle(2);

				shop.ConfirmPurchase(nameof(ShopProduct.SuperGlueSingle), string.Empty, string.Empty, 1);
				PurchaseProductConfirmDialog productDialog = null;
				yield return WaitFor(
					() => (productDialog = FindActive<PurchaseProductConfirmDialog>()) != null,
					"the product confirmation", 15f);
				yield return Settle(ScreenFrames);
				ValidateActive("shop product dialog", new[] { productDialog.gameObject }, new Expect { Playback = 1, Tmp = 3 });
				productDialog.Close();
				yield return Settle(2);

				shop.Close();
				yield return WaitFor(() => !shop.gameObject.activeSelf, "the shop to close", 10f);
				CheckNoErrors("the shop and its dialogs");
			}

			private IEnumerator EpisodeSelectionScreen()
			{
				Stage("episode selection");
				Singleton<GameManager>.Instance.LoadEpisodeSelection(false);
				yield return WaitFor(
					() => SceneManager.GetActiveScene().name == "EpisodeSelection" && !Loader.isLoadingLevel,
					"episode selection", 30f);
				yield return WaitFor(
					() => UnityEngine.Object.FindAnyObjectByType<CompactEpisodeSelector>() != null,
					"the compact episode selector", 15f);
				yield return Settle(ScreenFrames);
				CompactEpisodeSelector selector = UnityEngine.Object.FindAnyObjectByType<CompactEpisodeSelector>();
				Require(selector != null, "Episode selection has no CompactEpisodeSelector.");
				int buttons = UnityEngine.Object.FindObjectsByType<EpisodeButton>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
				Require(buttons >= 16, "Episode selection has only " + buttons + " episode buttons, expected every episode and sandbox.");
				ValidateActive("episode selection (normal)", ActiveSceneRoots(), new Expect { Compact = 7, Tmp = 10 });

				// The sandbox buttons are the rotated-in set; the selector's own
				// SetRotation is what the toggle animation calls.
				selector.SetRotation(1f);
				yield return Settle(ScreenFrames);
				ValidateActive("episode selection (sandboxes)", ActiveSceneRoots(), new Expect { Compact = 4, Tmp = 5 });
				selector.SetRotation(-1f);
				yield return Settle(8);
				CheckNoErrors("episode selection");
			}

			private IEnumerator LevelSelectionScreen()
			{
				Stage("level selection");
				Singleton<GameManager>.Instance.LoadLevelSelection(LevelSelectionScene, false);
				yield return WaitFor(
					() => SceneManager.GetActiveScene().name == LevelSelectionScene && !Loader.isLoadingLevel,
					"episode 1 level selection", 30f);
				yield return WaitFor(
					() =>
					{
						LevelSelector selector = UnityEngine.Object.FindAnyObjectByType<LevelSelector>();
						return selector != null && selector.Levels.Count > 0;
					},
					"the level buttons", 15f);
				yield return Settle(ScreenFrames);
				ValidateActive("level selection", ActiveSceneRoots(), new Expect { Playback = 3 });
				CountPresent("level selection", ActiveSceneRoots(), out int compactPresent, out int playbackPresent, out int tmpPresent, out int bakedPresent);
				Require(playbackPresent >= 4, "The level selection screen has only " + playbackPresent + " AnimationPlayback components, expected four.");
				m_report.Append("level selection present: compact=").Append(compactPresent).Append(" playback=").Append(playbackPresent)
					.Append(" tmp=").Append(tmpPresent).Append(" baked=").Append(bakedPresent).Append('\n');
				CheckNoErrors("level selection");
			}

			private IEnumerator KingPigScreen()
			{
				Stage("king pig feed");
				Singleton<GameManager>.Instance.LoadKingPigFeed(false);
				yield return WaitFor(
					() => SceneManager.GetActiveScene().name == "KingPigFeed" && !Loader.isLoadingLevel,
					"the King Pig feed", 30f);
				yield return Settle(ScreenFrames);
				ValidateActive("king pig feed", ActiveSceneRoots(), new Expect { Compact = 1, Playback = 1, Tmp = 5 });
				CheckSceneSpineReferences();
				CheckNoErrors("the King Pig feed");
			}

			private IEnumerator CakeRaceMenuScreen()
			{
				Stage("cake race menu");
				SeedNetworkOffline();
				Singleton<GameManager>.Instance.LoadCakeRaceMenu(false);
				yield return WaitFor(
					() => SceneManager.GetActiveScene().name == "CakeRaceMenu" && !Loader.isLoadingLevel,
					"the cake race menu", 30f);
				yield return WaitFor(
					() =>
					{
						GameObject cakeRaceLock = GameObject.Find("CakeRaceLock");
						return cakeRaceLock == null || !cakeRaceLock.activeInHierarchy;
					},
					"the cake race menu to unlock", 20f);
				yield return Settle(ScreenFrames);
				ValidateActive("cake race menu", ActiveSceneRoots(), new Expect { Compact = 5, Playback = 1, Tmp = 20 });
				CheckSceneSpineReferences();
				CountPresent("cake race menu", ActiveSceneRoots(), out int compactPresent, out int playbackPresent, out int tmpPresent, out int bakedPresent);
				Require(compactPresent >= 6, "The cake race menu has only " + compactPresent + " compact Spine players, expected six.");
				Require(playbackPresent >= 3, "The cake race menu has only " + playbackPresent + " AnimationPlayback components, expected three.");
				Require(tmpPresent >= 100, "The cake race menu has only " + tmpPresent + " TMP texts, expected the converted menu text.");
				m_report.Append("cake race menu present: compact=").Append(compactPresent).Append(" playback=").Append(playbackPresent)
					.Append(" tmp=").Append(tmpPresent).Append(" baked=").Append(bakedPresent).Append('\n');

				Stage("season end dialog");
				CakeRaceMenu menu = UnityEngine.Object.FindAnyObjectByType<CakeRaceMenu>();
				Require(menu != null, "The cake race menu is missing.");
				FieldInfo popupField = typeof(CakeRaceMenu).GetField("seasonEndDialogPopup", PrivateInstance);
				Require(popupField != null, "CakeRaceMenu has no seasonEndDialogPopup field.");
				GameObject popupPrefab = (GameObject)popupField.GetValue(menu);
				Require(popupPrefab != null, "The cake race menu has no season end dialog prefab.");
				GameObject popup = UnityEngine.Object.Instantiate(popupPrefab, Vector3.zero, Quaternion.identity);
				popup.transform.position += Vector3.back * 20f;
				LeaderboardSeasonEndDialog dialog = popup.GetComponent<LeaderboardSeasonEndDialog>();
				Require(dialog != null, "The season end prefab has no LeaderboardSeasonEndDialog.");
				dialog.SetSeason(42);
				// A crate reward hides the barrel container, and the BarrelPig compact
				// player lives there; None shows the barrel the cutover converted.
				dialog.SetCrateRankAndReward(LootCrateType.None, 3, 100);
				dialog.Open();
				yield return Settle(ScreenFrames);
				ValidateActive("season end dialog", new[] { dialog.gameObject }, new Expect { Compact = 1, Playback = 1, Tmp = 3 });
				CountPresent("season end dialog", new[] { dialog.gameObject }, out int dialogCompact, out int dialogPlayback, out int dialogTmp, out int dialogBaked);
				Require(dialogPlayback >= 2, "The season end dialog has only " + dialogPlayback + " AnimationPlayback components, expected two.");
				m_report.Append("season end dialog present: compact=").Append(dialogCompact).Append(" playback=").Append(dialogPlayback)
					.Append(" tmp=").Append(dialogTmp).Append(" baked=").Append(dialogBaked).Append('\n');
				UnityEngine.Object.Destroy(dialog.gameObject);
				yield return Settle(4);
				CheckNoErrors("the cake race menu and season end dialog");
			}

			private IEnumerator LootCrateScreen()
			{
				Stage("loot crate opening");
				Singleton<GameManager>.Instance.LoadMainMenu(false);
				yield return WaitFor(
					() => SceneManager.GetActiveScene().name == "MainMenu" && !Loader.isLoadingLevel && WPFMonoBehaviour.hudCamera != null,
					"the main menu for the loot crate", 30f);
				yield return Settle(8);

				LootCrateOpenDialog dialog = LootCrate.SpawnLootCrateOpeningDialog(
					LootCrateType.Wood, 1, WPFMonoBehaviour.hudCamera, null,
					new LootCrate.AnalyticData("smoke", "0", LootCrate.AdWatched.NotApplicaple));
				Require(dialog != null, "LootCrate.SpawnLootCrateOpeningDialog returned no dialog.");
				// The dialog hides its close button and its text until the crate
				// intro has finished and the crate has opened. Waiting on the
				// dialog's own flags keeps the check off a frame-count race.
				yield return WaitFor(
					() => LootCrateOpenDialog.DialogOpen && dialog.gameObject.activeInHierarchy,
					"the loot crate dialog to open", 20f);

				LootCrateButton crate = dialog.GetComponentInChildren<LootCrateButton>(true);
				Require(crate != null, "The loot crate dialog has no LootCrateButton.");
				FieldInfo canBeHit = typeof(LootCrateButton).GetField("canBeHit", PrivateInstance);
				Require(canBeHit != null, "LootCrateButton has no canBeHit field.");
				var crateCollider = crate.GetComponent<Collider>();
				Require(crateCollider != null, "The loot crate button has no Collider.");
				yield return WaitFor(
					() => (bool)canBeHit.GetValue(crate) || !crateCollider.enabled,
					"the loot crate intro to finish", 20f);
				ValidateActive("loot crate dialog", new[] { dialog.gameObject }, new Expect { Compact = 8 });

				int taps = 0;
				while (crateCollider.enabled)
				{
					Require(taps < 12, "The crate did not open after " + taps + " taps.");
					yield return WaitFor(
						() => (bool)canBeHit.GetValue(crate) || !crateCollider.enabled,
						"the crate to accept a tap", 20f);
					if (!crateCollider.enabled)
					{
						break;
					}
					if (Tap(crate, crateCollider))
					{
						taps++;
					}
					yield return null;
				}
				FieldInfo crateOpened = typeof(LootCrateOpenDialog).GetField("crateOpened", PrivateInstance);
				FieldInfo closeButton = typeof(LootCrateOpenDialog).GetField("closeButton", PrivateInstance);
				FieldInfo closeButtonGfx = typeof(LootCrateOpenDialog).GetField("closeButtonGfx", PrivateInstance);
				Require(crateOpened != null && closeButton != null && closeButtonGfx != null,
					"LootCrateOpenDialog is missing its opening state fields.");
				GameObject closeButtonObject = (GameObject)closeButton.GetValue(dialog);
				GameObject closeButtonGfxObject = (GameObject)closeButtonGfx.GetValue(dialog);
				Require(closeButtonObject != null && closeButtonGfxObject != null,
					"LootCrateOpenDialog has no close button objects.");
				yield return WaitFor(
					() => (bool)crateOpened.GetValue(dialog) && closeButtonObject.activeSelf && closeButtonGfxObject.activeSelf,
					"the crate opening and its close button", 20f);
				yield return WaitFor(
					() => ActiveTmpCount(dialog.gameObject) > 0,
					"the loot crate's close text", 20f);
				ValidateActive("loot crate reward reveal", new[] { dialog.gameObject }, new Expect { Compact = 8, Tmp = 1 });
				CountPresent("loot crate dialog (all rewards)", new[] { dialog.gameObject }, out int compactPresent, out int playbackPresent, out int tmpPresent, out int bakedPresent);
				m_report.Append("loot crate present: compact=").Append(compactPresent).Append(" playback=").Append(playbackPresent)
					.Append(" tmp=").Append(tmpPresent).Append(" baked=").Append(bakedPresent).Append('\n');
				dialog.Close();
				UnityEngine.Object.Destroy(dialog.gameObject);
				yield return Settle(4);
				CheckNoErrors("the loot crate opening and reward reveal");
			}

			private IEnumerator CakeRaceEndScreen()
			{
				Stage("cake race end screen");
				GameTime.Pause(false);
				Time.timeScale = 1f;
				CakeRaceMode.OpponentReplay = new CakeRaceReplay(
					"smoke", "Hogster", 42, false,
					new Dictionary<int, int> { { 0, 120 }, { 1, 90 }, { 2, 60 } });
				LevelManager.GameModeIndex = 1;
				CakeRaceInfo? info;
				if (WPFMonoBehaviour.gameData.m_cakeRaceData.GetInfo(RaceLevel, 0, out info) && info.HasValue)
				{
					CakeRaceMode.CurrentCakeRaceInfo = info.Value;
				}
				Singleton<GameManager>.Instance.LoadRaceLevel(RaceLevel);
				yield return WaitFor(
					() => SceneManager.GetActiveScene().name == "LevelStub" && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null,
					"the cake race level", 30f);
				yield return WaitFor(
					() =>
					{
						LevelPreviewWait.End();
						return WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building &&
							WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode;
					},
					"the cake race build screen", 30f);
				LevelManager manager = WPFMonoBehaviour.levelManager;
				Require(manager != null && manager.CurrentGameMode is CakeRaceMode, "The race level did not load as a cake race.");

				TextAsset blueprint = AssetDatabase.LoadAssetAtPath<TextAsset>(RaceBlueprint);
				Require(blueprint != null, "Missing " + RaceBlueprint + ".");
				if (!Singleton<CakeRaceKingsFavorite>.IsInstantiated())
				{
					new GameObject("CakeRaceKingsFavorite").AddComponent<CakeRaceKingsFavorite>();
				}
				CakeRaceKingsFavorite favorite = Singleton<CakeRaceKingsFavorite>.Instance;
				if (favorite != null && favorite.CurrentFavorite == null)
				{
					GameObject favoritePart = WPFMonoBehaviour.gameData.GetPart(BasePart.PartType.Pig);
					BasePart favoriteComponent = favoritePart != null ? favoritePart.GetComponentInChildren<BasePart>(true) : null;
					if (favoriteComponent != null)
					{
						typeof(CakeRaceKingsFavorite)
							.GetField("<CurrentFavorite>k__BackingField", PrivateInstance)
							.SetValue(favorite, favoriteComponent);
					}
				}
				foreach (ContraptionDataset.ContraptionDatasetUnit unit in WPFPrefs.LoadContraptionDataset(blueprint).ContraptionDatasetList)
				{
					GameObject prefab = WPFMonoBehaviour.gameData.GetPart((BasePart.PartType)unit.partType);
					Require(prefab != null, "The race blueprint names a missing part " + unit.partType + ".");
					manager.BuildPart(unit, prefab.GetComponent<BasePart>());
					manager.ContraptionProto.RefreshNeighbours(unit.x, unit.y);
				}
				yield return WaitFor(
					() => manager.ContraptionProto != null && manager.ContraptionProto.FindPig() != null,
					"the race contraption's pig", 30f);

				EventManager.Send(new UIEvent(UIEvent.Type.Play));
				yield return WaitFor(() => manager.gameState == LevelManager.GameState.Running, "the cake race to start", 30f);
				CakeRaceMode mode = (CakeRaceMode)manager.CurrentGameMode;
				// Update only counts the clock down after the pig moves; start it
				// explicitly and let the real timeout path reach the end screen.
				typeof(CakeRaceMode).GetField("timeRunning", PrivateInstance).SetValue(mode, true);
				typeof(CakeRaceMode).GetProperty("RaceTimeLeft").SetValue(mode, 0.01f);
				yield return WaitFor(
					() => manager.gameState == LevelManager.GameState.CakeRaceCompleted,
					"the cake race to complete", 30f);
				CakeRaceComplete complete = null;
				yield return WaitFor(
					() => (complete = FindActive<CakeRaceComplete>()) != null,
					"the cake race end screen", 20f);
				yield return Settle(ScreenFrames * 2);
				ValidateActive("cake race end screen", new[] { complete.gameObject }, new Expect { Compact = 3, Tmp = 5 });
				CheckNoErrors("the cake race end screen");
				LevelManager.GameModeIndex = 0;
				CakeRaceMode.OpponentReplay = null;
				CakeRaceMode.CurrentReplay = null;
				yield return Settle(4);
			}

			private IEnumerator LevelCompleteScreen()
			{
				Stage("level complete");
				GameTime.Pause(false);
				Time.timeScale = 1f;
				LevelManager.GameModeIndex = 0;
				Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel(LevelSelectionScene, 0);
				yield return WaitFor(
					() => SceneManager.GetActiveScene().name == "LevelStub" && !Loader.isLoadingLevel && WPFMonoBehaviour.levelManager != null,
					"level 1-1", 30f);
				LevelManager manager = WPFMonoBehaviour.levelManager;
				yield return WaitFor(
					() =>
					{
						LevelPreviewWait.End();
						return manager != null && manager.gameState == LevelManager.GameState.Building;
					},
					"the level 1-1 build screen", 30f);
				Require(manager != null && manager.gameState == LevelManager.GameState.Building, "Level 1-1 did not reach the build screen.");

				TextAsset blueprint = manager.ThreeStarContraptions
					.FirstOrDefault(asset => asset != null && asset != manager.OneStarContraption);
				if (blueprint == null)
				{
					blueprint = manager.OneStarContraption;
				}
				Require(blueprint != null, "Level 1-1 has no shipped contraption.");
				manager.ConstructionUI.ClearContraption();
				manager.CurrentGameMode.BuildContraption(WPFPrefs.LoadContraptionDataset(blueprint));
				Require(manager.ContraptionProto.FindPig() != null, "The shipped contraption did not build a pig.");
				RepairMissingExpressionAudio(manager);
				yield return null;

				Button startButton = FindPlayButton();
				Require(startButton != null, "Could not find the build screen's play button.");
				startButton.Activate();
				yield return WaitFor(() => manager.gameState == LevelManager.GameState.Running, "level 1-1 to start", 30f);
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
				yield return WaitFor(() => manager.gameState == LevelManager.GameState.Completed, "the level complete screen", 30f);
				LevelComplete complete = null;
				yield return WaitFor(() => (complete = FindActive<LevelComplete>()) != null, "the LevelComplete component", 20f);
				yield return Settle(ScreenFrames * 2);
				ValidateActive("level complete", new[] { complete.gameObject }, new Expect { Compact = 1, Playback = 20, Tmp = 10 });
				CountPresent("level complete", new[] { complete.gameObject }, out int completeCompact, out int completePlayback, out int completeTmp, out int completeBaked);
				Require(completePlayback >= 30, "The level complete screen has only " + completePlayback + " AnimationPlayback components, expected the converted results animations.");
				m_report.Append("level complete present: compact=").Append(completeCompact).Append(" playback=").Append(completePlayback)
					.Append(" tmp=").Append(completeTmp).Append(" baked=").Append(completeBaked).Append('\n');
				CheckNoErrors("the level complete screen");
			}

			private void Stage(string name)
			{
				m_stage = name;
				m_report.Append("\n== ").Append(name).Append(" ==\n");
			}

			private void CheckNoErrors(string stage)
			{
				if (m_errors.Count == m_checkedErrors)
				{
					return;
				}
				string message = string.Join("\n", m_errors.Skip(m_checkedErrors));
				m_checkedErrors = m_errors.Count;
				throw new InvalidOperationException("Errors or exceptions logged while opening " + stage + ":\n" + message);
			}

			private void ValidateActive(string stage, IEnumerable<GameObject> roots, Expect expect)
			{
				GameObject[] allRoots = roots.ToArray();
				SpineCompactPlayback[] allCompact = ComponentsIn<SpineCompactPlayback>(allRoots);
				AnimationPlayback[] allPlayback = ComponentsIn<AnimationPlayback>(allRoots);
				TMP_Text[] allTmp = ComponentsIn<TMP_Text>(allRoots);
				SpineBakedRenderer[] allBaked = ComponentsIn<SpineBakedRenderer>(allRoots);

				SpineCompactPlayback[] compact = allCompact.Where(IsActive).ToArray();
				AnimationPlayback[] playback = allPlayback.Where(IsActive).ToArray();
				TMP_Text[] tmp = allTmp.Where(IsActive).ToArray();
				SpineBakedRenderer[] baked = allBaked.Where(IsActive).ToArray();

				m_report.Append(stage)
					.Append(": active compact=").Append(compact.Length)
					.Append(" playback=").Append(playback.Length)
					.Append(" tmp=").Append(tmp.Length)
					.Append(" baked=").Append(baked.Length)
					.Append(" | present compact=").Append(allCompact.Length)
					.Append(" playback=").Append(allPlayback.Length)
					.Append(" tmp=").Append(allTmp.Length)
					.Append(" baked=").Append(allBaked.Length)
					.Append('\n');

				foreach (SpineCompactPlayback player in compact)
				{
					string path = PathOf(player.transform);
					Require(player.Clip != null || HasRuntimeClip(player), stage + ": " + path + " has no compact clip.");
					Require(player.Valid, stage + ": " + path + " did not initialise.");
					Require(player.State != null, stage + ": " + path + " has no animation state.");
					Require(player.GetComponent<MeshRenderer>() != null, stage + ": " + path + " has no mesh renderer.");
				}

				foreach (AnimationPlayback player in playback)
				{
					string path = PathOf(player.transform);
					Require(HasValidClip(player), stage + ": " + path + " has no AnimationPlayback clip.");
				}

				foreach (TMP_Text text in tmp)
				{
					string path = PathOf(text.transform);
					Require(text.font != null, stage + ": " + path + " has no TMP font.");
					Require(text.fontSharedMaterial != null, stage + ": " + path + " has no TMP material.");
					Require(text.text != null, stage + ": " + path + " has a null TMP string.");
				}

				foreach (SpineBakedRenderer renderer in baked)
				{
					string path = PathOf(renderer.transform);
					Require(renderer.Material != null, stage + ": " + path + " has no baked material.");
				}

				Require(compact.Length >= expect.Compact, stage + ": expected at least " + expect.Compact + " active compact Spine players, found " + compact.Length + ".");
				Require(playback.Length >= expect.Playback, stage + ": expected at least " + expect.Playback + " active AnimationPlayback components, found " + playback.Length + ".");
				Require(tmp.Length >= expect.Tmp, stage + ": expected at least " + expect.Tmp + " active TMP texts, found " + tmp.Length + ".");
				Require(baked.Length >= expect.Baked, stage + ": expected at least " + expect.Baked + " active baked Spine renderers, found " + baked.Length + ".");
			}

			private void CountPresent(string stage, IEnumerable<GameObject> roots, out int compact, out int playback, out int tmp, out int baked)
			{
				GameObject[] allRoots = roots.ToArray();
				compact = ComponentsIn<SpineCompactPlayback>(allRoots).Length;
				playback = ComponentsIn<AnimationPlayback>(allRoots).Length;
				tmp = ComponentsIn<TMP_Text>(allRoots).Length;
				baked = ComponentsIn<SpineBakedRenderer>(allRoots).Length;
			}

			private static int ActiveTmpCount(GameObject root)
			{
				return root.GetComponentsInChildren<TMP_Text>(true).Count(IsActive);
			}

			private static T[] ComponentsIn<T>(GameObject[] roots) where T : Component
			{
				var components = new List<T>();
				foreach (GameObject root in roots)
				{
					if (root != null)
					{
						components.AddRange(root.GetComponentsInChildren<T>(true));
					}
				}
				return components.ToArray();
			}

			private static bool IsActive(Component component)
			{
				if (component == null || !component.gameObject.activeInHierarchy)
				{
					return false;
				}
				Behaviour behaviour = component as Behaviour;
				return behaviour == null || behaviour.enabled;
			}

			private static bool HasRuntimeClip(SpineCompactPlayback player)
			{
				FieldInfo data = typeof(SpineCompactPlayback).GetField("m_Data", PrivateInstance);
				return data != null && data.GetValue(player) is byte[] bytes && bytes.Length > 0;
			}

			private static bool HasValidClip(AnimationPlayback player)
			{
				FieldInfo clipField = typeof(AnimationPlayback).GetField("m_Clip", PrivateInstance);
				FieldInfo clipsField = typeof(AnimationPlayback).GetField("m_Clips", PrivateInstance);
				FieldInfo namesField = typeof(AnimationPlayback).GetField("m_ClipNames", PrivateInstance);
				FieldInfo wrapsField = typeof(AnimationPlayback).GetField("m_ClipWrapModes", PrivateInstance);
				FieldInfo curvesField = typeof(AnimationPlayback).GetField("m_MaterialCurves", PrivateInstance);
				if (clipField == null || clipsField == null || namesField == null || wrapsField == null || curvesField == null)
				{
					return false;
				}
				AnimationClip clip = (AnimationClip)clipField.GetValue(player);
				AnimationClip[] clips = (AnimationClip[])clipsField.GetValue(player);
				int count = clip != null ? 1 : 0;
				if (clips != null)
				{
					foreach (AnimationClip item in clips)
					{
						if (item == null)
						{
							return false;
						}
						count++;
					}
				}
				if (count == 0)
				{
					return false;
				}
				string[] names = (string[])namesField.GetValue(player);
				if (names != null && names.Length > 0 && clips != null && names.Length != clips.Length)
				{
					return false;
				}
				Array wraps = (Array)wrapsField.GetValue(player);
				if (wraps != null && wraps.Length > 0 && clips != null && wraps.Length != clips.Length)
				{
					return false;
				}
				Array curves = (Array)curvesField.GetValue(player);
				if (curves != null)
				{
					foreach (object binding in curves)
					{
						if (binding == null)
						{
							return false;
						}
						FieldInfo curve = binding.GetType().GetField("curve");
						if (curve == null || curve.GetValue(binding) == null)
						{
							return false;
						}
					}
				}
				return true;
			}

			private static string PathOf(Transform transform)
			{
				var parts = new List<string>();
				for (Transform current = transform; current != null; current = current.parent)
				{
					parts.Add(current.name);
				}
				parts.Reverse();
				return string.Join("/", parts);
			}

			private static GameObject[] ActiveSceneRoots()
			{
				return SceneManager.GetActiveScene().GetRootGameObjects();
			}

			private static T FindActive<T>() where T : Behaviour
			{
				return UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
					.FirstOrDefault(component => component.isActiveAndEnabled);
			}

			private static T FindInactive<T>() where T : Behaviour
			{
				return UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
					.FirstOrDefault();
			}

			private static Button FindPlayButton()
			{
				foreach (Button button in UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
				{
					if (button.isActiveAndEnabled && button.EventToSend.HasEvent() &&
						button.EventToSend.EventType == EventProperty.EventType.UI &&
						button.EventToSend.UIEventType == UIEvent.Type.Play)
					{
						return button;
					}
				}
				return null;
			}

			private static bool Tap(Widget widget, Collider collider)
			{
				Camera camera = Singleton<GuiManager>.Instance.FindCamera();
				if (camera == null || collider == null || !collider.enabled)
				{
					return false;
				}
				Vector3 screen = camera.WorldToScreenPoint(collider.bounds.center);
				if (Singleton<GuiManager>.Instance.RayCastForTests(new Vector2(screen.x, screen.y)) != widget)
				{
					return false;
				}
				widget.SendInput(new InputEvent(InputEvent.EventType.Press, screen));
				widget.SendInput(new InputEvent(InputEvent.EventType.Release, screen));
				return true;
			}

			private static IEnumerator Settle(int frames)
			{
				for (int i = 0; i < frames; i++)
				{
					yield return null;
				}
			}

			private static IEnumerator WaitFor(Func<bool> condition, string stage, float timeout)
			{
				var limit = new TestTimeout(timeout);
				while (!condition())
				{
					if (limit.Expired())
					{
						throw new TimeoutException("Timed out after " + timeout.ToString("0") + "s waiting for " + stage + ".");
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

		private sealed class Expect
		{
			public int Compact;
			public int Playback;
			public int Tmp;
			public int Baked;
		}
	}
}
#endif
