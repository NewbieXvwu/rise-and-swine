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
	public partial class GameManager : Singleton<GameManager>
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
					foreach (EpisodeDefinition episode in LevelRegistry.MainEpisodes)
					{
						if (episode.SceneName() == m_currentEpisode)
						{
							return episode.Label;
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

		public bool OverrideInFlightMusic
		{
			get
			{
				return !LevelRegistry.MainEpisodes[m_currentEpisodeIndex].InFlightMusic.IsEmpty;
			}
		}

		public GameObject OverriddenInFlightMusic
		{
			get
			{
				if (m_currentEpisodeType == GameManager.EpisodeType.Normal)
				{
					return LoadMusic(LevelRegistry.MainEpisodes[m_currentEpisodeIndex].InFlightMusic);
				}
				return m_gameData.commonAudioCollection.InFlightMusic;
			}
		}

		public bool OverrideBuildMusic
		{
			get
			{
				return !LevelRegistry.MainEpisodes[m_currentEpisodeIndex].BuildingMusic.IsEmpty;
			}
		}

		public GameObject OverriddenBuildMusic
		{
			get
			{
				if (m_currentEpisodeType == GameManager.EpisodeType.Normal)
				{
					return LoadMusic(LevelRegistry.MainEpisodes[m_currentEpisodeIndex].BuildingMusic);
				}
				return m_gameData.commonAudioCollection.BuildMusic;
			}
		}

		// An episode's own music, which only the episodes that override the
		// game's have; the others' was never loaded.
		private static GameObject LoadMusic(BundledAsset music)
		{
			return new BundleDataObject(music.Bundle, music.Name).LoadValue<GameObject>();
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

		public void LoadSandboxLevel(string sandboxIdentifier, int sandboxBundleIndex = 0)
		{
			SetCurrentSandboxIdentifier(sandboxIdentifier);
			if (m_sandboxSelector == null)
			{
				// An unknown sandbox has been logged; it stops here, before the
				// load starts, as its lookup used to throw here.
				LevelDefinition sandbox = LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Sandbox, sandboxIdentifier);
				if (sandbox == null)
				{
					return;
				}
				SetCurrentLevelName(sandbox.SceneName());
				m_currentEpisodeType = GameManager.EpisodeType.Sandbox;
			}
			else
			{
				// FindLevelFile has logged a missing sandbox behind its placeholder.
				SetCurrentLevelName(m_sandboxSelector.FindLevelFile(sandboxIdentifier), SandboxSelector.UndefinedLevelFile);
			}
			Singleton<Loader>.Instance.LoadLevel("LevelStub", GameManager.GameState.Level, true, true);
		}

		public void LoadRaceLevelFromLevelCompleteMenu(string raceLevelIdentifier)
		{
			LevelDefinition raceLevel = LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Race, raceLevelIdentifier);
			int levelIndex = LevelRegistry.IndexOfIdentifier(LevelRegistry.Race, raceLevelIdentifier);
			if (LevelInfo.IsContentLimited(-1, levelIndex))
			{
				GameProgress.SetBool(ProgressKeys.ShowContentLimitPopup, true, GameProgress.Location.Local);
				EventManager.Send(new UIEvent(UIEvent.Type.EpisodeSelection));
			}
			else
			{
				SetCurrentRaceLevelIdentifier(raceLevelIdentifier);
				// An unknown race level has been logged: stop before the load.
				if (raceLevel == null)
				{
					return;
				}
				SetCurrentLevelName(raceLevel.SceneName());
				m_currentEpisode = "RaceLevelSelection";
				m_currentEpisodeType = GameManager.EpisodeType.Race;
				Singleton<Loader>.Instance.LoadLevel("LevelStub", GameManager.GameState.Level, true, true);
			}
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

		// A name without a level logs an error and leaves no ID, unless it is
		// the placeholder of a miss the caller's source has already logged.
		private void SetCurrentLevelName(string sceneName, string loggedPlaceholder = null)
		{
			m_currentLevelName = sceneName;
			m_currentLevelId = loggedPlaceholder != null && sceneName == loggedPlaceholder ? ResourceId.None : LegacyLevelIds.FromSceneName(sceneName);
		}

		private void SetCurrentSandboxIdentifier(string identifier)
		{
			m_currentSandboxIdentifier = identifier;
		}

		private void SetCurrentRaceLevelIdentifier(string identifier)
		{
			m_currentRaceLevelIdentifier = identifier;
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
					foreach (LevelDefinition sandboxLevel in LevelRegistry.LevelsOf(LevelRegistry.Sandbox))
					{
						if (sandboxLevel.SceneName() == m_currentLevelName)
						{
							SetCurrentSandboxIdentifier(sandboxLevel.Identifier());
							break;
						}
					}
				}
				else if (m_currentEpisodeType == GameManager.EpisodeType.Race)
				{
					foreach (LevelDefinition raceLevel in LevelRegistry.LevelsOf(LevelRegistry.Race))
					{
						if (raceLevel.SceneName() == m_currentLevelName)
						{
							SetCurrentRaceLevelIdentifier(raceLevel.Identifier());
							break;
						}
					}
				}
				else
				{
					for (int episodeIndex = 0; episodeIndex < LevelRegistry.MainEpisodes.Count; episodeIndex++)
					{
						IReadOnlyList<LevelDefinition> episodeLevels = LevelRegistry.LevelsOf(LevelRegistry.MainEpisodes[episodeIndex]);
						for (int levelIndex = 0; levelIndex < episodeLevels.Count; levelIndex++)
						{
							if (episodeLevels[levelIndex].SceneName() == m_currentLevelName)
							{
								m_currentEpisodeIndex = episodeIndex;
								m_currentEpisode = LevelRegistry.MainEpisodes[m_currentEpisodeIndex].SceneName();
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

		private List<LevelDefinition> m_levels = new List<LevelDefinition>();

		private SandboxSelector m_sandboxSelector;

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
