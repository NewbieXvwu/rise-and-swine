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
	public partial class GameManager
	{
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
			m_levels = new List<LevelDefinition>(episodeLevels.Levels);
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

		public void LoadNextLevelAfterCutScene()
		{
			LoadLevel(NextLevel());
		}

		public LevelLoader CurrentLevelLoader()
		{
			if (!TryGetCurrentLevel(out LevelDefinition level))
			{
				return null;
			}
			GameObject loaderObject = LevelRegistry.LoadContent(level);
			return loaderObject.GetComponent<LevelLoader>();
		}

		/// <summary>
		/// The bundle Loader loads before LevelStub and the cutscenes: the
		/// current level's (<see cref="LevelRegistry.BundleOf" />), or none
		/// when the current index is past the opened episode's levels.
		/// </summary>
		public string CurrentLevelBundle()
		{
			return TryGetCurrentLevel(out LevelDefinition level) ? LevelRegistry.BundleOf(level) : string.Empty;
		}

		// A main episode's level is the opened episode's level at the current
		// index, which an episode's own cutscenes leave from the last level
		// played: Loader loads that level's bundle, the one their pages are in
		// (the level and episode definitions note).
		private bool TryGetCurrentLevel(out LevelDefinition level)
		{
			if (m_currentEpisodeType == GameManager.EpisodeType.Sandbox)
			{
				level = LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Sandbox, m_currentSandboxIdentifier);
			}
			else if (m_currentEpisodeType == GameManager.EpisodeType.Race)
			{
				level = LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Race, m_currentRaceLevelIdentifier);
			}
			else
			{
				if (m_currentLevel >= m_levels.Count)
				{
					level = null;
					return false;
				}
				level = m_levels[m_currentLevel];
			}
			// A sandbox or race level that is not found has been logged.
			return level != null;
		}

		public void LoadLevel(int index)
		{
			SetCurrentLevelIndex(index);
			SetCurrentLevelName(m_levels[index].SceneName());
			Singleton<Loader>.Instance.LoadLevel("LevelStub", GameManager.GameState.Level, true, true);
		}

		public void LoadLevel(string sceneName)
		{
			for (int levelIndex = 0; levelIndex < m_levels.Count; levelIndex++)
			{
				if (m_levels[levelIndex].SceneName() == sceneName)
				{
					LoadLevel(levelIndex);
					break;
				}
			}
		}

		public void LoadRaceLevel(string raceLevelIdentifier)
		{
			SetCurrentRaceLevelIdentifier(raceLevelIdentifier);
			// An unknown race level has been logged; it stops here, before the
			// load starts, as its lookup used to throw here.
			LevelDefinition raceLevel = LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Race, raceLevelIdentifier);
			if (raceLevel == null)
			{
				return;
			}
			SetCurrentLevelName(raceLevel.SceneName());
			m_currentEpisodeType = GameManager.EpisodeType.Race;
			Singleton<Loader>.Instance.LoadLevel("LevelStub", GameManager.GameState.Level, true, true);
		}

		public void LoadStarLevelTransition(string sceneName)
		{
			for (int levelIndex = 0; levelIndex < m_levels.Count; levelIndex++)
			{
				if (m_levels[levelIndex].SceneName() == sceneName)
				{
					LoadStarLevelTransition(m_levels[levelIndex]);
					break;
				}
			}
		}

		public void LoadStarLevelTransition(LevelDefinition level)
		{
			if (LevelRegistry.MainEpisodes[m_currentEpisodeIndex].ShowStarLevelTransition)
			{
				SetCurrentLevelIndex(m_levels.IndexOf(level));
				SetCurrentLevelName(level.SceneName());
				Singleton<Loader>.Instance.LoadLevel("StarLevelTransition", GameManager.GameState.StarLevelCutscene, true, true);
			}
			else
			{
				LoadLevel(level.SceneName());
			}
		}

		public void LoadLevelAfterCutScene(LevelDefinition level, string cutScene)
		{
			SetCurrentLevelIndex(m_levels.IndexOf(level));
			SetCurrentLevelName(level.SceneName());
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
	}
}
