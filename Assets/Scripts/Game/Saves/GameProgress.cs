using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using UnityEngine;

namespace RiseAndSwine.Saves
{
	public class GameProgress : MonoBehaviour
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			GameProgress.EnableAutoSave = false;
			GameProgress.instance = null;
			GameProgress.m_data = null;
			GameProgress.m_currentPlayer = null;
			GameProgress.m_lastSaveOk = true;
		}

		private static bool EnableAutoSave { get; set; }

#if UNITY_EDITOR
		// For TestProfile.Leave: a test's teardown stops the timed autosave so the
		// game, which keeps running, does not keep saving after the test. Pause,
		// quit and explicit Save() calls are not gated by this flag.
		internal static void StopAutoSaveForTests()
		{
			GameProgress.EnableAutoSave = false;
		}
#endif

		public static bool Initialized
		{
			get
			{
				return GameProgress.instance != null && GameProgress.instance.m_gameData != null;
			}
		}

		private void Awake()
		{
			m_gameData = Singleton<GameManager>.Instance.gameData;
			// The upgrades and star counts read the levels, and GameManager
			// may wake after this.
			LevelRegistry.Initialize(m_gameData);
			GameProgress.instance = this;
			GameProgress.m_currentPlayer = null;
			GameProgress.ChangePlayer(string.Empty);
			DontDestroyOnLoad(this);
			EventManager.Connect(new EventManager.OnEvent<LoadLevelEvent>(ReceiveLoadingLevelEvent));
			HatchManager.onLogout += new Action(OnLogout);
			GameProgress.EnableAutoSave = true;
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<LoadLevelEvent>(ReceiveLoadingLevelEvent));
			HatchManager.onLogout -= new Action(OnLogout);
		}

		private void Update()
		{
			if (GameProgress.EnableAutoSave && GameProgress.m_data.ChangedSinceLastSave && GameProgress.m_lastSaveOk)
			{
				GameProgress.m_lastSaveOk = GameProgress.m_data.Save();
			}
		}

		private void OnLogout()
		{
			GameProgress.EnableAutoSave = false;
		}

		// The replay fixture and the SimHost start every attempt from a fresh save
		// folder. Reload drops the in-memory progress too, not only the files. It
		// deliberately sends no PlayerChangedEvent: thousands of attempts would
		// otherwise accumulate subscribers and re-enter code that expects one
		// player change per session.
		internal static void ReloadForReplay()
		{
			if (GameProgress.instance == null)
			{
				return;
			}
			GameProgress.m_currentPlayer = null;
			string path = "Progress.dat";
			string key = "56SA%FG42Dv5#4aG67f2";
			GameProgress.m_data = new SettingsData(Path.Combine(WPFPrefs.PersistentDataPath, path), true, key);
			GameProgress.m_data.Load();
			bool isNewGameProgress = !GameProgress.m_data.GetBool(ProgressKeys.GameProgressInitialized, false);
			if (isNewGameProgress)
			{
				GameProgress.InitializeGameProgressData();
			}
			GameProgress.instance.UpgradeDataFormatVersion(isNewGameProgress);
			GameProgress.Save();
			GameProgress.EnableAutoSave = true;
		}

		public static void ChangePlayer(string identifier = "")
		{
			if (GameProgress.m_currentPlayer != null && GameProgress.m_currentPlayer == identifier)
			{
				return;
			}
			bool playerChanged = GameProgress.m_currentPlayer == null || !GameProgress.m_currentPlayer.Equals(identifier);
			GameProgress.m_currentPlayer = identifier;
			string path = "Progress.dat";
			string key = "56SA%FG42Dv5#4aG67f2";
			if (!string.IsNullOrEmpty(GameProgress.m_currentPlayer))
			{
				path = string.Format("Progress_{0}.dat", GameProgress.m_currentPlayer);
				key = string.Format("{0}{1}", GameProgress.m_currentPlayer, "z9dD2wS2,h");
			}
			GameProgress.m_data = new SettingsData(Path.Combine(WPFPrefs.PersistentDataPath, path), true, key);
			GameProgress.m_data.Load();
			bool isNewGameProgress = false;
			if (!GameProgress.m_data.GetBool(ProgressKeys.GameProgressInitialized, false))
			{
				isNewGameProgress = true;
				GameProgress.InitializeGameProgressData();
			}
			GameProgress.instance.UpgradeDataFormatVersion(isNewGameProgress);
			if (playerChanged)
			{
				GameProgress.Save();
				EventManager.Send(new PlayerChangedEvent(GameProgress.m_currentPlayer));
			}
			GameProgress.EnableAutoSave = true;
		}

		public static void InitializeGameProgressData()
		{
			if (!GameProgress.GetRaceLevelUnlocked("R-1"))
			{
				GameProgress.SetRaceLevelUnlocked("R-1", true);
				GameProgress.SetButtonUnlockState("RaceLevelButton_R-1", GameProgress.ButtonUnlockState.Unlocked);
			}
			GameProgress.m_data.SetBool(ProgressKeys.GameProgressInitialized, true);
			GameProgress.m_data.SetString(ProgressKeys.InstallVersion, Singleton<BuildCustomizationLoader>.Instance.ApplicationVersion);
		}

		private void OnApplicationPause(bool paused)
		{
			if (paused)
			{
				GameProgress.m_lastSaveOk = GameProgress.m_data.Save();
			}
		}

		// Quitting with Cmd+Q or closing the window does not pause the app first on
		// desktop; flush pending progress here as well.
		private void OnApplicationQuit()
		{
			if (GameProgress.m_data != null && GameProgress.m_data.ChangedSinceLastSave)
			{
				GameProgress.m_lastSaveOk = GameProgress.m_data.Save();
			}
		}

		public static string GetInstallVersionString()
		{
			return GameProgress.GetString(ProgressKeys.InstallVersion, "1.8.0", GameProgress.Location.Local, null);
		}

		public static void SetFullVersionUnlocked(bool unlock)
		{
			GameProgress.m_data.SetBool(ProgressKeys.FullVersionUnlocked, unlock);
		}

		public static bool HasStarterPack()
		{
			return GameProgress.m_data.GetBool(ProgressKeys.StarterPack, false);
		}

		public static void SetStarterPack(bool unlock)
		{
			if (!GameProgress.GetPermanentBlueprint())
			{
				GameProgress.SetPermanentBlueprint(unlock);
			}
			if (unlock && !GameProgress.GetSandboxUnlocked("S-F"))
			{
				GameProgress.SetSandboxUnlocked("S-F", unlock);
				GameProgress.UnlockButton("EpisodeButtonSandbox");
			}
			GameProgress.m_data.SetBool(ProgressKeys.StarterPack, unlock);
		}

		public static bool GetFullVersionUnlocked()
		{
			return !Singleton<BuildCustomizationLoader>.Instance.IsContentLimited || GameProgress.m_data.GetBool(ProgressKeys.FullVersionUnlocked, false);
		}

		public static void SetLevelCompleted(string levelName)
		{
			GameProgress.m_data.SetInt(ProgressKeys.LevelCompleted(levelName), 1);
		}

		public static bool IsLevelCompleted(string levelName)
		{
			return GameProgress.m_data.GetInt(ProgressKeys.LevelCompleted(levelName), 0) == 1;
		}

		public static void SetShowRowUnlockStarEffect(int episodeIndex, int row, bool show)
		{
			GameProgress.m_data.SetBool(ProgressKeys.RowUnlockStarEffect(episodeIndex, row), show);
		}

		public static bool GetShowRowUnlockStarEffect(int episodeIndex, int row)
		{
			return GameProgress.m_data.GetBool(ProgressKeys.RowUnlockStarEffect(episodeIndex, row), false);
		}

		public static bool IsChallengeCompleted(string levelName, int challengeNumber)
		{
			return GameProgress.m_data.GetInt(ProgressKeys.Challenge(levelName, challengeNumber), 0) > 0;
		}

		public static void SetChallengeCompletedWithoutCoins(string levelName, int challengeNumber)
		{
			GameProgress.m_data.SetInt(ProgressKeys.Challenge(levelName, challengeNumber), 1);
		}

		public static void SetChallengeCompleted(string levelName, int challengeNumber, bool completed, bool snoutCoinsCollected = true)
		{
			bool isOdyssey = Singleton<BuildCustomizationLoader>.Instance.IsOdyssey;
			if (completed && !isOdyssey)
			{
				GameProgress.m_data.SetInt(ProgressKeys.Challenge(levelName, challengeNumber), (!snoutCoinsCollected) ? 1 : 2);
			}
			else if (completed && isOdyssey)
			{
				GameProgress.m_data.SetInt(ProgressKeys.Challenge(levelName, challengeNumber), 1);
			}
			else
			{
				GameProgress.m_data.SetInt(ProgressKeys.Challenge(levelName, challengeNumber), 0);
			}
		}

		public static void SetDoubleRewardStartTime(int serverTime)
		{
			GameProgress.m_data.SetInt(ProgressKeys.DoubleRewardStartTime, serverTime);
		}

		public static int GetDoubleRewardStartTime()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.DoubleRewardStartTime, -1);
		}

		// Cooldowns use the epoch clock so they survive restarting the game.
		public static bool IsDoubleRewardCooldownActive()
		{
			return GameProgress.GetInt(ProgressKeys.DoubleRewardCooldownUntil, 0, GameProgress.Location.Local, null) > GameProgress.EpochNow();
		}

		public static void StartDoubleRewardCooldown(int seconds)
		{
			GameProgress.SetInt(ProgressKeys.DoubleRewardCooldownUntil, GameProgress.EpochNow() + seconds, GameProgress.Location.Local);
		}

		public static bool IsExtraCoinsCooldownActive()
		{
			return GameProgress.GetInt(ProgressKeys.ExtraCoinsCooldownUntil, 0, GameProgress.Location.Local, null) > GameProgress.EpochNow();
		}

		public static void StartExtraCoinsCooldown(int seconds)
		{
			GameProgress.SetInt(ProgressKeys.ExtraCoinsCooldownUntil, GameProgress.EpochNow() + seconds, GameProgress.Location.Local);
		}

		public static bool IsFreeCrateCooldownActive()
		{
			return GameProgress.GetInt(ProgressKeys.FreeCrateCooldownUntil, 0, GameProgress.Location.Local, null) > GameProgress.EpochNow();
		}

		public static void StartFreeCrateCooldown(int seconds)
		{
			GameProgress.SetInt(ProgressKeys.FreeCrateCooldownUntil, GameProgress.EpochNow() + seconds, GameProgress.Location.Local);
		}

		private static int EpochNow()
		{
			return Singleton<TimeManager>.IsInstantiated() ? Singleton<TimeManager>.Instance.CurrentEpochTime : 0;
		}

		public static bool HasCollectedSnoutCoins(string levelName, int challengeNumber)
		{
			return GameProgress.m_data.GetInt(ProgressKeys.Challenge(levelName, challengeNumber), 0) >= 2;
		}

		public static bool IsEpisodeThreeStarred(string episode)
		{
			return GameProgress.m_data.GetBool(ProgressKeys.EpisodeThreeStarred(episode), false);
		}

		public static void SetEpisodeThreeStarred(string episode, bool completed)
		{
			GameProgress.m_data.SetBool(ProgressKeys.EpisodeThreeStarred(episode), completed);
		}

		public static void SetSandboxUnlocked(string sandboxIdentifier, bool unlocked)
		{
			GameProgress.m_data.SetBool(ProgressKeys.SandboxUnlocked(sandboxIdentifier), unlocked);
		}

		public static bool GetSandboxUnlocked(string sandboxIdentifier)
		{
			return GameProgress.m_data.GetBool(ProgressKeys.SandboxUnlocked(sandboxIdentifier), false);
		}

		public static void SetRaceLevelUnlocked(string levelIdentifier, bool unlocked)
		{
			GameProgress.m_data.SetBool(ProgressKeys.RaceLevelUnlocked(levelIdentifier), unlocked);
		}

		public static bool GetRaceLevelUnlocked(string levelIdentifier)
		{
			return GameProgress.m_data.GetBool(ProgressKeys.RaceLevelUnlocked(levelIdentifier), false);
		}

		public static void SetRaceLevelPartUnlocked(string levelIdentifier, ResourceId part, bool unlocked)
		{
			GameProgress.m_data.SetBool(ProgressKeys.RaceLevelPartUnlocked(levelIdentifier, LegacyPartIds.SaveName(part)), unlocked);
		}

		public static bool GetRaceLevelPartUnlocked(string levelIdentifier, ResourceId part)
		{
			return GameProgress.m_data.GetBool(ProgressKeys.RaceLevelPartUnlocked(levelIdentifier, LegacyPartIds.SaveName(part)), false);
		}

		public static void UnlockButton(string buttonId)
		{
			if (GameProgress.GetButtonUnlockState(buttonId) == GameProgress.ButtonUnlockState.Locked)
			{
				GameProgress.SetButtonUnlockState(buttonId, GameProgress.ButtonUnlockState.UnlockNow);
			}
		}

		public static void SetButtonUnlockState(string buttonId, ButtonUnlockState state)
		{
			GameProgress.m_data.SetInt(ProgressKeys.ButtonUnlockState(buttonId), (int)state);
		}

		public static ButtonUnlockState GetButtonUnlockState(string buttonId)
		{
			return (ButtonUnlockState)GameProgress.m_data.GetInt(ProgressKeys.ButtonUnlockState(buttonId), 0);
		}

		public static int GetTutorialBookOpenCount()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.TutorialBookOpenCount, 0);
		}

		public static void IncreaseTutorialBookOpenCount()
		{
			int openCount = GameProgress.GetTutorialBookOpenCount();
			openCount++;
			GameProgress.m_data.SetInt(ProgressKeys.TutorialBookOpenCount, openCount);
		}

		public static int GetTutorialBookLastOpenedPage()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.TutorialBookLastOpenedPage, 0);
		}

		public static void SetTutorialBookLastOpenedPage(int page)
		{
			GameProgress.m_data.SetInt(ProgressKeys.TutorialBookLastOpenedPage, page);
		}

		public static int GetTutorialBookFirstOpenedPage()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.TutorialBookFirstOpenedPage, 1000000);
		}

		public static void SetTutorialBookFirstOpenedPage(int page)
		{
			GameProgress.m_data.SetInt(ProgressKeys.TutorialBookFirstOpenedPage, page);
		}

		public static void AddSandboxStar(string levelName, string starName, bool snoutCoinsCollected = false)
		{
			string key = ProgressKeys.SandboxStar(levelName, starName);
			int starState = GameProgress.m_data.GetInt(key, 0);
			if (starState == 0)
			{
				GameProgress.m_data.SetInt(key, (!snoutCoinsCollected) ? 1 : 2);
				string starsKey = ProgressKeys.LevelStars(levelName);
				int starCount = GameProgress.m_data.GetInt(starsKey, 0);
				starCount++;
				GameProgress.m_data.SetInt(starsKey, starCount);
			}
			else if (starState == 1 && snoutCoinsCollected)
			{
				GameProgress.m_data.SetInt(key, 2);
			}
		}

		public static int GetSandboxStarCollectCount(string levelName, string starName)
		{
			string key = ProgressKeys.SandboxStar(levelName, starName);
			return GameProgress.m_data.GetInt(key, 0);
		}

		public static void AddPartBox(string levelName, string partBoxName)
		{
			string key = ProgressKeys.PartBoxCollected(levelName, partBoxName);
			if (GameProgress.m_data.GetInt(key, 0) == 0)
			{
				GameProgress.m_data.SetInt(key, 1);
				string partsKey = ProgressKeys.PartBoxesCollected(levelName);
				int partBoxCount = GameProgress.m_data.GetInt(partsKey, 0);
				GameProgress.m_data.SetInt(partsKey, partBoxCount + 1);
			}
		}

		public static bool HasSandboxStar(string levelName, string starName)
		{
			string key = ProgressKeys.SandboxStar(levelName, starName);
			return GameProgress.m_data.GetInt(key, 0) > 0;
		}

		public static bool HasPartBox(string levelName, string partBoxName)
		{
			string key = ProgressKeys.PartBoxCollected(levelName, partBoxName);
			return GameProgress.m_data.GetInt(key, 0) > 0;
		}

		public static int SandboxStarCount(string levelName)
		{
			string key = ProgressKeys.LevelStars(levelName);
			return GameProgress.m_data.GetInt(key, 0);
		}

		public static bool HasBestTime(string levelName)
		{
			return GameProgress.m_data.HasKey(ProgressKeys.BestTime(levelName));
		}

		public static void SetBestTime(string levelName, float time)
		{
			GameProgress.m_data.SetFloat(ProgressKeys.BestTime(levelName), time);
		}

		public static float GetBestTime(string levelName)
		{
			return GameProgress.m_data.GetFloat(ProgressKeys.BestTime(levelName), 10000f);
		}

		public static void AddSecretSkull()
		{
			string key = ProgressKeys.SkullsCollected;
			int skullCount = GameProgress.m_data.GetInt(key, 0);
			skullCount++;
			GameProgress.m_data.SetInt(key, skullCount);
		}

		public static int MaxSkullCount()
		{
			return 45;
		}

		public static int SecretSkullCount()
		{
			string key = ProgressKeys.SkullsCollected;
			return GameProgress.m_data.GetInt(key, 0);
		}

		public static void AddSecretStatue()
		{
			string key = ProgressKeys.StatuesFound;
			int statueCount = GameProgress.m_data.GetInt(key, 0);
			statueCount++;
			GameProgress.m_data.SetInt(key, statueCount);
		}


		public static int MaxStatueCount()
		{
			return 15;
		}

		public static int SecretStatueCount()
		{
			string key = ProgressKeys.StatuesFound;
			return GameProgress.m_data.GetInt(key, 0);
		}

		public static int BluePrintCount()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.BlueprintsAvailable, 0);
		}

		public static void SetBluePrintCount(int count)
		{
			GameProgress.m_data.SetInt(ProgressKeys.BlueprintsAvailable, count);
		}

		public static void AddBluePrints(int count)
		{
			int blueprintCount = GameProgress.m_data.GetInt(ProgressKeys.BlueprintsAvailable, 0);
			blueprintCount += count;
			GameProgress.m_data.SetInt(ProgressKeys.BlueprintsAvailable, blueprintCount);
		}

		public static int NightVisionCount()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.NightVisionsAvailable, 0);
		}

		public static void SetNightVisionCount(int count)
		{
			GameProgress.m_data.SetInt(ProgressKeys.NightVisionsAvailable, count);
		}

		public static void AddNightVision(int count)
		{
			int nightVisionCount = GameProgress.m_data.GetInt(ProgressKeys.NightVisionsAvailable, 0);
			nightVisionCount += count;
			GameProgress.m_data.SetInt(ProgressKeys.NightVisionsAvailable, nightVisionCount);
		}

		public static void SetPermanentBlueprint(bool unlock)
		{
			GameProgress.m_data.SetBool(ProgressKeys.PermanentBlueprint, unlock);
		}

		public static bool GetPermanentBlueprint()
		{
			return GameProgress.m_data.GetBool(ProgressKeys.PermanentBlueprint, false);
		}

		public static int SuperGlueCount()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.SuperGlueAvailable, 0);
		}

		public static void SetSuperGlueCount(int count)
		{
			GameProgress.m_data.SetInt(ProgressKeys.SuperGlueAvailable, count);
		}

		public static void AddSuperGlue(int count)
		{
			int superGlueCount = GameProgress.m_data.GetInt(ProgressKeys.SuperGlueAvailable, 0);
			superGlueCount += count;
			GameProgress.m_data.SetInt(ProgressKeys.SuperGlueAvailable, superGlueCount);
		}

		public static int SuperMagnetCount()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.SuperMagnetAvailable, 0);
		}

		public static void SetSuperMagnetCount(int count)
		{
			GameProgress.m_data.SetInt(ProgressKeys.SuperMagnetAvailable, count);
		}

		public static void AddSuperMagnet(int count)
		{
			int superMagnetCount = GameProgress.m_data.GetInt(ProgressKeys.SuperMagnetAvailable, 0);
			superMagnetCount += count;
			GameProgress.m_data.SetInt(ProgressKeys.SuperMagnetAvailable, superMagnetCount);
		}

		public static int TurboChargeCount()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.TurboChargeAvailable, 0);
		}

		public static void SetTurboChargeCount(int count)
		{
			GameProgress.m_data.SetInt(ProgressKeys.TurboChargeAvailable, count);
		}

		public static void AddTurboCharge(int count)
		{
			int turboChargeCount = GameProgress.m_data.GetInt(ProgressKeys.TurboChargeAvailable, 0);
			turboChargeCount += count;
			GameProgress.m_data.SetInt(ProgressKeys.TurboChargeAvailable, turboChargeCount);
		}

		public static int SnoutCoinCount()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.SnoutCoins, 0);
		}

		public static void SetSnoutCoinCount(int count)
		{
			GameProgress.m_data.SetInt(ProgressKeys.SnoutCoins, count);
		}

		public static void AddSnoutCoins(int count)
		{
			if (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				return;
			}
			int coinCount = GameProgress.m_data.GetInt(ProgressKeys.SnoutCoins, 0);
			coinCount += count;
			GameProgress.m_data.SetInt(ProgressKeys.SnoutCoins, coinCount);
		}

		public static bool UseSnoutCoins(int amount)
		{
			int coinCount = GameProgress.m_data.GetInt(ProgressKeys.SnoutCoins, 0);
			if (coinCount >= amount)
			{
				coinCount -= amount;
				GameProgress.m_data.SetInt(ProgressKeys.SnoutCoins, coinCount);
				return true;
			}
			return false;
		}

		public static int ScrapCount()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.Scrap, 0);
		}

		public static void SetScrapCount(int count)
		{
			GameProgress.m_data.SetInt(ProgressKeys.Scrap, count);
			if (GameProgress.OnScrapAmountChanged != null)
			{
				GameProgress.OnScrapAmountChanged();
			}
		}

		public static void AddScrap(int count)
		{
			int scrapAmount = GameProgress.m_data.GetInt(ProgressKeys.Scrap, 0);
			scrapAmount += count;
			GameProgress.m_data.SetInt(ProgressKeys.Scrap, scrapAmount);
			if (GameProgress.OnScrapAmountChanged != null)
			{
				GameProgress.OnScrapAmountChanged();
			}
		}

		public static bool UseScrap(int amount)
		{
			int scrapAmount = GameProgress.m_data.GetInt(ProgressKeys.Scrap, 0);
			if (scrapAmount >= amount)
			{
				scrapAmount -= amount;
				GameProgress.m_data.SetInt(ProgressKeys.Scrap, scrapAmount);
				if (GameProgress.OnScrapAmountChanged != null)
				{
					GameProgress.OnScrapAmountChanged();
				}
				return true;
			}
			return false;
		}

		public static int AncientPiggiesRevealed()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.AncientPigsRevealed, 0);
		}

		public static void AddAncientPiggiesRevealed(int count)
		{
			int revealedCount = GameProgress.m_data.GetInt(ProgressKeys.AncientPigsRevealed, 0);
			revealedCount += count;
			GameProgress.m_data.SetInt(ProgressKeys.AncientPigsRevealed, revealedCount);
		}

		public static int DessertCount(string dessertName)
		{
			return GameProgress.m_data.GetInt(ProgressKeys.Dessert(dessertName), 0);
		}

		public static void SetDessertCount(string dessertName, int count)
		{
			GameProgress.m_data.SetInt(ProgressKeys.Dessert(dessertName), count);
		}

		public static void EatDesserts(string dessertName, int count)
		{
			if (count > 0)
			{
				int availableDesserts = GameProgress.DessertCount(dessertName);
				int remainingDesserts = availableDesserts - count;
				if (remainingDesserts < 0)
				{
					remainingDesserts = 0;
					GameProgress.AddEatenDesserts(availableDesserts);
				}
				else
				{
					GameProgress.AddEatenDesserts(count);
				}
				GameProgress.SetDessertCount(dessertName, remainingDesserts);
			}
		}

		public static void AddDesserts(string dessertName, int count)
		{
			if (count > 0)
			{
				if (!GameProgress.m_data.GetBool(ProgressKeys.ChiefPigExploded, false))
				{
					GameProgress.m_data.SetBool(ProgressKeys.ChiefPigExploded, true);
				}
				int availableDesserts = GameProgress.DessertCount(dessertName);
				GameProgress.SetDessertCount(dessertName, availableDesserts + count);
				GameProgress.m_data.SetInt(ProgressKeys.TotalDessertCount, GameProgress.m_data.GetInt(ProgressKeys.TotalDessertCount, 0) + count);
			}
		}

		public static int EatenDessertsCount()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.EatenDessertsCount, 0);
		}

		private static void SetEatenDessertsCount(int count)
		{
			GameProgress.m_data.SetInt(ProgressKeys.EatenDessertsCount, count);
		}

		private static void AddEatenDesserts(int count)
		{
			int eatenDessertCount = GameProgress.EatenDessertsCount();
			GameProgress.SetEatenDessertsCount(eatenDessertCount + count);
			eatenDessertCount = GameProgress.m_data.GetInt(ProgressKeys.TotalDessertCount, 0);
			eatenDessertCount -= count;
			GameProgress.m_data.SetInt(ProgressKeys.TotalDessertCount, (eatenDessertCount >= 0) ? eatenDessertCount : 0);
		}

		public static int TotalDessertCount()
		{
			return GameProgress.m_data.GetInt(ProgressKeys.TotalDessertCount, 0);
		}

		public static int AddSandboxParts(ResourceId part, int count, bool showUnlockAnimations = true)
		{
			if (showUnlockAnimations)
			{
				GameProgress.m_data.AddToInt(ProgressKeys.SandboxPartsUnlocked(LegacyPartIds.SaveName(part)), count, int.MinValue, int.MaxValue);
			}
			return GameProgress.m_data.AddToInt(ProgressKeys.SandboxParts(LegacyPartIds.SaveName(part)), count, int.MinValue, int.MaxValue);
		}

		public static int AddSandboxParts(string levelName, ResourceId part, int count, bool showUnlockAnimations = true)
		{
			if (showUnlockAnimations)
			{
				GameProgress.m_data.AddToInt(ProgressKeys.LevelSandboxPartsUnlocked(levelName, LegacyPartIds.SaveName(part)), count, int.MinValue, int.MaxValue);
			}
			return GameProgress.m_data.AddToInt(ProgressKeys.LevelSandboxParts(levelName, LegacyPartIds.SaveName(part)), count, int.MinValue, int.MaxValue);
		}

		public static int GetSandboxPartCount(ResourceId part)
		{
			return GameProgress.m_data.GetInt(ProgressKeys.SandboxParts(LegacyPartIds.SaveName(part)), 0);
		}

		public static int GetSandboxPartCount(string levelName, ResourceId part)
		{
			string key = ProgressKeys.LevelSandboxParts(levelName, LegacyPartIds.SaveName(part));
			return GameProgress.m_data.GetInt(key, 0);
		}

		public static int GetUnlockedSandboxPartCount(ResourceId part)
		{
			return GameProgress.m_data.GetInt(ProgressKeys.SandboxPartsUnlocked(LegacyPartIds.SaveName(part)), 0);
		}

		public static int GetUnlockedSandboxPartCount(string levelName, ResourceId part)
		{
			string key = ProgressKeys.LevelSandboxPartsUnlocked(levelName, LegacyPartIds.SaveName(part));
			return GameProgress.m_data.GetInt(key, 0);
		}

		public static void SetUnlockedSandboxPartCount(ResourceId part, int count)
		{
			GameProgress.m_data.SetInt(ProgressKeys.SandboxPartsUnlocked(LegacyPartIds.SaveName(part)), count);
		}

		public static void SetUnlockedSandboxPartCount(string levelName, ResourceId part, int count)
		{
			string key = ProgressKeys.LevelSandboxPartsUnlocked(levelName, LegacyPartIds.SaveName(part));
			GameProgress.m_data.SetInt(key, count);
		}

		// The overloads that take the enum name the keys of MAX, which has no
		// ID: the cheat menu's "Unlimited sandbox parts" tops up every enum
		// value, MAX included (part_MAX), and the save operation trace of the
		// part samples reads them for every value. Callers that still hold the
		// enum (LevelManager and BaseGameMode until I2-5f, the physics replay)
		// use them too; for a value with a row they build the ID overload's key.
		public static int AddSandboxParts(BasePart.PartType part, int count, bool showUnlockAnimations = true)
		{
			if (showUnlockAnimations)
			{
				GameProgress.m_data.AddToInt(ProgressKeys.SandboxPartsUnlocked(LegacyPartIds.SaveName(part)), count, int.MinValue, int.MaxValue);
			}
			return GameProgress.m_data.AddToInt(ProgressKeys.SandboxParts(LegacyPartIds.SaveName(part)), count, int.MinValue, int.MaxValue);
		}

		public static int AddSandboxParts(string levelName, BasePart.PartType part, int count, bool showUnlockAnimations = true)
		{
			if (showUnlockAnimations)
			{
				GameProgress.m_data.AddToInt(ProgressKeys.LevelSandboxPartsUnlocked(levelName, LegacyPartIds.SaveName(part)), count, int.MinValue, int.MaxValue);
			}
			return GameProgress.m_data.AddToInt(ProgressKeys.LevelSandboxParts(levelName, LegacyPartIds.SaveName(part)), count, int.MinValue, int.MaxValue);
		}

		public static int GetSandboxPartCount(BasePart.PartType part)
		{
			return GameProgress.m_data.GetInt(ProgressKeys.SandboxParts(LegacyPartIds.SaveName(part)), 0);
		}

		public static int GetSandboxPartCount(string levelName, BasePart.PartType part)
		{
			string key = ProgressKeys.LevelSandboxParts(levelName, LegacyPartIds.SaveName(part));
			return GameProgress.m_data.GetInt(key, 0);
		}

		public static int GetUnlockedSandboxPartCount(BasePart.PartType part)
		{
			return GameProgress.m_data.GetInt(ProgressKeys.SandboxPartsUnlocked(LegacyPartIds.SaveName(part)), 0);
		}

		public static int GetUnlockedSandboxPartCount(string levelName, BasePart.PartType part)
		{
			string key = ProgressKeys.LevelSandboxPartsUnlocked(levelName, LegacyPartIds.SaveName(part));
			return GameProgress.m_data.GetInt(key, 0);
		}

		public static int GetRaceLevelUnlockedStars()
		{
			string key = ProgressKeys.RaceLevelUnlockedStars;
			return GameProgress.m_data.GetInt(key, 0);
		}

		public static void SetRaceLevelUnlockedStars(int value)
		{
			string key = ProgressKeys.RaceLevelUnlockedStars;
			GameProgress.m_data.SetInt(key, value);
		}

		public static void AddRaceLevelUnlockedStars(int value)
		{
			string key = ProgressKeys.RaceLevelUnlockedStars;
			int currentStars = GameProgress.m_data.GetInt(key, 0);
			GameProgress.m_data.SetInt(key, currentStars + value);
		}

		public static bool AllLevelsUnlocked()
		{
			return GameProgress.m_data.GetBool(ProgressKeys.UnlockAllLevels, false);
		}

		public static bool AllFreeLevelsUnlocked()
		{
			return GameProgress.m_data.GetBool(ProgressKeys.UnlockAllFreeLevels, false);
		}

		[SaveKeySource]
		public static string[] GetTimerIds()
		{
			string serializedIds = GameProgress.m_data.GetString(ProgressKeys.TimerIds, string.Empty);
			if (string.IsNullOrEmpty(serializedIds))
			{
				return new string[0];
			}
			return serializedIds.Split(new char[]
			{
				','
			});
		}

		public static void SetTimerIds([SaveKey] string[] ids)
		{
			StringBuilder stringBuilder = new StringBuilder();
			for (int i = 0; i < ids.Length; i++)
			{
				stringBuilder.Append(ids[i]);
				if (i < ids.Length - 1)
				{
					stringBuilder.Append(',');
				}
			}
			GameProgress.m_data.SetString(ProgressKeys.TimerIds, stringBuilder.ToString());
		}

		// Timer data is always a date in seconds. Only the four value types the
		// save format has tags for can be stored, so this is not generic. The
		// date was the only value TimeManager ever stored per timer, so the
		// value name is part of the key (ProgressKeys.TimerDate).
		public static int GetTimerData([SaveKey] string timerId)
		{
			return GameProgress.m_data.GetInt(ProgressKeys.TimerDate(timerId), 0);
		}

		public static void SetTimerData([SaveKey] string timerId, int value)
		{
			GameProgress.m_data.SetInt(ProgressKeys.TimerDate(timerId), value);
		}

		public static void RemoveTimerData([SaveKey] string timerId)
		{
			GameProgress.m_data.DeleteKey(ProgressKeys.TimerDate(timerId));
		}

		public static void SetInt([SaveKey] string key, int value, Location location = GameProgress.Location.Local)
		{
			if ((location & GameProgress.Location.Local) == GameProgress.Location.Local)
			{
				GameProgress.m_data.SetInt(key, value);
			}
		}

		public static int GetInt([SaveKey] string key, int defaultValue = 0, Location location = GameProgress.Location.Local, Action<int> response = null)
		{
			int storedValue = GameProgress.m_data.GetInt(key, defaultValue);
			if (response != null)
			{
				response(storedValue);
			}
			return storedValue;
		}

		public static void SetFloat([SaveKey] string key, float value, Location location = GameProgress.Location.Local)
		{
			GameProgress.m_data.SetFloat(key, value);
		}

		public static float GetFloat([SaveKey] string key, float defaultValue = 0f, Location location = GameProgress.Location.Local, Action<float> response = null)
		{
			float storedValue = GameProgress.m_data.GetFloat(key, defaultValue);
			if (response != null)
			{
				response(storedValue);
			}
			return storedValue;
		}

		public static void SetString([SaveKey] string key, string value, Location location = GameProgress.Location.Local)
		{
			GameProgress.m_data.SetString(key, value);
		}

		public static string GetString([SaveKey] string key, string defaultValue = "", Location location = GameProgress.Location.Local, Action<string> response = null)
		{
			string storedValue = GameProgress.m_data.GetString(key, defaultValue);
			if (response != null)
			{
				response(storedValue);
			}
			return storedValue;
		}

		public static void SetBool([SaveKey] string key, bool value, Location location = GameProgress.Location.Local)
		{
			GameProgress.m_data.SetBool(key, value);
		}

		public static bool GetBool([SaveKey] string key, bool defaultValue = false, Location location = GameProgress.Location.Local, Action<bool> response = null)
		{
			bool storedValue = GameProgress.m_data.GetBool(key, defaultValue);
			if (response != null)
			{
				response(storedValue);
			}
			return storedValue;
		}

		public static bool HasKey([SaveKey] string key, Location location = GameProgress.Location.Local, Action<bool> response = null)
		{
			bool exists = GameProgress.m_data.HasKey(key);
			if (response != null)
			{
				response(exists);
			}
			return exists;
		}

		public static void DeleteKey([SaveKey] string key, Location location = GameProgress.Location.Local)
		{
			GameProgress.m_data.DeleteKey(key);
		}

		public static void DeleteAll()
		{
			GameProgress.m_data.DeleteAll();
		}

		public static void Save()
		{
			GameProgress.m_lastSaveOk = GameProgress.m_data.Save();
		}

		public static void Load()
		{
			GameProgress.m_data.Load();
		}

		private void UpgradeDataFormatVersion(bool isNewGameProgress = false)
		{
			int formatVersion = GameProgress.GetInt(ProgressKeys.DataFormatVersion, 1, GameProgress.Location.Local, null);
			if (formatVersion == 1)
			{
				for (int i = 1; i <= 4; i++)
				{
					if (GameProgress.m_data.GetBool(ProgressKeys.SandboxUnlocked(i.ToString()), false))
					{
						GameProgress.m_data.SetBool(ProgressKeys.NumberedSandboxUnlocked(i.ToString()), true);
						GameProgress.m_data.DeleteKey(ProgressKeys.SandboxUnlocked(i.ToString()));
					}
					if (GameProgress.GetButtonUnlockState("SandboxLevelButton_" + i.ToString()) == GameProgress.ButtonUnlockState.Unlocked)
					{
						GameProgress.SetButtonUnlockState("SandboxLevelButton_S-" + i.ToString(), GameProgress.ButtonUnlockState.Unlocked);
						GameProgress.m_data.DeleteKey(ProgressKeys.LegacySandboxButtonUnlockState(i.ToString()));
					}
				}
				formatVersion = 2;
				GameProgress.SetInt(ProgressKeys.DataFormatVersion, formatVersion, GameProgress.Location.Local);
			}
			if (formatVersion == 2)
			{
				UserSettings.SetInt(SettingsKeys.Episode2LevelSelectionActivePage, 0);
				formatVersion = 3;
				GameProgress.SetInt(ProgressKeys.DataFormatVersion, formatVersion, GameProgress.Location.Local);
			}
			if (formatVersion == 3)
			{
				formatVersion = 4;
				GameProgress.SetInt(ProgressKeys.DataFormatVersion, formatVersion, GameProgress.Location.Local);
			}
			if (formatVersion == 4)
			{
				try
				{
					for (int upgradeEpisodeIndex = 0; upgradeEpisodeIndex < 6; upgradeEpisodeIndex++)
					{
						List<string> levelNames = LevelInfo.GetLevelNames(upgradeEpisodeIndex);
						for (int upgradeLevelIndex = 0; upgradeLevelIndex < levelNames.Count; upgradeLevelIndex++)
						{
							if (GameProgress.m_data.GetBool(ProgressKeys.Challenge(levelNames[upgradeLevelIndex], 1), false))
							{
								GameProgress.m_data.DeleteKey(ProgressKeys.Challenge(levelNames[upgradeLevelIndex], 1));
								GameProgress.m_data.SetInt(ProgressKeys.Challenge(levelNames[upgradeLevelIndex], 1), 1);
							}
							if (GameProgress.m_data.GetBool(ProgressKeys.Challenge(levelNames[upgradeLevelIndex], 2), false))
							{
								GameProgress.m_data.DeleteKey(ProgressKeys.Challenge(levelNames[upgradeLevelIndex], 2));
								GameProgress.m_data.SetInt(ProgressKeys.Challenge(levelNames[upgradeLevelIndex], 2), 1);
							}
						}
					}
					foreach (LevelDefinition level in LevelRegistry.LevelsOf(LevelRegistry.Race))
					{
						string sceneName = level.SceneName();
						if (GameProgress.m_data.GetBool(ProgressKeys.Challenge(sceneName, 1), false))
						{
							GameProgress.m_data.DeleteKey(ProgressKeys.Challenge(sceneName, 1));
							GameProgress.m_data.SetInt(ProgressKeys.Challenge(sceneName, 1), 1);
						}
						if (GameProgress.m_data.GetBool(ProgressKeys.Challenge(sceneName, 2), false))
						{
							GameProgress.m_data.DeleteKey(ProgressKeys.Challenge(sceneName, 2));
							GameProgress.m_data.SetInt(ProgressKeys.Challenge(sceneName, 2), 1);
						}
					}
				}
				catch
				{
				}
				formatVersion = 5;
				GameProgress.SetInt(ProgressKeys.DataFormatVersion, formatVersion, GameProgress.Location.Local);
			}
			if (formatVersion == 5)
			{
				int[] normalLevelStarCounts = new int[3];
				int[] jokerLevelStarCounts = new int[3];
				int sandboxStarCount = 0;
				int episodeIndex = 0;
				int skullCount = GameProgress.SecretSkullCount();
				int statueCount = GameProgress.SecretStatueCount();
				foreach (EpisodeDefinition episode in LevelRegistry.MainEpisodes)
				{
					int levelIndex = 0;
					foreach (LevelDefinition level in LevelRegistry.LevelsOf(episode))
					{
						int levelStarCount = GameProgress.GetInt(ProgressKeys.LevelStars(level.SceneName()), 0, GameProgress.Location.Local, null);
						bool isJokerLevel = LevelInfo.IsStarLevel(episodeIndex, levelIndex);
						for (int starIndex = 0; starIndex < Mathf.Clamp(levelStarCount, 0, 3); starIndex++)
						{
							if (isJokerLevel)
							{
								jokerLevelStarCounts[starIndex]++;
							}
							else
							{
								normalLevelStarCounts[starIndex]++;
							}
						}
						levelIndex++;
					}
					episodeIndex++;
				}
				foreach (LevelDefinition sandbox in LevelRegistry.LevelsOf(LevelRegistry.Sandbox))
				{
					sandboxStarCount += GameProgress.GetInt(ProgressKeys.LevelStars(sandbox.SceneName()), 0, GameProgress.Location.Local, null);
				}
				foreach (LevelDefinition raceLevel in LevelRegistry.LevelsOf(LevelRegistry.Race))
				{
					int raceStarCount = GameProgress.GetInt(ProgressKeys.LevelStars(raceLevel.SceneName()), 0, GameProgress.Location.Local, null);
					for (int raceStarIndex = 0; raceStarIndex < Mathf.Clamp(raceStarCount, 0, 3); raceStarIndex++)
					{
						normalLevelStarCounts[raceStarIndex]++;
					}
				}
				Dictionary<PlayerProgress.ExperienceType, int> experienceByType = new Dictionary<PlayerProgress.ExperienceType, int>();
				int normalLevelTypeOffset = 0;
				int jokerLevelTypeOffset = 3;
				for (int experienceTypeIndex = 0; experienceTypeIndex < 3; experienceTypeIndex++)
				{
					if (normalLevelStarCounts[experienceTypeIndex] > 0)
					{
						experienceByType.Add((PlayerProgress.ExperienceType)(normalLevelTypeOffset + experienceTypeIndex), normalLevelStarCounts[experienceTypeIndex]);
					}
					if (jokerLevelStarCounts[experienceTypeIndex] > 0)
					{
						experienceByType.Add((PlayerProgress.ExperienceType)(jokerLevelTypeOffset + experienceTypeIndex), jokerLevelStarCounts[experienceTypeIndex]);
					}
				}
				if (sandboxStarCount > 0)
				{
					experienceByType.Add(PlayerProgress.ExperienceType.StarBoxCollectedSandbox, sandboxStarCount);
				}
				if (skullCount > 0)
				{
					experienceByType.Add(PlayerProgress.ExperienceType.HiddenSkullFound, skullCount);
					if (skullCount >= GameProgress.MaxSkullCount())
					{
						experienceByType.Add(PlayerProgress.ExperienceType.AllHiddenSkullsFound, 1);
					}
				}
				if (statueCount > 0)
				{
					experienceByType.Add(PlayerProgress.ExperienceType.HiddenStatueFound, statueCount);
					if (skullCount >= GameProgress.MaxStatueCount())
					{
						experienceByType.Add(PlayerProgress.ExperienceType.AllHiddenStatuesFound, 1);
					}
				}
				PlayerProgress.AddPendingExperience(experienceByType);
				formatVersion = 6;
				GameProgress.SetInt(ProgressKeys.DataFormatVersion, formatVersion, GameProgress.Location.Local);
			}
			GameProgress.SetString(ProgressKeys.LastKnownVersion, Singleton<BuildCustomizationLoader>.Instance.ApplicationVersion, GameProgress.Location.Local);
		}

		public static string GetLastKnownVersionString()
		{
			return GameProgress.GetString(ProgressKeys.LastKnownVersion, "1.8.0", GameProgress.Location.Local, null);
		}

		public static int GetAllStars()
		{
			int totalStars = 0;
			foreach (EpisodeDefinition episode in LevelRegistry.MainEpisodes)
			{
				foreach (LevelDefinition level in LevelRegistry.LevelsOf(episode))
				{
					totalStars += GameProgress.m_data.GetInt(ProgressKeys.LevelStars(level.SceneName()), 0);
				}
			}
			foreach (LevelDefinition sandbox in LevelRegistry.LevelsOf(LevelRegistry.Sandbox))
			{
				totalStars += GameProgress.m_data.GetInt(ProgressKeys.LevelStars(sandbox.SceneName()), 0);
			}
			foreach (LevelDefinition raceLevel in LevelRegistry.LevelsOf(LevelRegistry.Race))
			{
				totalStars += GameProgress.m_data.GetInt(ProgressKeys.LevelStars(raceLevel.SceneName()), 0);
			}
			return totalStars;
		}

		private void ReceiveLoadingLevelEvent(LoadLevelEvent data)
		{
			if (data.nextGameState == GameManager.GameState.Level)
			{
				GameProgress.m_data.BackupData();
			}
		}

		public static int ExperienceGiven(PlayerProgress.ExperienceType expType, string identifier = "")
		{
			return GameProgress.m_data.GetInt(ProgressKeys.ExperienceGiven(ExperienceSaveNames.Of(expType), identifier), 0);
		}

		public static void ReportExperienceGiven(PlayerProgress.ExperienceType expType, string identifier = "")
		{
			string key = ProgressKeys.ExperienceGiven(ExperienceSaveNames.Of(expType), identifier);
			int givenCount = GameProgress.m_data.GetInt(key, 0);
			GameProgress.m_data.SetInt(key, givenCount + 1);
		}

		public static void SetMinimumLockedLevel(int episode, int level)
		{
			GameProgress.m_data.SetInt(ProgressKeys.MinimumLockedLevel(episode), level);
		}

		public static int GetMinimumLockedLevel(int episode)
		{
			return GameProgress.m_data.GetInt(ProgressKeys.MinimumLockedLevel(episode), 6);
		}

		public static int GetLootcrateAmount(LootCrateType crateType)
		{
			return GameProgress.m_data.GetInt(ProgressKeys.CrateAmount(LootCrateSaveNames.Of(crateType)), 0);
		}

		public static void AddLootcrate(LootCrateType crateType, int amount = 1)
		{
			GameProgress.m_data.AddToInt(ProgressKeys.CrateAmount(LootCrateSaveNames.Of(crateType)), amount, int.MinValue, int.MaxValue);
		}

		public static void RemoveLootcrate(LootCrateType crateType)
		{
			GameProgress.m_data.AddToInt(ProgressKeys.CrateAmount(LootCrateSaveNames.Of(crateType)), -1, 0, int.MaxValue);
		}

		public static Action OnScrapAmountChanged;

		public static Action OnProgressSaved;

		[SerializeField]
		private GameData m_gameData;

		private static GameProgress instance;

		private static SettingsData m_data;

		private static string m_currentPlayer;

		private static bool m_lastSaveOk = true;

		[Flags]
		public enum Location
		{
			Local = 1,
			Hatch = 2
		}

		public enum ButtonUnlockState
		{
			Locked,
			Unlocked,
			UnlockNow
		}
	}
}
