using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class LevelInfo
	{
		// The full version is free now, so only the China build still has a
		// content limit to explain; elsewhere nothing needs to be shown.
		public static void DisplayContentLimitNotification()
		{
			if (Singleton<BuildCustomizationLoader>.Instance.IsChina)
			{
				GameObject dialog = LevelsUnlockDialog.Create();
				dialog.SetActive(true);
			}
		}

		public static bool IsContentLimited(int episodeIndex, int levelIndex = 0)
		{
			bool available = GameProgress.GetFullVersionUnlocked() || (episodeIndex == 0 && levelIndex < 15) || (episodeIndex == -1 && levelIndex < 4) || (episodeIndex > 0 && levelIndex < 5);
			if (Singleton<BuildCustomizationLoader>.Instance.IsChina && episodeIndex >= 0)
			{
				if (!LevelInfo.IsStarLevel(episodeIndex, levelIndex) && levelIndex + 1 - (levelIndex + 1) / 5 + 1 == GameProgress.GetMinimumLockedLevel(episodeIndex) && LevelInfo.GetStars(episodeIndex, levelIndex) == 3)
				{
					GameProgress.SetMinimumLockedLevel(episodeIndex, GameProgress.GetMinimumLockedLevel(episodeIndex) + 1);
				}
				available = (episodeIndex >= 0 && levelIndex + 1 - (levelIndex + 1) / 5 < GameProgress.GetMinimumLockedLevel(episodeIndex));
				if (LevelInfo.IsStarLevel(episodeIndex, levelIndex))
				{
					available = true;
				}
			}
			return !available;
		}

		public static bool IsNormalEpisode(int episodeIndex)
		{
			return episodeIndex >= 0 && episodeIndex < Singleton<GameManager>.Instance.gameData.m_episodeLevels.Count;
		}

		public static bool ValidLevelIndex(int episodeIndex, int levelIndex)
		{
			List<string> levelNames = LevelInfo.GetLevelNames(episodeIndex);
			return levelIndex >= 0 && levelIndex < levelNames.Count;
		}

		public static bool IsStarLevel(int episodeIndex, int levelIndex)
		{
			return (levelIndex + 1) % 5 == 0;
		}

		public static void GetStarLevelStars(int episodeIndex, int levelIndex, out int current, out int limit)
		{
			List<string> levelNames = LevelInfo.GetLevelNames(episodeIndex);
			current = 0;
			for (int previousLevelOffset = 1; previousLevelOffset < 5; previousLevelOffset++)
			{
				current += GameProgress.GetInt(ProgressKeys.LevelStars(levelNames[levelIndex - previousLevelOffset]), 0, GameProgress.Location.Local, null);
			}
			limit = LevelInfo.GetStarLevelLimit(episodeIndex, levelIndex);
		}

		public static int GetStarLevelLimit(int episodeIndex, int levelIndex)
		{
			int starLevelIndex = levelIndex / 5;
			Episode episode = LevelInfo.GetEpisodeData(episodeIndex);
			return episode.StarLevelLimits[starLevelIndex];
		}

		public static int GetStars(int episodeIndex, int levelIndex)
		{
			List<string> levelNames = LevelInfo.GetLevelNames(episodeIndex);
			return GameProgress.GetInt(ProgressKeys.LevelStars(levelNames[levelIndex]), 0, GameProgress.Location.Local, null);
		}

		public static bool IsLevelUnlocked(int episodeIndex, int levelIndex)
		{
			bool starLevel = LevelInfo.IsStarLevel(episodeIndex, levelIndex);
			if (GameProgress.AllLevelsUnlocked() || levelIndex == 0)
			{
				return true;
			}
			if (Singleton<BuildCustomizationLoader>.Instance.CheatsEnabled && GameProgress.AllFreeLevelsUnlocked() && !LevelInfo.IsContentLimited(episodeIndex, levelIndex))
			{
				return true;
			}
			int previousLevelIndex = LevelInfo.PreviousNormalLevelIndex(episodeIndex, levelIndex);
			List<string> levelNames = LevelInfo.GetLevelNames(episodeIndex);
			bool previousLevelCompleted = GameProgress.IsLevelCompleted(levelNames[previousLevelIndex]);
			if (!starLevel && !Singleton<BuildCustomizationLoader>.Instance.IsChina)
			{
				return previousLevelCompleted;
			}
			if (!starLevel && Singleton<BuildCustomizationLoader>.Instance.IsChina)
			{
				return true;
			}
			int earnedStars;
			int requiredStars;
			LevelInfo.GetStarLevelStars(episodeIndex, levelIndex, out earnedStars, out requiredStars);
			return earnedStars >= requiredStars;
		}

		public static bool IsLevelCompleted(int episodeIndex, int levelIndex)
		{
			List<string> levelNames = LevelInfo.GetLevelNames(episodeIndex);
			return GameProgress.IsLevelCompleted(levelNames[levelIndex]);
		}

		public static List<string> GetLevelNames(int episodeIndex)
		{
			List<string> levelNames = new List<string>();
			List<EpisodeLevelInfo> levelInfos = LevelInfo.GetEpisodeData(episodeIndex).LevelInfos;
			for (int levelIndex = 0; levelIndex < levelInfos.Count; levelIndex++)
			{
				levelNames.Add(levelInfos[levelIndex].sceneName);
			}
			return levelNames;
		}

		public static bool AllBasicContentPlayed()
		{
			for (int episodeIndex = 0; episodeIndex < Singleton<GameManager>.Instance.gameData.m_episodeLevels.Count; episodeIndex++)
			{
				Episode episode = LevelInfo.GetEpisodeData(episodeIndex);
				for (int levelIndex = 0; levelIndex < episode.LevelInfos.Count; levelIndex++)
				{
					if ((!Singleton<BuildCustomizationLoader>.Instance.IsContentLimited || !LevelInfo.IsContentLimited(episodeIndex, levelIndex)) && !LevelInfo.IsStarLevel(episodeIndex, levelIndex) && !LevelInfo.IsLevelCompleted(episodeIndex, levelIndex))
					{
						return false;
					}
				}
			}
			return true;
		}

		public static bool AllNonIapContentPlayed()
		{
			for (int episodeIndex = 0; episodeIndex < Singleton<GameManager>.Instance.gameData.m_episodeLevels.Count; episodeIndex++)
			{
				Episode episode = LevelInfo.GetEpisodeData(episodeIndex);
				for (int levelIndex = 0; levelIndex < episode.LevelInfos.Count; levelIndex++)
				{
					if ((!Singleton<BuildCustomizationLoader>.Instance.IsContentLimited || !LevelInfo.IsContentLimited(episodeIndex, levelIndex)) && !LevelInfo.IsLevelCompleted(episodeIndex, levelIndex))
					{
						return false;
					}
				}
			}
			foreach (SandboxLevels.LevelData levelData in Singleton<GameManager>.Instance.gameData.m_sandboxLevels.Levels)
			{
				if (GameProgress.SandboxStarCount(levelData.SceneName) == 0 && levelData.m_identifier != "S-F")
				{
					return false;
				}
			}
			return true;
		}

		public static bool AllContentPlayed()
		{
			for (int episodeIndex = 0; episodeIndex < Singleton<GameManager>.Instance.gameData.m_episodeLevels.Count; episodeIndex++)
			{
				Episode episode = LevelInfo.GetEpisodeData(episodeIndex);
				for (int levelIndex = 0; levelIndex < episode.LevelInfos.Count; levelIndex++)
				{
					if (!LevelInfo.IsLevelCompleted(episodeIndex, levelIndex))
					{
						return false;
					}
				}
			}
			foreach (SandboxLevels.LevelData levelData in Singleton<GameManager>.Instance.gameData.m_sandboxLevels.Levels)
			{
				if (GameProgress.SandboxStarCount(levelData.SceneName) == 0)
				{
					return false;
				}
			}
			return true;
		}

		public static int PreviousNormalLevelIndex(int episodeIndex, int levelIndex)
		{
			return (!LevelInfo.IsStarLevel(episodeIndex, levelIndex - 1)) ? (levelIndex - 1) : (levelIndex - 2);
		}

		private static Episode GetEpisodeData(int episodeIndex)
		{
			return Singleton<GameManager>.Instance.gameData.m_episodeLevels[episodeIndex];
		}

	}
}
