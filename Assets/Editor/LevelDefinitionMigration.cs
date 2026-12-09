using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseAndSwine.EditorTools
{
	/// <summary>
	/// Writes the level and episode definition assets of the level and
	/// episode definitions note (D2) from the episode prefabs, through Unity's
	/// serialization, and points GameData at them. A one-off tool: delete it
	/// with the episode prefabs.
	///
	/// Plan() only reads. It builds the registries from GameData's episode
	/// prefabs as the game did (LevelRegistry.BuildFromEpisodePrefabs), then adds what only the
	/// Editor can read: each level's loader at its path as it is on disk (the
	/// prefabs' paths differ in case), and the bundle that loader names, which
	/// a level keeps only where it is not its episode's default. An episode's
	/// default bundle is the one its button falls back to today: a main
	/// episode's from Bundle.GetAssetBundleID's table, the race levels' and
	/// the sandboxes' the two names EpisodeButton writes. DryRun(path) writes
	/// the plan as text, one line per episode and level, in registration
	/// order. Migrate() writes nothing unless the plan has no problem and
	/// Assets/LevelDefinitions does not exist; it then creates one asset per
	/// episode and level there (rs:episode_1 is episode_1.asset,
	/// rs:episode_1/level_05 is episode_1/level_05.asset), sets GameData's
	/// two lists, saves, and reads the assets back to compare them with the
	/// plan line by line.
	///
	/// From a shell, with no Editor open on the project:
	///   Unity -batchmode -nographics -projectPath &lt;checkout&gt; -logFile &lt;log&gt;
	///     -executeMethod RiseAndSwine.EditorTools.LevelDefinitionMigration.RunFromCommandLine -levelDefinitionPlan &lt;file&gt; [-levelDefinitionMigrate]
	/// In the integration Editor (under tools/ci/editor_lock.py):
	///   unity command script eval --project-path &lt;checkout&gt; 'UnityEngine.Debug.Log(RiseAndSwine.EditorTools.LevelDefinitionMigration.Migrate() ?? "migrated")'
	/// </summary>
	public static class LevelDefinitionMigration
	{
		public const string Folder = "Assets/LevelDefinitions";

		private const string GameDataPath = "Assets/ScriptableObject/GameData.asset";
		private const string BundlePrefabPath = "Assets/Prefab/Bundle.prefab";
		private const string ResourcesFolder = "Assets/Resources";
		// The bundles EpisodeButton falls back to for the race levels and the
		// sandboxes.
		private const string RaceBundle = "Episode_Race_Levels";

		/// <summary>One definition to write, and the asset it goes to.</summary>
		public sealed class Entry
		{
			public string AssetPath;
			public ContentDefinition Definition;
		}

		/// <summary>
		/// The definitions to write, in registration order (each episode
		/// before its levels), or null with the problems that stop them.
		/// The caller destroys the definitions.
		/// </summary>
		public static List<Entry> Plan(List<string> problems)
		{
			GameData gameData = AssetDatabase.LoadAssetAtPath<GameData>(GameDataPath);
			GameObject bundlePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BundlePrefabPath);
			if (gameData == null || bundlePrefab == null || !bundlePrefab.TryGetComponent(out Bundle bundle))
			{
				problems.Add($"{GameDataPath} or the Bundle of {BundlePrefabPath} is missing");
				return null;
			}
			// The loaders by their path in lower case: the episode prefabs'
			// paths differ from the disk in case.
			Dictionary<string, List<string>> loaders = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { ResourcesFolder }))
			{
				string path = AssetDatabase.GUIDToAssetPath(guid);
				string key = path.ToLowerInvariant();
				if (!loaders.TryGetValue(key, out List<string> paths))
				{
					loaders.Add(key, paths = new List<string>());
				}
				paths.Add(path);
			}
			(Registry<EpisodeDefinition> episodes, Registry<LevelDefinition> levels) = LevelRegistry.BuildFromEpisodePrefabs(gameData);
			List<Entry> entries = new List<Entry>();
			try
			{
				foreach (EpisodeDefinition episode in episodes.All)
				{
					string defaultBundle = DefaultBundle(episode, bundle.assetBundles);
					entries.Add(new Entry
					{
						AssetPath = AssetPath(episode.Id),
						Definition = EpisodeDefinition.Create(episode.Id, episode.Kind, episode.Label, episode.Levels, defaultBundle, episode.TotalLevelCount,
							episode.ShowStarLevelTransition, episode.InFlightMusic, episode.BuildingMusic),
					});
					foreach (ResourceId id in episode.Levels)
					{
						LevelDefinition level = levels.Get(id);
						if (!loaders.TryGetValue(level.Content.ToLowerInvariant(), out List<string> paths) || paths.Count != 1)
						{
							problems.Add($"'{id}': {paths?.Count ?? 0} assets are at '{level.Content}'");
							continue;
						}
						string content = paths[0];
						LevelLoader loader = AssetDatabase.LoadAssetAtPath<GameObject>(content).GetComponent<LevelLoader>();
						if (loader == null || loader.SceneName != level.SceneName())
						{
							problems.Add($"'{id}': {content} is not the loader of {level.SceneName()}");
							continue;
						}
						string levelBundle = loader.AssetBundleName == defaultBundle ? string.Empty : loader.AssetBundleName;
						entries.Add(new Entry
						{
							AssetPath = AssetPath(id),
							Definition = LevelDefinition.Create(id, content, levelBundle, level.StarsToUnlock, level.StarBoxCount, level.LeaderboardId, level.UnlockableParts),
						});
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
			if (problems.Count > 0)
			{
				Destroy(entries);
				return null;
			}
			return entries;
		}

		/// <summary>Writes the plan to <paramref name="path" />; returns its problems, or null.</summary>
		public static string DryRun(string path)
		{
			List<string> problems = new List<string>();
			List<Entry> entries = Plan(problems);
			if (entries == null)
			{
				return string.Join("\n", problems);
			}
			File.WriteAllText(path, string.Join("\n", entries.Select(Describe)) + "\n", new UTF8Encoding(false));
			Destroy(entries);
			// The loaders were loaded only to read their scene and bundle. Not
			// in Plan: the new definitions are referenced by nothing yet, so
			// unloading there would destroy them before Migrate saves them.
			EditorUtility.UnloadUnusedAssetsImmediate();
			return null;
		}

		/// <summary>Writes the definition assets and points GameData at them; returns the problems, or null.</summary>
		public static string Migrate()
		{
			if (AssetDatabase.IsValidFolder(Folder))
			{
				return $"{Folder} already exists; delete it to migrate again";
			}
			List<string> problems = new List<string>();
			List<Entry> entries = Plan(problems);
			if (entries == null)
			{
				return string.Join("\n", problems);
			}
			List<string> planned = entries.Select(Describe).ToList();
			AssetDatabase.CreateFolder(Path.GetDirectoryName(Folder), Path.GetFileName(Folder));
			foreach (Entry entry in entries)
			{
				string folder = Path.GetDirectoryName(entry.AssetPath).Replace('\\', '/');
				if (!AssetDatabase.IsValidFolder(folder))
				{
					AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
				}
				AssetDatabase.CreateAsset(entry.Definition, entry.AssetPath);
			}
			GameData gameData = AssetDatabase.LoadAssetAtPath<GameData>(GameDataPath);
			gameData.SetDefinitions(entries.Select(entry => entry.Definition).OfType<EpisodeDefinition>().ToList(),
				entries.Select(entry => entry.Definition).OfType<LevelDefinition>().ToList());
			EditorUtility.SetDirty(gameData);
			AssetDatabase.SaveAssets();
			// What Unity wrote, read back; the loaders go too.
			EditorUtility.UnloadUnusedAssetsImmediate();
			gameData = AssetDatabase.LoadAssetAtPath<GameData>(GameDataPath);
			List<string> written = new List<string>();
			foreach (Entry entry in entries)
			{
				written.Add(Describe(new Entry { AssetPath = entry.AssetPath, Definition = AssetDatabase.LoadAssetAtPath<ContentDefinition>(entry.AssetPath) }));
			}
			for (int i = 0; i < planned.Count; i++)
			{
				if (written[i] != planned[i])
				{
					problems.Add($"wrote {written[i]}\n  planned {planned[i]}");
				}
			}
			if (!gameData.Episodes.Select(episode => AssetDatabase.GetAssetPath(episode)).Concat(gameData.Levels.Select(level => AssetDatabase.GetAssetPath(level)))
				.SequenceEqual(entries.Where(entry => entry.Definition is EpisodeDefinition).Concat(entries.Where(entry => entry.Definition is LevelDefinition)).Select(entry => entry.AssetPath)))
			{
				problems.Add("GameData does not list the definitions in registration order");
			}
			return problems.Count == 0 ? null : string.Join("\n", problems);
		}

		/// <summary>
		/// -levelDefinitionPlan &lt;file&gt; writes the plan; with
		/// -levelDefinitionMigrate it then migrates. Exits 1 on a problem.
		/// </summary>
		public static void RunFromCommandLine()
		{
			string[] arguments = Environment.GetCommandLineArgs();
			int planIndex = Array.IndexOf(arguments, "-levelDefinitionPlan");
			string problems = planIndex < 0 || planIndex + 1 >= arguments.Length
				? "-levelDefinitionPlan <file> is required"
				: DryRun(arguments[planIndex + 1]);
			if (problems == null && arguments.Contains("-levelDefinitionMigrate"))
			{
				problems = Migrate();
			}
			if (problems != null)
			{
				Debug.LogError(problems);
				EditorApplication.Exit(1);
				return;
			}
			EditorApplication.Exit(0);
		}

		// rs:episode_1/level_05 is Assets/LevelDefinitions/episode_1/level_05.asset.
		private static string AssetPath(ResourceId id)
		{
			string path = id.ToString();
			return Folder + "/" + path.Substring(path.IndexOf(':') + 1) + ".asset";
		}

		private static string DefaultBundle(EpisodeDefinition episode, List<LoadObject> assetBundles)
		{
			switch (episode.Kind)
			{
				case EpisodeKind.Race:
					return RaceBundle;
				case EpisodeKind.Sandbox:
					return SandboxSelector.SANDBOX_BUNDLE;
				default:
					LegacyEpisodeIds.TryGetRow(episode.Id, out LegacyEpisodeIds.Row row);
					return Bundle.GetAssetBundleID(assetBundles, row.Index);
			}
		}

		private static void Destroy(List<Entry> entries)
		{
			foreach (Entry entry in entries)
			{
				Object.DestroyImmediate(entry.Definition);
			}
		}

		// The plan's line for one definition, in the format of the dry-run
		// file: every field the game reads, as text.
		private static string Describe(Entry entry)
		{
			switch (entry.Definition)
			{
				case EpisodeDefinition episode:
					return $"episode {episode.Id} kind={episode.Kind} label={episode.Label} defaultBundle={episode.DefaultBundle} totalLevelCount={episode.TotalLevelCount} " +
						$"showStarLevelTransition={episode.ShowStarLevelTransition} inFlightMusic={Describe(episode.InFlightMusic)} buildingMusic={Describe(episode.BuildingMusic)} " +
						$"levels={string.Join(",", episode.Levels)} asset={entry.AssetPath}";
				case LevelDefinition level:
					return $"level {level.Id} content={level.Content} bundle={Or(level.Bundle)} starsToUnlock={level.StarsToUnlock} starBoxCount={level.StarBoxCount} " +
						$"leaderboardId={Or(level.LeaderboardId)} unlockableParts={Or(string.Join(",", level.UnlockableParts.Select(part => part.Part + ":" + part.Stars)))} asset={entry.AssetPath}";
				default:
					return $"missing {entry.AssetPath}";
			}
		}

		private static string Describe(BundledAsset asset) => asset.IsEmpty ? "-" : asset.Bundle + "/" + asset.Name;

		private static string Or(string text) => string.IsNullOrEmpty(text) ? "-" : text;
	}
}
