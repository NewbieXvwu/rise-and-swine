#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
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
		// Episode 2 is fourth of the main episodes (episodes 1, 3, 4, 2, 5, 6).
		private const int Episode2Index = 3;

		// The bundle of each main episode by its index: the table
		// Bundle.GetAssetBundleID had before the definitions. The race levels
		// and the sandboxes need none since their bundles, which held only
		// their binary level data, were deleted (I3 step (d)).
		private static readonly string[] s_mainEpisodeBundles =
		{
			"Episode_1_Levels", "Episode_3_Levels", "Episode_4_Levels", "Episode_2_Levels", "Episode_5_Levels", "Episode_6_Levels",
		};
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
		/// finds, with a baked level; and its bundle is its main episode's
		/// (no level names its own), a bundle Bundle.prefab lists, or none
		/// for the race levels and the sandboxes.
		/// </summary>
		public static string CheckRegistries(Object asset)
		{
			GameData gameData = (GameData)asset;
			List<string> errors = new List<string>();
			(Registry<EpisodeDefinition> episodes, Registry<LevelDefinition> levels) = LevelRegistry.Build(gameData);
			HashSet<string> listed = new HashSet<string>(ListedBundles(), StringComparer.Ordinal);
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
						if (levelLoader.BakedLevel == null)
						{
							errors.Add($"'{id}': {level.Content} refers to no baked level");
						}
						string expected = LegacyEpisodeIds.TryGetRow(episode.Id, out LegacyEpisodeIds.Row row) && row.Index != LegacyEpisodeIds.NoIndex
							? s_mainEpisodeBundles[row.Index] : string.Empty;
						// The rule of LevelRegistry.BundleOf, from the definitions
						// this check built: BundleOf itself reads the registries
						// GameManager.Initialize fills, and an edit mode check must
						// not initialize the game's statics.
						string bundle = level.Bundle.Length > 0 ? level.Bundle : episode.DefaultBundle;
						if (level.Bundle.Length > 0 || bundle != expected)
						{
							errors.Add($"'{id}' loads the bundle '{bundle}' (its own '{level.Bundle}'), not '{expected}'");
						}
						else if (bundle.Length > 0 && !listed.Contains(bundle))
						{
							errors.Add($"'{id}' loads the bundle {bundle}, which Bundle.prefab does not list");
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
		/// its main episode's bundle, as it did before the definitions; a race
		/// or sandbox button names no bundle, and is available without one.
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
				string expected = button.Type == GameManager.EpisodeType.Normal ? s_mainEpisodeBundles[button.Index] : string.Empty;
				string actual = EpisodeButton.BundleName(button.Type, button.Index, button.OwnBundleName, mainEpisodes, episodes);
				if (!string.IsNullOrEmpty(button.OwnBundleName) || actual != expected)
				{
					errors.Add($"{prefab.name} waits for '{actual}' (its own '{button.OwnBundleName}'), not '{expected}'");
				}
				if (button.Type != GameManager.EpisodeType.Normal && !EpisodeButton.IsAvailable(actual))
				{
					errors.Add($"{prefab.name} is unavailable without a bundle");
				}
			}
			if (buttons != EpisodeButtonCount)
			{
				errors.Add($"{buttons} prefabs have an EpisodeButton, not {EpisodeButtonCount}");
			}
			return errors.Count == 0 ? null : string.Join("\n", errors);
		}

		// The bundles Bundle.prefab registers (Bundle.assetBundles), which the
		// game can load.
		private static IEnumerable<string> ListedBundles()
		{
			Bundle bundle = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Bundle.prefab").GetComponent<Bundle>();
			return bundle.assetBundles.Select(entry => entry.assetBundleId);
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
