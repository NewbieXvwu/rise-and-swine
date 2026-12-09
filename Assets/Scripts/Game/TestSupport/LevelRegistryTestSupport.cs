#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Edit mode checks of the level and episode tables and registries (the
	/// level and episode definitions note, I3 D1) for LevelRegistryTests, which
	/// lives in an asmdef and calls these through reflection. Each check
	/// returns what went wrong, or null, and destroys the definitions it made.
	/// </summary>
	public static class LevelRegistryTestSupport
	{
		private const int LevelCount = 277;
		private const int EpisodeCount = 8;
		// Episode 2 is fourth in GameData.m_episodeLevels (episodes 1, 3, 4, 2, 5, 6).
		private const int Episode2Index = 3;

		/// <summary>
		/// The frozen tables describe GameData exactly: each main episode's name
		/// and index in m_episodeLevels, each level's scene name and index in its
		/// episode's list, each race level's and sandbox's identifier and index,
		/// every level ID under its episode's ID, and no row for anything else.
		/// </summary>
		public static string CheckTablesMatchGameData(Object asset)
		{
			GameData gameData = (GameData)asset;
			List<string> errors = new List<string>();
			HashSet<ResourceId> levelsSeen = new HashSet<ResourceId>();
			HashSet<ResourceId> episodesSeen = new HashSet<ResourceId>();
			void Episode(string name, int index, IEnumerable<(string Scene, string Identifier)> levels)
			{
				LegacyEpisodeIds.Row episode = LegacyEpisodeIds.InTableOrder.FirstOrDefault(row => row.Name == name);
				if (!episode.Id.IsValid)
				{
					errors.Add($"the episode {name} has no row");
					return;
				}
				episodesSeen.Add(episode.Id);
				if (episode.Index != index)
				{
					errors.Add($"{name} is index {index} in GameData, {episode.Index} in the table");
				}
				int levelIndex = 0;
				foreach ((string scene, string identifier) in levels)
				{
					LegacyLevelIds.Row level = LegacyLevelIds.InTableOrder.FirstOrDefault(row => row.SceneName == scene);
					if (!level.Id.IsValid)
					{
						errors.Add($"{name}'s level {scene} has no row");
					}
					else
					{
						levelsSeen.Add(level.Id);
						if (level.Index != levelIndex || level.Identifier != identifier ||
							!level.Id.ToString().StartsWith(episode.Id + "/", StringComparison.Ordinal))
						{
							errors.Add($"{scene}: GameData has it at {levelIndex} in {episode.Id} as '{identifier}', the table '{level.Id}' at {level.Index} as '{level.Identifier}'");
						}
					}
					levelIndex++;
				}
			}
			for (int i = 0; i < gameData.m_episodeLevels.Count; i++)
			{
				Episode episode = gameData.m_episodeLevels[i];
				Episode(episode.Name, i, episode.LevelInfos.Select(level => (level.sceneName, string.Empty)));
			}
			Episode(gameData.m_raceLevels.Name, LegacyEpisodeIds.NoIndex, gameData.m_raceLevels.Levels.Select(level => (level.SceneName, level.m_identifier)));
			Episode(gameData.m_sandboxLevels.Name, LegacyEpisodeIds.NoIndex, gameData.m_sandboxLevels.Levels.Select(level => (level.SceneName, level.m_identifier)));
			if (levelsSeen.Count != LevelCount || LegacyLevelIds.InTableOrder.Count != LevelCount)
			{
				errors.Add($"GameData lists {levelsSeen.Count} of the table's levels; the table has {LegacyLevelIds.InTableOrder.Count}, the game {LevelCount}");
			}
			if (episodesSeen.Count != EpisodeCount || LegacyEpisodeIds.InTableOrder.Count != EpisodeCount)
			{
				errors.Add($"GameData lists {episodesSeen.Count} of the table's episodes; the table has {LegacyEpisodeIds.InTableOrder.Count}, the game {EpisodeCount}");
			}
			return errors.Count == 0 ? null : string.Join("\n", errors);
		}

		/// <summary>
		/// The registries list the episodes in table order and each episode's
		/// levels in its GameData list's order; every level's content is the
		/// loader path GameData stores, and loading it as the game does finds a
		/// loader of that level's scene. Both registries are frozen.
		/// </summary>
		public static string CheckRegistries(Object asset)
		{
			GameData gameData = (GameData)asset;
			List<string> errors = new List<string>();
			(Registry<EpisodeDefinition> episodes, Registry<LevelDefinition> levels) = LevelRegistry.Build(gameData);
			try
			{
				List<ResourceId> tableEpisodes = LegacyEpisodeIds.InTableOrder.Select(row => row.Id).ToList();
				if (!episodes.All.Select(episode => episode.Id).SequenceEqual(tableEpisodes))
				{
					errors.Add($"the episodes are {string.Join(", ", episodes.All.Select(episode => episode.Id))}, the table's {string.Join(", ", tableEpisodes)}");
				}
				List<ResourceId> listed = episodes.All.SelectMany(episode => episode.Levels).ToList();
				if (!levels.All.Select(level => level.Id).SequenceEqual(listed))
				{
					errors.Add("the levels are not registered in the episodes' order");
				}
				if (!listed.SequenceEqual(LegacyLevelIds.InTableOrder.Select(row => row.Id)))
				{
					errors.Add("the episodes' levels are not the table's, in its order");
				}
				Dictionary<string, string> loaderPaths = gameData.m_episodeLevels.SelectMany(episode => episode.LevelInfos)
					.Select(level => (level.sceneName, level.levelLoaderPath))
					.Concat(gameData.m_raceLevels.Levels.Select(level => (level.SceneName, level.m_levelLoaderPath)))
					.Concat(gameData.m_sandboxLevels.Levels.Select(level => (level.SceneName, level.m_levelLoaderPath)))
					.ToDictionary(level => level.Item1, level => level.Item2, StringComparer.Ordinal);
				foreach (LevelDefinition level in levels.All)
				{
					LegacyLevelIds.TryGetRow(level.Id, out LegacyLevelIds.Row row);
					if (!loaderPaths.TryGetValue(row.SceneName ?? string.Empty, out string path) || level.Content != path)
					{
						errors.Add($"'{level.Id}' has the content '{level.Content}', GameData the loader '{path}'");
						continue;
					}
					// As GameManager.CurrentLevelLoader loads it.
					string resource = path.Remove(0, "Assets/Resources/".Length);
					resource = resource.Remove(resource.LastIndexOf('.'));
					GameObject loader = Resources.Load<GameObject>(resource);
					if (loader == null || !loader.TryGetComponent(out LevelLoader levelLoader) || levelLoader.SceneName != row.SceneName)
					{
						errors.Add($"'{level.Id}': {resource} is not a loader of {row.SceneName}");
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
				foreach (ContentDefinition definition in episodes.All.Cast<ContentDefinition>().Concat(levels.All))
				{
					Object.DestroyImmediate(definition);
				}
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
