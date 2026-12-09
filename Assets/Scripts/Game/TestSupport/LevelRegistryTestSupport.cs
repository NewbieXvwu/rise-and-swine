#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Edit mode checks of the level and episode tables, definition assets and
	/// registries (the level and episode definitions note, I3) for
	/// LevelRegistryTests, which lives in an asmdef and calls these through
	/// reflection. Each check returns what went wrong, or null, and destroys
	/// the definitions it made in memory, never GameData's assets.
	/// </summary>
	public static class LevelRegistryTestSupport
	{
		private const int LevelCount = 277;
		private const int EpisodeCount = 8;
		// Episode 2 is fourth in GameData.m_episodeLevels (episodes 1, 3, 4, 2, 5, 6).
		private const int Episode2Index = 3;
		private const int LevelsPerRow = 5;
		private const int Episode5Index = 4;
		// Episode 5 lists nine star level limits for its six star levels.
		private const int Episode5UnreadLimits = 3;
		private const int RaceIdentifierPrefixLength = 2;

		// The bundle each episode button fell back to before the definitions:
		// Bundle.GetAssetBundleID's table for a main episode's index, and the
		// two names EpisodeButton wrote for the race levels and the sandboxes.
		private static readonly string[] s_mainEpisodeBundles =
		{
			"Episode_1_Levels", "Episode_3_Levels", "Episode_4_Levels", "Episode_2_Levels", "Episode_5_Levels", "Episode_6_Levels",
		};
		private const string RaceBundle = "Episode_Race_Levels";
		private const string SandboxBundle = "Episode_Sandbox_Levels";
		private const int EpisodeButtonCount = 16;

		/// <summary>
		/// The frozen tables describe GameData's definitions exactly: the
		/// episodes in table order, the main episodes Normal and in index
		/// order, then the race levels and the sandboxes; each episode's levels
		/// the table's rows of that episode in index order, under the episode's
		/// ID; and GameData's levels those, episode by episode.
		/// </summary>
		public static string CheckTablesMatchGameData(Object asset)
		{
			GameData gameData = (GameData)asset;
			List<string> errors = new List<string>();
			List<ResourceId> episodes = gameData.Episodes.Select(episode => episode != null ? episode.Id : ResourceId.None).ToList();
			if (!episodes.SequenceEqual(LegacyEpisodeIds.InTableOrder.Select(row => row.Id)) || LegacyEpisodeIds.InTableOrder.Count != EpisodeCount)
			{
				errors.Add($"GameData lists the episodes {string.Join(", ", episodes)}, the table {string.Join(", ", LegacyEpisodeIds.InTableOrder.Select(row => row.Id))}");
				return string.Join("\n", errors);
			}
			List<ResourceId> listed = new List<ResourceId>();
			foreach (EpisodeDefinition episode in gameData.Episodes)
			{
				LegacyEpisodeIds.TryGetRow(episode.Id, out LegacyEpisodeIds.Row row);
				EpisodeKind kind = row.Index != LegacyEpisodeIds.NoIndex ? EpisodeKind.Normal : episode.Id == LegacyEpisodeIds.Race ? EpisodeKind.Race : EpisodeKind.Sandbox;
				if (episode.Kind != kind)
				{
					errors.Add($"'{episode.Id}' is {episode.Kind}, not {kind}");
				}
				if (row.Index != LegacyEpisodeIds.NoIndex && LegacyEpisodeIds.MainEpisodes[row.Index] != episode.Id)
				{
					errors.Add($"'{episode.Id}' is not the main episode {row.Index}");
				}
				List<ResourceId> tableLevels = LegacyLevelIds.InTableOrder.Where(level => level.Id.ToString().StartsWith(episode.Id + "/", StringComparison.Ordinal))
					.OrderBy(level => level.Index).Select(level => level.Id).ToList();
				if (!episode.Levels.SequenceEqual(tableLevels))
				{
					errors.Add($"'{episode.Id}' lists {string.Join(", ", episode.Levels)}, the table {string.Join(", ", tableLevels)}");
				}
				listed.AddRange(episode.Levels);
			}
			List<ResourceId> levels = gameData.Levels.Select(level => level != null ? level.Id : ResourceId.None).ToList();
			if (!levels.SequenceEqual(listed) || !listed.SequenceEqual(LegacyLevelIds.InTableOrder.Select(row => row.Id)) || listed.Count != LevelCount)
			{
				errors.Add($"GameData lists {levels.Count} levels, its episodes {listed.Count}, the table {LegacyLevelIds.InTableOrder.Count}; not the same, in the same order");
			}
			return errors.Count == 0 ? null : string.Join("\n", errors);
		}

		/// <summary>
		/// The registries hold GameData's definitions in its order and are
		/// frozen. Every level's content is the path of one asset, as it is on
		/// disk, a loader of the level's scene that loading it as the game does
		/// finds; and its bundle, its own or its episode's default, is the one
		/// that loader names.
		/// </summary>
		public static string CheckRegistries(Object asset)
		{
			GameData gameData = (GameData)asset;
			List<string> errors = new List<string>();
			(Registry<EpisodeDefinition> episodes, Registry<LevelDefinition> levels) = LevelRegistry.Build(gameData);
			try
			{
				if (!episodes.All.SequenceEqual(gameData.Episodes) || !levels.All.SequenceEqual(gameData.Levels))
				{
					errors.Add("the registries do not hold GameData's definitions in its order");
				}
				foreach (EpisodeDefinition episode in episodes.All)
				{
					foreach (ResourceId id in episode.Levels)
					{
						LevelDefinition level = levels.Get(id);
						string onDisk = AssetDatabase.GUIDToAssetPath(AssetDatabase.AssetPathToGUID(level.Content));
						if (onDisk != level.Content)
						{
							errors.Add($"'{id}': the content '{level.Content}' is '{onDisk}' on disk");
							continue;
						}
						GameObject loader = LevelRegistry.LoadContent(level);
						if (loader == null || !loader.TryGetComponent(out LevelLoader levelLoader) || levelLoader.SceneName != level.SceneName())
						{
							errors.Add($"'{id}': {level.Content} is not a loader of {level.SceneName()}");
							continue;
						}
						string bundle = level.Bundle.Length > 0 ? level.Bundle : episode.DefaultBundle;
						if (bundle != levelLoader.AssetBundleName)
						{
							errors.Add($"'{id}' loads the bundle {bundle}, its loader names {levelLoader.AssetBundleName}");
						}
					}
				}
				try
				{
					levels.Register(LevelDefinition.Create(ResourceId.Parse("rs:level_registry_test/late"), string.Empty));
					errors.Add("the level registry is not frozen");
				}
				catch (InvalidOperationException)
				{
				}
			}
			finally
			{
				// The definitions are GameData's assets; only the one made here goes.
				foreach (LevelDefinition late in Resources.FindObjectsOfTypeAll<LevelDefinition>().Where(level => level.Id.ToString() == "rs:level_registry_test/late"))
				{
					Object.DestroyImmediate(late);
				}
				// The 277 loader prefabs and what they reference were loaded only
				// for this check.
				UnityEditor.EditorUtility.UnloadUnusedAssetsImmediate();
			}
			return errors.Count == 0 ? null : string.Join("\n", errors);
		}

		/// <summary>
		/// Each of the 16 episode button prefabs makes itself unavailable on
		/// the bundle it did before the definitions: its own when it names one
		/// (the four sandboxes in Episode_Sandbox_Levels_2), otherwise its main
		/// episode's, the race levels' or the sandboxes'.
		/// </summary>
		public static string CheckEpisodeButtons(Object asset)
		{
			GameData gameData = (GameData)asset;
			List<string> errors = new List<string>();
			(Registry<EpisodeDefinition> episodes, Registry<LevelDefinition> _) = LevelRegistry.Build(gameData);
			List<EpisodeDefinition> mainEpisodes = LegacyEpisodeIds.MainEpisodes.Select(episodes.Get).ToList();
			int buttons = 0;
			// The 16 buttons are there; the count below catches one moved away.
			foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefab" }))
			{
				GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
				if (prefab == null || !prefab.TryGetComponent(out EpisodeButton button))
				{
					continue;
				}
				buttons++;
				string expected = !string.IsNullOrEmpty(button.OwnBundleName) ? button.OwnBundleName
					: button.Type == GameManager.EpisodeType.Normal ? s_mainEpisodeBundles[button.Index]
					: button.Type == GameManager.EpisodeType.Race ? RaceBundle
					: button.Type == GameManager.EpisodeType.Sandbox ? SandboxBundle
					: button.OwnBundleName;
				string actual = EpisodeButton.BundleName(button.Type, button.Index, button.OwnBundleName, mainEpisodes, episodes);
				if (actual != expected)
				{
					errors.Add($"{prefab.name} waits for {actual}, before the definitions {expected}");
				}
			}
			if (buttons != EpisodeButtonCount)
			{
				errors.Add($"{buttons} prefabs have an EpisodeButton, not {EpisodeButtonCount}");
			}
			return errors.Count == 0 ? null : string.Join("\n", errors);
		}

		/// <summary>
		/// Every definition asset holds what the episode prefabs held, read as
		/// the game read them (LevelRegistry.BuildFromEpisodePrefabs): only a
		/// level's content (now as on disk) and the bundles (CheckRegistries)
		/// differ. It goes with the episode prefabs.
		/// </summary>
		public static string CheckAssetsMatchEpisodePrefabs(Object asset)
		{
			GameData gameData = (GameData)asset;
			List<string> errors = new List<string>();
			(Registry<EpisodeDefinition> episodes, Registry<LevelDefinition> levels) = LevelRegistry.BuildFromEpisodePrefabs(gameData);
			try
			{
				if (!gameData.Episodes.Select(episode => episode.Id).SequenceEqual(episodes.All.Select(episode => episode.Id)) ||
					!gameData.Levels.Select(level => level.Id).SequenceEqual(levels.All.Select(level => level.Id)))
				{
					errors.Add("the assets are not the episode prefabs' episodes and levels in their order");
					return string.Join("\n", errors);
				}
				foreach (EpisodeDefinition episode in gameData.Episodes)
				{
					EpisodeDefinition old = episodes.Get(episode.Id);
					if (episode.Kind != old.Kind || episode.Label != old.Label || !episode.Levels.SequenceEqual(old.Levels) || episode.TotalLevelCount != old.TotalLevelCount ||
						episode.ShowStarLevelTransition != old.ShowStarLevelTransition || !Same(episode.InFlightMusic, old.InFlightMusic) || !Same(episode.BuildingMusic, old.BuildingMusic))
					{
						errors.Add($"'{episode.Id}' is not what {old.name} held");
					}
				}
				foreach (LevelDefinition level in gameData.Levels)
				{
					LevelDefinition old = levels.Get(level.Id);
					if (!string.Equals(level.Content, old.Content, StringComparison.OrdinalIgnoreCase) || level.StarsToUnlock != old.StarsToUnlock ||
						level.StarBoxCount != old.StarBoxCount || level.LeaderboardId != old.LeaderboardId ||
						!level.UnlockableParts.Select(part => (part.Part, part.Stars)).SequenceEqual(old.UnlockableParts.Select(part => (part.Part, part.Stars))))
					{
						errors.Add($"'{level.Id}' is not what {old.name} held");
					}
				}
			}
			finally
			{
				foreach (ContentDefinition definition in episodes.All.Cast<ContentDefinition>().Concat(levels.All))
				{
					Object.DestroyImmediate(definition);
				}
			}
			return errors.Count == 0 ? null : string.Join("\n", errors);
		}

		private static bool Same(BundledAsset a, BundledAsset b) => a.Bundle == b.Bundle && a.Name == b.Name;

		/// <summary>
		/// Every definition holds what its episode prefab says: a main
		/// episode's label, total level count, star level transition and own
		/// music, and its star levels' limits (every fifth level; the limits
		/// past the last star level are only episode 5's three, which the game
		/// never read); each sandbox's star boxes; each race level's
		/// leaderboard and unlockable parts, listed in the race levels' order
		/// with the level number the game showed, the identifier without its
		/// "R-".
		/// </summary>
		public static string CheckDefinitionData(Object asset)
		{
			GameData gameData = (GameData)asset;
			List<string> errors = new List<string>();
			(Registry<EpisodeDefinition> episodes, Registry<LevelDefinition> levels) = LevelRegistry.BuildFromEpisodePrefabs(gameData);
			try
			{
				int unreadLimits = 0;
				for (int i = 0; i < gameData.m_episodeLevels.Count; i++)
				{
					Episode episode = gameData.m_episodeLevels[i];
					EpisodeDefinition definition = episodes.Get(LegacyEpisodeIds.FromName(episode.Name));
					if (definition.Kind != EpisodeKind.Normal || definition.Label != episode.Label || definition.TotalLevelCount != episode.TotalLevelCount ||
						definition.ShowStarLevelTransition != episode.m_showStarLevelTransition || definition.DefaultBundle.Length != 0)
					{
						errors.Add($"'{definition.Id}' is not {episode.Name}");
					}
					CheckMusic(errors, definition.Id + " in flight", definition.InFlightMusic, episode.OverrideInFlightMusic, episode.InFlightMusicAsset);
					CheckMusic(errors, definition.Id + " building", definition.BuildingMusic, episode.OverrideBuildMusic, episode.BuildingMusicAsset);
					int starLevels = 0;
					for (int j = 0; j < definition.Levels.Count; j++)
					{
						LevelDefinition level = levels.Get(definition.Levels[j]);
						int expected = 0;
						if (j % LevelsPerRow == LevelsPerRow - 1)
						{
							if (starLevels >= episode.StarLevelLimits.Count)
							{
								errors.Add($"{episode.Name} has no limit for its star level {j}");
							}
							else
							{
								expected = episode.StarLevelLimits[starLevels];
							}
							starLevels++;
						}
						if (level.StarsToUnlock != expected || level.StarBoxCount != 0 || level.LeaderboardId.Length != 0 || level.UnlockableParts.Count != 0 || level.Bundle.Length != 0)
						{
							errors.Add($"'{level.Id}' needs {level.StarsToUnlock} stars, {episode.Name} says {expected}");
						}
					}
					unreadLimits += Math.Max(0, episode.StarLevelLimits.Count - starLevels);
				}
				Episode episode5 = gameData.m_episodeLevels[Episode5Index];
				if (unreadLimits != Episode5UnreadLimits || episode5.StarLevelLimits.Count - episode5.LevelInfos.Count / LevelsPerRow != Episode5UnreadLimits)
				{
					errors.Add($"{unreadLimits} star level limits are past the last star level, not episode 5's three");
				}
				foreach (SandboxLevels.LevelData sandbox in gameData.m_sandboxLevels.Levels)
				{
					LevelDefinition level = levels.Get(LegacyLevelIds.FromSceneName(sandbox.SceneName));
					if (level.StarBoxCount != sandbox.m_starBoxCount || level.Identifier() != sandbox.m_identifier || level.StarsToUnlock != 0 || level.UnlockableParts.Count != 0)
					{
						errors.Add($"'{level.Id}' has {level.StarBoxCount} star boxes, {sandbox.m_identifier} {sandbox.m_starBoxCount}");
					}
				}
				if (!gameData.m_raceLevels.LevelUnlockables.Select(unlockables => unlockables.m_identifier).SequenceEqual(gameData.m_raceLevels.Levels.Select(race => race.m_identifier)))
				{
					errors.Add("the race levels' unlockable parts are not listed in the race levels' order");
				}
				foreach (RaceLevels.LevelData race in gameData.m_raceLevels.Levels)
				{
					LevelDefinition level = levels.Get(LegacyLevelIds.FromSceneName(race.SceneName));
					RaceLevels.LevelUnlockablePartsData unlockables = gameData.m_raceLevels.GetLevelUnlockableData(race.m_identifier);
					if (level.LeaderboardId != race.m_leaderboardId || level.Identifier() != race.m_identifier || unlockables == null ||
						unlockables.m_levelNumber != race.m_identifier.Substring(RaceIdentifierPrefixLength) ||
						!level.UnlockableParts.Select(part => (part.Part, part.Stars)).SequenceEqual(unlockables.m_tiers.Select(tier => (LegacyPartIds.ToId(tier.m_part), tier.m_starLimit))))
					{
						errors.Add($"'{level.Id}' is not the race level {race.m_identifier}");
					}
				}
			}
			finally
			{
				foreach (ContentDefinition definition in episodes.All.Cast<ContentDefinition>().Concat(levels.All))
				{
					Object.DestroyImmediate(definition);
				}
			}
			return errors.Count == 0 ? null : string.Join("\n", errors);
		}

		private static void CheckMusic(List<string> errors, string what, BundledAsset music, bool overridden, BundleDataObject data)
		{
			BundledAsset expected = overridden ? new BundledAsset(data.AssetBundle, data.AssetName) : default;
			if (music.Bundle != expected.Bundle || music.Name != expected.Name || music.IsEmpty == overridden)
			{
				errors.Add($"{what}: '{music.Bundle}/{music.Name}', the episode overrides it ({overridden}) with '{data.AssetBundle}/{data.AssetName}'");
			}
		}

		/// <summary>
		/// The lookups: a scene name and an ID find their row, a scene name
		/// without one logs an error (FromSceneName) or not (TryFromSceneName),
		/// and an episode name without a row logs an error.
		/// </summary>
		public static string CheckLookups()
		{
			List<string> errors = new List<string>();
			if (LegacyLevelIds.FromSceneName("Level_05") != ResourceId.Parse("rs:episode_1/level_05"))
			{
				errors.Add("Level_05 is not rs:episode_1/level_05");
			}
			if (!LegacyLevelIds.TryGetRow(ResourceId.Parse("rs:sandbox/episode_6_dark_sandbox"), out LegacyLevelIds.Row dark) ||
				dark.SceneName != "Episode_6_Dark Sandbox" || dark.Identifier != "S-D")
			{
				errors.Add("rs:sandbox/episode_6_dark_sandbox is not the dark sandbox S-D");
			}
			if (LegacyLevelIds.TryFromSceneName("NotALevel", out ResourceId none) || none != ResourceId.None)
			{
				errors.Add("NotALevel has an ID");
			}
			if (LegacyLevelIds.FromSceneName("NotALevel") != ResourceId.None)
			{
				errors.Add("FromSceneName(NotALevel) is not None");
			}
			if (LegacyEpisodeIds.FromName("Episode2LevelSelection") != ResourceId.Parse("rs:episode_2") ||
				!LegacyEpisodeIds.TryGetRow(ResourceId.Parse("rs:episode_2"), out LegacyEpisodeIds.Row episode2) || episode2.Index != Episode2Index)
			{
				errors.Add("episode 2 is not rs:episode_2 at index 3");
			}
			if (LegacyEpisodeIds.FromName("NotAnEpisode") != ResourceId.None)
			{
				errors.Add("FromName(NotAnEpisode) is not None");
			}
			return errors.Count == 0 ? null : string.Join("\n", errors);
		}
	}
}
#endif
