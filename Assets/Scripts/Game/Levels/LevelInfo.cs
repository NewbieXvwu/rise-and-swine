using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class LevelInfo
	{
		// Every row of five levels ends in its star level.
		private const int LevelsPerRow = 5;

		// The first three rows of the first episode and four sandbox levels are
		// playable without the full version; later episodes get one row.
		private const int FreeFirstEpisodeLevels = 3 * LevelsPerRow;
		private const int FreeSandboxLevels = 4;

		// A level awards at most three stars.
		private const int MaxStarsPerLevel = 3;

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
			bool available = GameProgress.GetFullVersionUnlocked() || (episodeIndex == 0 && levelIndex < FreeFirstEpisodeLevels) || (episodeIndex == -1 && levelIndex < FreeSandboxLevels) || (episodeIndex > 0 && levelIndex < LevelsPerRow);
			if (Singleton<BuildCustomizationLoader>.Instance.IsChina && episodeIndex >= 0)
			{
				if (!IsStarLevel(episodeIndex, levelIndex) && levelIndex + 1 - (levelIndex + 1) / LevelsPerRow + 1 == GameProgress.GetMinimumLockedLevel(episodeIndex) && GetStars(episodeIndex, levelIndex) == MaxStarsPerLevel)
				{
					GameProgress.SetMinimumLockedLevel(episodeIndex, GameProgress.GetMinimumLockedLevel(episodeIndex) + 1);
				}
				available = (episodeIndex >= 0 && levelIndex + 1 - (levelIndex + 1) / LevelsPerRow < GameProgress.GetMinimumLockedLevel(episodeIndex));
				if (IsStarLevel(episodeIndex, levelIndex))
				{
					available = true;
				}
			}
			return !available;
		}

		public static bool IsNormalEpisode(int episodeIndex)
		{
			return episodeIndex >= 0 && episodeIndex < LevelRegistry.MainEpisodes.Count;
		}

		public static bool ValidLevelIndex(int episodeIndex, int levelIndex)
		{
			List<string> levelNames = GetLevelNames(episodeIndex);
			return levelIndex >= 0 && levelIndex < levelNames.Count;
		}

		public static bool IsStarLevel(int episodeIndex, int levelIndex)
		{
			return (levelIndex + 1) % LevelsPerRow == 0;
		}

		public static void GetStarLevelStars(int episodeIndex, int levelIndex, out int current, out int limit)
		{
			List<string> levelNames = GetLevelNames(episodeIndex);
			current = 0;
			for (int previousLevelOffset = 1; previousLevelOffset < LevelsPerRow; previousLevelOffset++)
			{
				current += GameProgress.GetInt(ProgressKeys.LevelStars(levelNames[levelIndex - previousLevelOffset]), 0, GameProgress.Location.Local, null);
			}
			limit = GetStarLevelLimit(episodeIndex, levelIndex);
		}

		public static int GetStarLevelLimit(int episodeIndex, int levelIndex)
		{
			int starLevelIndex = levelIndex / LevelsPerRow;
			return GetLevels(episodeIndex)[(starLevelIndex + 1) * LevelsPerRow - 1].StarsToUnlock;
		}

		public static int GetStars(int episodeIndex, int levelIndex)
		{
			List<string> levelNames = GetLevelNames(episodeIndex);
			return GameProgress.GetInt(ProgressKeys.LevelStars(levelNames[levelIndex]), 0, GameProgress.Location.Local, null);
		}

		public static bool IsLevelUnlocked(int episodeIndex, int levelIndex)
		{
			bool starLevel = IsStarLevel(episodeIndex, levelIndex);
			if (GameProgress.AllLevelsUnlocked() || levelIndex == 0)
			{
				return true;
			}
			if (Singleton<BuildCustomizationLoader>.Instance.CheatsEnabled && GameProgress.AllFreeLevelsUnlocked() && !IsContentLimited(episodeIndex, levelIndex))
			{
				return true;
			}
			int previousLevelIndex = PreviousNormalLevelIndex(episodeIndex, levelIndex);
			List<string> levelNames = GetLevelNames(episodeIndex);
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
			GetStarLevelStars(episodeIndex, levelIndex, out earnedStars, out requiredStars);
			return earnedStars >= requiredStars;
		}

		public static bool IsLevelCompleted(int episodeIndex, int levelIndex)
		{
			List<string> levelNames = GetLevelNames(episodeIndex);
			return GameProgress.IsLevelCompleted(levelNames[levelIndex]);
		}

		public static List<string> GetLevelNames(int episodeIndex)
		{
			List<string> levelNames = new List<string>();
			IReadOnlyList<LevelDefinition> levels = GetLevels(episodeIndex);
			for (int levelIndex = 0; levelIndex < levels.Count; levelIndex++)
			{
				levelNames.Add(levels[levelIndex].SceneName());
			}
			return levelNames;
		}

		public static bool AllBasicContentPlayed()
		{
			for (int episodeIndex = 0; episodeIndex < LevelRegistry.MainEpisodes.Count; episodeIndex++)
			{
				IReadOnlyList<LevelDefinition> levels = GetLevels(episodeIndex);
				for (int levelIndex = 0; levelIndex < levels.Count; levelIndex++)
				{
					if ((!Singleton<BuildCustomizationLoader>.Instance.IsContentLimited || !IsContentLimited(episodeIndex, levelIndex)) && !IsStarLevel(episodeIndex, levelIndex) && !IsLevelCompleted(episodeIndex, levelIndex))
					{
						return false;
					}
				}
			}
			return true;
		}

		public static bool AllNonIapContentPlayed()
		{
			for (int episodeIndex = 0; episodeIndex < LevelRegistry.MainEpisodes.Count; episodeIndex++)
			{
				IReadOnlyList<LevelDefinition> levels = GetLevels(episodeIndex);
				for (int levelIndex = 0; levelIndex < levels.Count; levelIndex++)
				{
					if ((!Singleton<BuildCustomizationLoader>.Instance.IsContentLimited || !IsContentLimited(episodeIndex, levelIndex)) && !IsLevelCompleted(episodeIndex, levelIndex))
					{
						return false;
					}
				}
			}
			foreach (LevelDefinition sandbox in LevelRegistry.LevelsOf(LevelRegistry.Sandbox))
			{
				if (GameProgress.SandboxStarCount(sandbox.SceneName()) == 0 && sandbox.Identifier() != "S-F")
				{
					return false;
				}
			}
			return true;
		}

		public static bool AllContentPlayed()
		{
			for (int episodeIndex = 0; episodeIndex < LevelRegistry.MainEpisodes.Count; episodeIndex++)
			{
				IReadOnlyList<LevelDefinition> levels = GetLevels(episodeIndex);
				for (int levelIndex = 0; levelIndex < levels.Count; levelIndex++)
				{
					if (!IsLevelCompleted(episodeIndex, levelIndex))
					{
						return false;
					}
				}
			}
			foreach (LevelDefinition sandbox in LevelRegistry.LevelsOf(LevelRegistry.Sandbox))
			{
				if (GameProgress.SandboxStarCount(sandbox.SceneName()) == 0)
				{
					return false;
				}
			}
			return true;
		}

		public static int PreviousNormalLevelIndex(int episodeIndex, int levelIndex)
		{
			return (!IsStarLevel(episodeIndex, levelIndex - 1)) ? (levelIndex - 1) : (levelIndex - 2);
		}

		private static IReadOnlyList<LevelDefinition> GetLevels(int episodeIndex)
		{
			return LevelRegistry.LevelsOf(LevelRegistry.MainEpisodes[episodeIndex]);
		}

	}
}
