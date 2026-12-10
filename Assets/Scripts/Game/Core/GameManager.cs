using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Core
{
	public class GameManager : Singleton<GameManager>
	{
		public GameData gameData
		{
			get
			{
				return m_gameData;
			}
		}

		public static bool Initialized
		{
			get
			{
				return Singleton<GameManager>.instance != null && Singleton<GameManager>.instance.m_gameData != null;
			}
		}

		public bool IsInGame()
		{
			return m_gameState == GameManager.GameState.Level;
		}

		public GameState GetPrevGameState()
		{
			return m_prevGameState;
		}

		public GameState GetGameState()
		{
			return m_gameState;
		}

		public EpisodeType CurrentEpisodeType
		{
			get
			{
				return m_currentEpisodeType;
			}
		}

		public string CurrentEpisode
		{
			get
			{
				return m_currentEpisode;
			}
		}

		public int CurrentEpisodeIndex
		{
			get
			{
				return m_currentEpisodeIndex;
			}
		}

		public int CurrentLevel
		{
			get
			{
				return m_currentLevel;
			}
		}

		/// <summary>
		/// The resource ID of the level last set as current (the level and
		/// episode definitions note, I3 D1), or <see cref="ResourceId.None" />
		/// when that level's scene is not one of the game's own levels.
		/// </summary>
		public ResourceId CurrentLevelId
		{
			get
			{
				return m_currentLevelId;
			}
		}

		public string CurrentLevelLabel
		{
			get
			{
				if (m_currentEpisodeType == GameManager.EpisodeType.Normal)
				{
					return LevelSelector.DifferentiatedLevelLabel(m_currentLevel);
				}
				if (m_currentEpisodeType == GameManager.EpisodeType.Sandbox)
				{
					return m_currentSandboxIdentifier.Substring(2);
				}
				if (m_currentEpisodeType == GameManager.EpisodeType.Race)
				{
					return m_currentRaceLevelIdentifier.Substring(2);
				}
				return "X";
			}
		}

		public string CurrentEpisodeLabel
		{
			get
			{
				if (m_currentEpisodeType == GameManager.EpisodeType.Normal)
				{
					for (int episodeIndex = 0; episodeIndex < m_gameData.m_episodeLevels.Count; episodeIndex++)
					{
						if (m_gameData.m_episodeLevels[episodeIndex].Name == m_currentEpisode)
						{
							return m_gameData.m_episodeLevels[episodeIndex].Label;
						}
					}
				}
				else
				{
					if (m_currentEpisodeType == GameManager.EpisodeType.Sandbox)
					{
						return "S";
					}
					if (m_currentEpisodeType == GameManager.EpisodeType.Race)
					{
						return "R";
					}
				}
				return "X";
			}
		}

		public string CurrentLevelIdentifier
		{
			get
			{
				string identifier = string.Empty;
				try
				{
					if (m_gameState == GameManager.GameState.CakeRaceMenu)
					{
						identifier = "CakeRaceMenu";
					}
					else if (m_gameState == GameManager.GameState.WorkShop)
					{
						identifier = "WorkShop";
					}
					else if (m_gameState == GameManager.GameState.KingPigFeeding)
					{
						identifier = "Feed";
					}
					else if (m_currentEpisodeType == GameManager.EpisodeType.Normal)
					{
						identifier = CurrentEpisodeLabel + "-" + CurrentLevelLabel;
					}
					else if (m_currentEpisodeType == GameManager.EpisodeType.Sandbox)
					{
						if (m_gameState == GameManager.GameState.Level)
						{
							identifier = m_currentSandboxIdentifier;
						}
						else
						{
							identifier = m_currentEpisode;
						}
					}
					else if (m_currentEpisodeType == GameManager.EpisodeType.Race)
					{
						identifier = m_currentRaceLevelIdentifier;
					}
					else
					{
						identifier = SceneManager.GetActiveScene().name;
					}
				}
				catch
				{
					identifier = SceneManager.GetActiveScene().name;
				}
				return (!string.IsNullOrEmpty(identifier)) ? identifier : "none";
			}
		}

		public string CurrentSceneName
		{
			get
			{
				if (m_gameState == GameManager.GameState.Level)
				{
					return m_currentLevelName;
				}
				return SceneManager.GetActiveScene().name;
			}
		}

		public string ScreenFlurryIdentifier
		{
			get
			{
				if (m_gameState == GameManager.GameState.Level)
				{
					return CurrentLevelIdentifier;
				}
				if (m_gameState == GameManager.GameState.LevelSelection)
				{
					int pageIndex = 0;
					GameObject levelSelectorObject = GameObject.Find("LevelSelector");
					if (levelSelectorObject)
					{
						pageIndex = levelSelectorObject.GetComponent<LevelSelector>().CurrentPage;
					}
					string flurryPrefix = string.Empty;
					if (m_currentEpisodeType == GameManager.EpisodeType.Normal)
					{
						flurryPrefix = m_gameData.m_episodeLevels[m_currentEpisodeIndex].FlurryID;
					}
					else if (m_currentEpisodeType == GameManager.EpisodeType.Sandbox)
					{
						flurryPrefix = "SB";
					}
					else if (m_currentEpisodeType == GameManager.EpisodeType.Race)
					{
						flurryPrefix = "Race";
					}
					return string.Concat(new object[]
					{
						flurryPrefix,
						" ",
						pageIndex,
						"/3"
					});
				}
				return GetGameState().ToString();
			}
		}

		public bool OverrideInFlightMusic
		{
			get
			{
				return m_gameData.m_episodeLevels[m_currentEpisodeIndex].OverrideInFlightMusic;
			}
		}

		public GameObject OverriddenInFlightMusic
		{
			get
			{
				if (m_currentEpisodeType == GameManager.EpisodeType.Normal)
				{
					return m_gameData.m_episodeLevels[m_currentEpisodeIndex].InFlightMusic;
				}
				return m_gameData.commonAudioCollection.InFlightMusic;
			}
		}

		public bool OverrideBuildMusic
		{
			get
			{
				return m_gameData.m_episodeLevels[m_currentEpisodeIndex].OverrideBuildMusic;
			}
		}

		public GameObject OverriddenBuildMusic
		{
			get
			{
				if (m_currentEpisodeType == GameManager.EpisodeType.Normal)
				{
					return m_gameData.m_episodeLevels[m_currentEpisodeIndex].BuildingMusic;
				}
				return m_gameData.commonAudioCollection.BuildMusic;
			}
		}

		public string OpeningCutscene
		{
			get
			{
				return m_openingCutscene;
			}
		}

		public string EndingCutscene
		{
			get
			{
				return m_endingCutscene;
			}
		}

		public string MidCutscene
		{
			get
			{
				return m_midCutscene;
			}
		}

		public bool IsCutsceneStartedFromLevelSelection
		{
			get
			{
				return m_isCutsceneStartedFromLevelSelection;
			}
		}

		public int LevelCount
		{
			get
			{
				return m_levels.Count;
			}
		}

		private void OnSceneLoaded(Scene scene, LoadSceneMode loadSceneMode)
		{
			if (m_openLevel)
			{
				LoadLevel(m_openLevelIndex);
				m_openLevel = false;
			}
		}

		public string SandboxToOpenForCurrentLevel
		{
			get
			{
				foreach (LevelRewardData.SandboxUnlock sandboxUnlock in m_levelRewardData.SandboxUnlocks)
				{
					if (sandboxUnlock.LevelIdentifier == CurrentLevelIdentifier)
					{
						return sandboxUnlock.SandboxIdentifier;
					}
				}
				return string.Empty;
			}
		}

		public bool IsNextPageComingSoon()
		{
			return (CurrentLevel + 1 == 14 && m_pagesComingSoonBitmask > 0) || (CurrentLevel + 1 == 29 && m_pagesComingSoonBitmask > 1);
		}

		public void SetLoadingLevelGameState(GameState state)
		{
			m_loadingLevelGameState = state;
			GameObject notifierObject = new GameObject();
			notifierObject.AddComponent<LevelUnloadNotifier>();
		}

		public void OpenEpisode(LevelSelector episodeLevels)
		{
			m_currentEpisode = SceneManager.GetActiveScene().name;
			m_currentEpisodeType = GameManager.EpisodeType.Normal;
			m_currentEpisodeIndex = episodeLevels.EpisodeIndex;
			m_openingCutscene = episodeLevels.OpeningCutscene;
			m_midCutscene = episodeLevels.MidCutscene;
			m_endingCutscene = episodeLevels.EndingCutscene;
			m_levels = new List<EpisodeLevelInfo>(episodeLevels.Levels);
			m_starlevelLimits = new List<int>(episodeLevels.StarLevelLimits);
			m_pagesComingSoonBitmask = Convert.ToInt32(episodeLevels.m_pageTwoComingSoon) + Convert.ToInt32(episodeLevels.m_pageThreeComingSoon);
		}

		public void OpenSandboxEpisode(SandboxSelector sandboxLevels)
		{
			m_currentEpisode = SceneManager.GetActiveScene().name;
			m_sandboxSelector = sandboxLevels;
			m_currentEpisodeType = GameManager.EpisodeType.Sandbox;
		}

		public void OpenRaceEpisode(RaceLevelSelector raceLevels)
		{
			m_currentEpisode = SceneManager.GetActiveScene().name;
			m_currentEpisodeType = GameManager.EpisodeType.Race;
		}

		public void CloseEpisode()
		{
			m_currentEpisode = null;
			m_levels.Clear();
		}

		public void OnLevelUnloading()
		{
			if (m_loadingLevelGameState != GameManager.GameState.Undefined)
			{
				m_prevGameState = m_gameState;
				m_gameState = m_loadingLevelGameState;
				m_loadingLevelGameState = GameManager.GameState.Undefined;
			}
		}

		public void LoadMainMenu(bool showLoadingScreen)
		{
			Singleton<Loader>.Instance.LoadLevel("MainMenu", GameManager.GameState.MainMenu, showLoadingScreen, true);
		}

		public void LoadKingPigFeed(bool showLoadingScreen)
		{
			Singleton<Loader>.Instance.LoadLevel("KingPigFeed", GameManager.GameState.KingPigFeeding, showLoadingScreen, true);
		}

		public void LoadWorkshop(bool showLoadingScreen)
		{
			Singleton<Loader>.Instance.LoadLevel("Workshop", GameManager.GameState.WorkShop, showLoadingScreen, true);
		}

		public int NextLevel()
		{
			int nextLevel = m_currentLevel;
			if (m_currentLevel < m_levels.Count - 1 && m_levels[m_currentLevel + 1] == GetCurrentRowJokerLevel())
			{
				nextLevel++;
			}
			if (m_currentLevel < m_levels.Count - 1)
			{
				nextLevel++;
			}
			return nextLevel;
		}

		public void LoadNextLevel()
		{
			if (m_currentEpisodeType == GameManager.EpisodeType.Race)
			{
				LoadRaceLevel(NextRaceLevel());
				return;
			}
			int nextLevel = NextLevel();
			bool nextUnlocked = LevelInfo.IsLevelUnlocked(CurrentEpisodeIndex, nextLevel);
			bool unlockAllowed = true;
			bool nextPageComingSoon = false;
			bool startsNewPage = nextLevel % 5 == 0;
			int pageStartLevel = nextLevel / 5;
			bool pageStartUnlocked = LevelInfo.IsLevelUnlocked(CurrentEpisodeIndex, pageStartLevel * 5);
			if (startsNewPage && !pageStartUnlocked)
			{
				EventManager.Send(new UIEvent(UIEvent.Type.LevelSelection));
			}
			else if (LevelInfo.IsContentLimited(CurrentEpisodeIndex, nextLevel) && Singleton<BuildCustomizationLoader>.Instance.IsChina && GameProgress.GetInt(ProgressKeys.LevelStars(Singleton<GameManager>.Instance.CurrentSceneName), 0, GameProgress.Location.Local, null) != 3 && GameProgress.GetInt(ProgressKeys.LevelStars(Singleton<GameManager>.Instance.CurrentSceneName), 0, GameProgress.Location.Local, null) != 0)
			{
				LevelInfo.DisplayContentLimitNotification();
				GameProgress.SetBool(ProgressKeys.ShowContentLimitPopup, true, GameProgress.Location.Local);
				EventManager.Send(new UIEvent(UIEvent.Type.LevelSelection));
			}
			else if (nextPageComingSoon && !unlockAllowed && nextUnlocked)
			{
				EventManager.Send(new UIEvent(UIEvent.Type.LevelSelection));
			}
			else
			{
				if (Singleton<BuildCustomizationLoader>.Instance.IsChina && GameProgress.GetInt(ProgressKeys.LevelStars(Singleton<GameManager>.Instance.CurrentSceneName), 0, GameProgress.Location.Local, null) == 3 && GameProgress.GetMinimumLockedLevel(CurrentEpisodeIndex) <= CurrentLevel + 1)
				{
					GameProgress.SetMinimumLockedLevel(CurrentEpisodeIndex, GameProgress.GetMinimumLockedLevel(CurrentEpisodeIndex) + 1);
				}
				LoadLevel(nextLevel);
			}
			if (m_currentEpisode != string.Empty)
			{
				int pageIndex = m_currentLevel / 15;
				int rowIndex = m_currentLevel / 5;
				if (rowIndex % 3 == 2 && m_currentLevel % 5 == 3 && !unlockAllowed)
				{
					pageIndex++;
				}
				UserSettings.SetInt(SettingsKeys.ActivePage(m_currentEpisode), pageIndex);
			}
		}

		public void LoadNextLevelAfterCutScene()
		{
			LoadLevel(NextLevel());
		}

		public LevelLoader CurrentLevelLoader()
		{
			string loaderPath;
			if (m_currentEpisodeType == GameManager.EpisodeType.Sandbox)
			{
				if (m_sandboxSelector == null)
				{
					loaderPath = GetSandboxLevelData(m_currentSandboxIdentifier).m_levelLoaderPath.Remove(0, "Assets/Resources/".Length);
				}
				else
				{
					loaderPath = m_sandboxSelector.FindLevel(m_currentSandboxIdentifier).m_levelLoaderPath.Remove(0, "Assets/Resources/".Length);
				}
			}
			else if (m_currentEpisodeType == GameManager.EpisodeType.Race)
			{
				loaderPath = gameData.GetRequiredRaceLevel(m_currentRaceLevelIdentifier).m_levelLoaderPath.Remove(0, "Assets/Resources/".Length);
			}
			else
			{
				if (m_currentLevel >= m_levels.Count)
				{
					return null;
				}
				loaderPath = m_levels[m_currentLevel].levelLoaderPath.Remove(0, "Assets/Resources/".Length);
			}
			int extensionIndex = loaderPath.LastIndexOf('.');
			loaderPath = loaderPath.Remove(extensionIndex);
			GameObject loaderObject = (GameObject)Resources.Load(loaderPath, typeof(GameObject));
			return loaderObject.GetComponent<LevelLoader>();
		}

		public void LoadLevel(int index)
		{
			SetCurrentLevelIndex(index);
			SetCurrentLevelName(m_levels[index].sceneName);
			Singleton<Loader>.Instance.LoadLevel("LevelStub", GameManager.GameState.Level, true, true);
		}

		public void LoadLevel(string sceneName)
		{
			for (int levelIndex = 0; levelIndex < m_levels.Count; levelIndex++)
			{
				if (m_levels[levelIndex].sceneName == sceneName)
				{
					LoadLevel(levelIndex);
					break;
				}
			}
		}

		public void LoadSandboxLevel(string sandboxIdentifier, int sandboxBundleIndex = 0)
		{
			SetCurrentSandboxIdentifier(sandboxIdentifier);
			if (m_sandboxSelector == null)
			{
				SetCurrentLevelName(GetSandboxLevelData(sandboxIdentifier).SceneName);
				m_currentEpisodeType = GameManager.EpisodeType.Sandbox;
			}
			else
			{
				SetCurrentLevelName(m_sandboxSelector.FindLevelFile(sandboxIdentifier));
			}
			Singleton<Loader>.Instance.LoadLevel("LevelStub", GameManager.GameState.Level, true, true);
		}

		private SandboxLevels.LevelData GetSandboxLevelData(string identifier)
		{
			return m_gameData.m_sandboxLevels.GetRequiredLevelData(identifier);
		}

		public void LoadRaceLevel(string raceLevelIdentifier)
		{
			SetCurrentRaceLevelIdentifier(raceLevelIdentifier);
			SetCurrentLevelName(gameData.GetRequiredRaceLevel(raceLevelIdentifier).SceneName);
			m_currentEpisodeType = GameManager.EpisodeType.Race;
			Singleton<Loader>.Instance.LoadLevel("LevelStub", GameManager.GameState.Level, true, true);
		}

		public void LoadRaceLevelFromLevelCompleteMenu(string raceLevelIdentifier)
		{
			RaceLevels.LevelData raceLevelData = gameData.m_raceLevels.GetRequiredLevelData(raceLevelIdentifier);
			int levelIndex = gameData.m_raceLevels.GetLevelIndex(raceLevelIdentifier);
			if (LevelInfo.IsContentLimited(-1, levelIndex))
			{
				GameProgress.SetBool(ProgressKeys.ShowContentLimitPopup, true, GameProgress.Location.Local);
				EventManager.Send(new UIEvent(UIEvent.Type.EpisodeSelection));
			}
			else
			{
				SetCurrentRaceLevelIdentifier(raceLevelIdentifier);
				SetCurrentLevelName(raceLevelData.SceneName);
				m_currentEpisode = "RaceLevelSelection";
				m_currentEpisodeType = GameManager.EpisodeType.Race;
				Singleton<Loader>.Instance.LoadLevel("LevelStub", GameManager.GameState.Level, true, true);
			}
		}

		public void LoadStarLevelTransition(string sceneName)
		{
			for (int levelIndex = 0; levelIndex < m_levels.Count; levelIndex++)
			{
				if (m_levels[levelIndex].sceneName == sceneName)
				{
					LoadStarLevelTransition(m_levels[levelIndex]);
					break;
				}
			}
		}

		public void LoadStarLevelTransition(EpisodeLevelInfo level)
		{
			if (gameData.m_episodeLevels[m_currentEpisodeIndex].m_showStarLevelTransition)
			{
				SetCurrentLevelIndex(m_levels.IndexOf(level));
				SetCurrentLevelName(level.sceneName);
				Singleton<Loader>.Instance.LoadLevel("StarLevelTransition", GameManager.GameState.StarLevelCutscene, true, true);
			}
			else
			{
				LoadLevel(level.sceneName);
			}
		}

		public void LoadLevelAfterCutScene(EpisodeLevelInfo level, string cutScene)
		{
			SetCurrentLevelIndex(m_levels.IndexOf(level));
			SetCurrentLevelName(level.sceneName);
			Singleton<Loader>.Instance.LoadLevel(cutScene, GameManager.GameState.Cutscene, true, true);
		}

		public void LoadStarLevelAfterTransition()
		{
			Singleton<Loader>.Instance.LoadLevel("LevelStub", GameManager.GameState.Level, true, true);
		}

		public void LoadSandboxLevelSelection()
		{
			GameTime.Pause(false);
			UserSettings.SetBool(SettingsKeys.IsEpisodeRotatorToggled, true);
			Singleton<Loader>.Instance.LoadLevel("EpisodeSelection", GameManager.GameState.EpisodeSelection, true, true);
		}

		public void LoadRaceLevelSelection()
		{
			GameTime.Pause(false);
			Singleton<Loader>.Instance.LoadLevel("RaceLevelSelection", GameManager.GameState.RaceLevelSelection, true, true);
		}

		public void LoadSandboxLevelSelectionAndOpenIapMenu()
		{
			LoadSandboxLevelSelection();
		}

		public void ReloadCurrentLevel(bool showLoadingScreen)
		{
			GameProgress.SetString(ProgressKeys.ReplayLevel, SceneManager.GetActiveScene().name, GameProgress.Location.Local);
			Singleton<Loader>.Instance.LoadLevel(SceneManager.GetActiveScene().name, m_gameState, showLoadingScreen, true);
		}

		public void LoadOpeningCutscene()
		{
			Singleton<Loader>.Instance.LoadLevel(OpeningCutscene, GameManager.GameState.Cutscene, true, true);
		}

		public void LoadMidCutscene(bool isStartedFromLevelSelection = false)
		{
			m_isCutsceneStartedFromLevelSelection = isStartedFromLevelSelection;
			Singleton<Loader>.Instance.LoadLevel(MidCutscene, GameManager.GameState.Cutscene, true, true);
		}

		public void LoadEndingCutscene()
		{
			if (HasMidCutsceneEnabled())
			{
				LoadMidCutscene(false);
			}
			else
			{
				Singleton<Loader>.Instance.LoadLevel(EndingCutscene, GameManager.GameState.Cutscene, true, true);
			}
		}

		public void LoadEpisodeSelection(bool showLoadingScreen)
		{
			Singleton<Loader>.Instance.LoadLevel("EpisodeSelection", GameManager.GameState.EpisodeSelection, showLoadingScreen, true);
		}

		public void LoadCakeRaceMenu(bool showLoadingScreen = false)
		{
			Singleton<Loader>.Instance.LoadLevel("CakeRaceMenu", GameManager.GameState.CakeRaceMenu, showLoadingScreen, true);
		}

		public void LoadLevelSelection(string episode, bool showLoadingScreen)
		{
			Singleton<Loader>.Instance.LoadLevel(episode, GameManager.GameState.LevelSelection, showLoadingScreen, true);
		}

		public void LoadLevelSelectionAndLevel(string episode, int levelIndex)
		{
			m_openLevel = true;
			m_openLevelIndex = levelIndex;
			Singleton<Loader>.Instance.LoadLevel(episode, GameManager.GameState.LevelSelection, true, false);
		}

		public void LoadCheatsPanel()
		{
			Singleton<Loader>.Instance.LoadLevel("CheatsPanel", GameManager.GameState.CheatsPanel, true, true);
		}

		public bool CurrentStarLevelUnlocked()
		{
			int starCount = 0;
			int rowStart = m_currentLevel / 5 * 5;
			if (m_levels.Count < 5)
			{
				return false;
			}
			for (int levelIndex = rowStart; levelIndex < rowStart + 4; levelIndex++)
			{
				starCount += GameProgress.GetInt(ProgressKeys.LevelStars(m_levels[levelIndex].sceneName), 0, GameProgress.Location.Local, null);
			}
			return starCount >= m_starlevelLimits[(rowStart + 4) / 5];
		}

		public bool CurrentEpisodeThreeStarred()
		{
			if (m_currentEpisodeType == GameManager.EpisodeType.Normal)
			{
				bool allThreeStarred = true;
				int levelIndex = 0;
				while (levelIndex < m_levels.Count && allThreeStarred)
				{
					allThreeStarred &= (GameProgress.GetInt(ProgressKeys.LevelStars(m_levels[levelIndex].sceneName), 0, GameProgress.Location.Local, null) == 3);
					levelIndex++;
				}
				return allThreeStarred;
			}
			if (m_currentEpisodeType == GameManager.EpisodeType.Race)
			{
				bool allThreeStarred = true;
				for (int raceLevelIndex = 0; raceLevelIndex < gameData.m_raceLevels.Levels.Count; raceLevelIndex++)
				{
					allThreeStarred &= (GameProgress.GetInt(ProgressKeys.LevelStars(gameData.m_raceLevels.Levels[raceLevelIndex].SceneName), 0, GameProgress.Location.Local, null) == 3);
				}
				return allThreeStarred;
			}
			return false;
		}

		public bool CurrentEpisodeThreeStarredNormalLevels()
		{
			if (m_currentEpisodeType != GameManager.EpisodeType.Normal)
			{
				return false;
			}
			if (!IsEpisodeCompletable())
			{
				return false;
			}
			bool allThreeStarred = true;
			int levelIndex = 0;
			while (levelIndex < m_levels.Count && allThreeStarred)
			{
				allThreeStarred &= (GameProgress.GetInt(ProgressKeys.LevelStars(m_levels[levelIndex].sceneName), 0, GameProgress.Location.Local, null) == 3);
				levelIndex++;
			}
			return allThreeStarred;
		}

		public bool CurrentEpisodeThreeStarredSpecialLevels()
		{
			if (m_currentEpisodeType != GameManager.EpisodeType.Normal)
			{
				return false;
			}
			if (!IsEpisodeCompletable())
			{
				return false;
			}
			bool allThreeStarred = true;
			int specialLevelIndex = 4;
			while (specialLevelIndex < m_levels.Count && allThreeStarred)
			{
				allThreeStarred &= (GameProgress.GetInt(ProgressKeys.LevelStars(m_levels[specialLevelIndex].sceneName), 0, GameProgress.Location.Local, null) == 3);
				specialLevelIndex += 5;
			}
			return allThreeStarred;
		}

		private bool IsEpisodeCompletable()
		{
			return m_levels.Count == gameData.m_episodeLevels[CurrentEpisodeIndex].TotalLevelCount;
		}

		public EpisodeLevelInfo GetCurrentRowJokerLevel()
		{
			int rowStart = m_currentLevel / 5 * 5;
			return (m_levels.Count < 5) ? null : m_levels[rowStart + 4];
		}

		// The only writers of the current level's fields (the level and episode
		// definitions note, I3 D1; tools/namecheck checks that nothing else
		// assigns them). Each entry point calls only the writers of the fields
		// it wrote before: a sandbox or race level leaves the index of the
		// last main-episode level, which the episode cutscenes' bundle lookup
		// and the daily challenge dialog still read. The ID follows the scene
		// name, the level's identity in the save keys.
		private void SetCurrentLevelIndex(int index)
		{
			m_currentLevel = index;
		}

		private void SetCurrentLevelName(string sceneName)
		{
			m_currentLevelName = sceneName;
			// SandboxSelector has already logged the missing sandbox behind its
			// placeholder name.
			m_currentLevelId = sceneName == SandboxSelector.UndefinedLevelFile ? ResourceId.None : LegacyLevelIds.FromSceneName(sceneName);
		}

		private void SetCurrentSandboxIdentifier(string identifier)
		{
			m_currentSandboxIdentifier = identifier;
		}

		private void SetCurrentRaceLevelIdentifier(string identifier)
		{
			m_currentRaceLevelIdentifier = identifier;
		}

		public int GetCurrentRowJokerLevelIndex()
		{
			int rowStart = m_currentLevel / 5 * 5;
			return rowStart + 4;
		}

		public void InitializeTestLevelState()
		{
			string sceneName = SceneManager.GetActiveScene().name;
			LevelLoader[] levelLoaders = FindObjectsByType<LevelLoader>();
			if (levelLoaders.Length > 0)
			{
				sceneName = levelLoaders[0].SceneName;
			}
			// A scene opened directly may be none of the game's own levels: its
			// name is kept as today, and the level has no ID.
			SetCurrentLevelName(sceneName);
			LevelManager[] levelManagers = FindObjectsByType<LevelManager>();
			if (levelManagers.Length > 0)
			{
				m_gameState = GameManager.GameState.Level;
				m_currentEpisodeType = GameManager.EpisodeType.Normal;
				LevelManager levelManager = levelManagers[0];
				if (levelManager.IsSandbox)
				{
					m_currentEpisodeType = GameManager.EpisodeType.Sandbox;
				}
				else if (levelManager.IsRaceLevel)
				{
					m_currentEpisodeType = GameManager.EpisodeType.Race;
				}
				if (m_currentEpisodeType == GameManager.EpisodeType.Sandbox)
				{
					foreach (SandboxLevels.LevelData sandboxLevel in gameData.m_sandboxLevels.Levels)
					{
						if (sandboxLevel.SceneName == m_currentLevelName)
						{
							SetCurrentSandboxIdentifier(sandboxLevel.m_identifier);
							break;
						}
					}
				}
				else if (m_currentEpisodeType == GameManager.EpisodeType.Race)
				{
					foreach (RaceLevels.LevelData raceLevel in gameData.m_raceLevels.Levels)
					{
						if (raceLevel.SceneName == m_currentLevelName)
						{
							SetCurrentRaceLevelIdentifier(raceLevel.m_identifier);
							break;
						}
					}
				}
				else
				{
					for (int episodeIndex = 0; episodeIndex < gameData.m_episodeLevels.Count; episodeIndex++)
					{
						List<EpisodeLevelInfo> episodeLevels = gameData.m_episodeLevels[episodeIndex].LevelInfos;
						for (int levelIndex = 0; levelIndex < episodeLevels.Count; levelIndex++)
						{
							if (episodeLevels[levelIndex].sceneName == m_currentLevelName)
							{
								m_currentEpisodeIndex = episodeIndex;
								m_currentEpisode = m_gameData.m_episodeLevels[m_currentEpisodeIndex].Name;
								SetCurrentLevelIndex(levelIndex);
								break;
							}
						}
					}
				}
			}
		}

		private void Awake()
		{
			SetAsPersistant();
			// Before anything can look a part up by ID (resource IDs note, I2-4).
			PartRegistry.Initialize(m_gameData);
			// Before anything can look a level or episode up by ID (the level and
			// episode definitions note, I3 D1).
			LevelRegistry.Initialize(m_gameData);
			if (Bundle.initialized)
			{
				gameData.commonAudioCollection.Initialize();
			}
			else
			{
				Bundle.AssetBundlesLoaded += new Action(delegate ()
				{
					gameData.commonAudioCollection.Initialize();
				});
			}
			EventManager.Connect(this, new EventManager.OnEvent<UIEvent>(OnReceivedUIEvent));
			SceneManager.sceneLoaded += OnSceneLoaded;
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(OnReceivedUIEvent));
			SceneManager.sceneLoaded -= OnSceneLoaded;
		}

		private void OnApplicationFocus(bool focus)
		{
			Resources.UnloadUnusedAssets();
		}

		private IEnumerator Start()
		{
			while (!Bundle.initialized)
			{
				yield return null;
			}
			yield break;
		}

		public void Quit(string message)
		{
			Application.Quit();
		}

		private void OnReceivedUIEvent(UIEvent data)
		{
			if (data.type != UIEvent.Type.ClosedLootWheel)
			{
				return;
			}
			if (Singleton<ShopManager>.IsInstantiated() && Singleton<ShopManager>.Instance.IsShopPageOpened())
			{
				return;
			}
			int requiredLevel = PlayerLevelRequirement.GetRequiredLevel("cake_race");
			if (requiredLevel >= 0 && Singleton<PlayerProgress>.Instance.Level >= requiredLevel && !GameProgress.HasKey(ProgressKeys.CakeRaceUnlockShown, GameProgress.Location.Local, null))
			{
				GameProgress.SetBool(ProgressKeys.CakeRaceUnlockShown, false, GameProgress.Location.Local);
				GameObject unlockPopup = Instantiate<GameObject>(gameData.m_cakeRaceUnlockedPopup);
				unlockPopup.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * 2f;
			}
		}

		public void CreateMenuBackground()
		{
			string backgroundName = GameProgress.GetString(ProgressKeys.MenuBackground, string.Empty, GameProgress.Location.Local, null);
			GameObject backgroundPrefab = null;
			if (backgroundName != string.Empty)
			{
				backgroundPrefab = (GameObject)Resources.Load("Environment/Background/" + backgroundName, typeof(GameObject));
			}
			if (!backgroundPrefab)
			{
				backgroundPrefab = (GameObject)Resources.Load("Environment/Background/Background_Jungle_01_SET", typeof(GameObject));
			}
			Instantiate<GameObject>(backgroundPrefab, Vector3.forward * 10f, Quaternion.identity);
		}

		public string NextRaceLevel()
		{
			for (int raceLevelIndex = 0; raceLevelIndex < gameData.m_raceLevels.Levels.Count - 1; raceLevelIndex++)
			{
				if (gameData.m_raceLevels.Levels[raceLevelIndex].m_identifier == m_currentRaceLevelIdentifier)
				{
					return gameData.m_raceLevels.Levels[raceLevelIndex + 1].m_identifier;
				}
			}
			return "UndefinedRaceLevel";
		}

		public string CurrentLevelLeaderboard()
		{
			RaceLevels.LevelData raceLevelData = gameData.FindRaceLevel(m_currentRaceLevelIdentifier);
			if (raceLevelData != null)
			{
				return raceLevelData.m_leaderboardId;
			}
			return string.Empty;
		}

		public bool IsLastLevelInEpisode()
		{
			EpisodeType currentEpisodeType = m_currentEpisodeType;
			if (currentEpisodeType != GameManager.EpisodeType.Normal)
			{
				return currentEpisodeType != GameManager.EpisodeType.Sandbox && currentEpisodeType == GameManager.EpisodeType.Race && m_currentRaceLevelIdentifier == gameData.m_raceLevels.Levels[gameData.m_raceLevels.Levels.Count - 1].m_identifier;
			}
			return m_currentLevel == m_levels.Count - 2;
		}

		public bool HasMidCutsceneEnabled()
		{
			return (CurrentEpisodeIndex == 4 || CurrentEpisodeIndex == 5) && m_currentLevel == 13;
		}

		public bool HasNextLevel()
		{
			EpisodeType currentEpisodeType = m_currentEpisodeType;
			if (currentEpisodeType != GameManager.EpisodeType.Normal)
			{
				return currentEpisodeType != GameManager.EpisodeType.Sandbox && currentEpisodeType == GameManager.EpisodeType.Race && !IsLastLevelInEpisode();
			}
			return (CurrentLevel + 1) % 5 != 0 && !IsNextPageComingSoon() && !IsLastLevelInEpisode();
		}

		public bool HasCutScene()
		{
			EpisodeType currentEpisodeType = m_currentEpisodeType;
			if (currentEpisodeType != GameManager.EpisodeType.Normal)
			{
				return currentEpisodeType != GameManager.EpisodeType.Sandbox && currentEpisodeType != GameManager.EpisodeType.Race && false;
			}
			return (IsLastLevelInEpisode() && !string.IsNullOrEmpty(m_endingCutscene)) || (HasMidCutsceneEnabled() && !string.IsNullOrEmpty(m_midCutscene));
		}

		[SerializeField]
		private GameData m_gameData;

		[SerializeField]
		private LevelRewardData m_levelRewardData;

		private GameState m_prevGameState;

		private GameState m_gameState;

		private GameState m_loadingLevelGameState;

		private int m_currentLevel;

		private int m_currentEpisodeIndex;

		private int m_pagesComingSoonBitmask;

		private EpisodeType m_currentEpisodeType;

		private string m_currentSandboxIdentifier;

		private string m_currentRaceLevelIdentifier;

		private string m_currentLevelName = string.Empty;

		private ResourceId m_currentLevelId;

		private string m_currentEpisode = string.Empty;

		private List<EpisodeLevelInfo> m_levels = new List<EpisodeLevelInfo>();

		private SandboxSelector m_sandboxSelector;

		private List<int> m_starlevelLimits = new List<int>();

		private string m_openingCutscene;

		private string m_endingCutscene;

		private string m_midCutscene;

		private bool m_isCutsceneStartedFromLevelSelection;

		private bool m_openLevel;

		private int m_openLevelIndex;

		private const string StubLevelName = "LevelStub";

		public enum GameState
		{
			Undefined,
			MainMenu,
			EpisodeSelection,
			LevelSelection,
			Level,
			Cutscene,
			CheatsPanel,
			StarLevelCutscene,
			SandboxLevelSelection,
			RaceLevelSelection,
			KingPigFeeding,
			WorkShop,
			CakeRaceMenu
		}

		public enum EpisodeType
		{
			Undefined,
			Normal,
			Sandbox,
			Race
		}
	}
}
