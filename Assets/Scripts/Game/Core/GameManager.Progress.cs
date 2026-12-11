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
				starCount += GameProgress.GetInt(ProgressKeys.LevelStars(m_levels[levelIndex].SceneName()), 0, GameProgress.Location.Local, null);
			}
			return starCount >= m_levels[rowStart + 4].StarsToUnlock;
		}

		public bool CurrentEpisodeThreeStarred()
		{
			if (m_currentEpisodeType == GameManager.EpisodeType.Normal)
			{
				bool allThreeStarred = true;
				int levelIndex = 0;
				while (levelIndex < m_levels.Count && allThreeStarred)
				{
					allThreeStarred &= (GameProgress.GetInt(ProgressKeys.LevelStars(m_levels[levelIndex].SceneName()), 0, GameProgress.Location.Local, null) == 3);
					levelIndex++;
				}
				return allThreeStarred;
			}
			if (m_currentEpisodeType == GameManager.EpisodeType.Race)
			{
				bool allThreeStarred = true;
				IReadOnlyList<LevelDefinition> raceLevels = LevelRegistry.LevelsOf(LevelRegistry.Race);
				for (int raceLevelIndex = 0; raceLevelIndex < raceLevels.Count; raceLevelIndex++)
				{
					allThreeStarred &= (GameProgress.GetInt(ProgressKeys.LevelStars(raceLevels[raceLevelIndex].SceneName()), 0, GameProgress.Location.Local, null) == 3);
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
				allThreeStarred &= (GameProgress.GetInt(ProgressKeys.LevelStars(m_levels[levelIndex].SceneName()), 0, GameProgress.Location.Local, null) == 3);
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
				allThreeStarred &= (GameProgress.GetInt(ProgressKeys.LevelStars(m_levels[specialLevelIndex].SceneName()), 0, GameProgress.Location.Local, null) == 3);
				specialLevelIndex += 5;
			}
			return allThreeStarred;
		}

		private bool IsEpisodeCompletable()
		{
			return m_levels.Count == LevelRegistry.MainEpisodes[CurrentEpisodeIndex].TotalLevelCount;
		}

		public LevelDefinition GetCurrentRowJokerLevel()
		{
			int rowStart = m_currentLevel / 5 * 5;
			return (m_levels.Count < 5) ? null : m_levels[rowStart + 4];
		}

		public int GetCurrentRowJokerLevelIndex()
		{
			int rowStart = m_currentLevel / 5 * 5;
			return rowStart + 4;
		}

		public string NextRaceLevel()
		{
			IReadOnlyList<LevelDefinition> raceLevels = LevelRegistry.LevelsOf(LevelRegistry.Race);
			for (int raceLevelIndex = 0; raceLevelIndex < raceLevels.Count - 1; raceLevelIndex++)
			{
				if (raceLevels[raceLevelIndex].Identifier() == m_currentRaceLevelIdentifier)
				{
					return raceLevels[raceLevelIndex + 1].Identifier();
				}
			}
			return "UndefinedRaceLevel";
		}

		public string CurrentLevelLeaderboard()
		{
			LevelDefinition raceLevel = LevelRegistry.FindByIdentifier(LevelRegistry.Race, m_currentRaceLevelIdentifier);
			if (raceLevel != null)
			{
				return raceLevel.LeaderboardId;
			}
			return string.Empty;
		}

		public bool IsLastLevelInEpisode()
		{
			EpisodeType currentEpisodeType = m_currentEpisodeType;
			if (currentEpisodeType != GameManager.EpisodeType.Normal)
			{
				IReadOnlyList<LevelDefinition> raceLevels = LevelRegistry.LevelsOf(LevelRegistry.Race);
				return currentEpisodeType != GameManager.EpisodeType.Sandbox && currentEpisodeType == GameManager.EpisodeType.Race && m_currentRaceLevelIdentifier == raceLevels[raceLevels.Count - 1].Identifier();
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
	}
}
