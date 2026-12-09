using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>
	/// The frozen table between the game's own episodes and their resource
	/// IDs (the level and episode definitions note, I3). An episode's name is
	/// its level selection scene, which save keys are built from
	/// (<c>Episode1LevelSelection_3starred</c>); a main episode's index is its
	/// place in <c>GameData.m_episodeLevels</c>, which is episodes 1, 3, 4, 2,
	/// 5, 6 in that order, and which save keys and saved values use
	/// (<c>MinimumLockedLevel1</c> is episode 3's). Every old value enters and
	/// leaves through this table only.
	/// </summary>
	/// <remarks>
	/// The rows are literals, in the order the episodes are registered, and
	/// match tools/namecheck/expected/legacy-episode-ids.txt: namecheck checks
	/// that a row is never removed or changed. The race levels and the
	/// sandboxes have no index (-1), as today. Building the table only parses
	/// its IDs: it calls no Unity API and no <c>UnityEngine.Random</c>.
	/// </remarks>
	public static class LegacyEpisodeIds
	{
		/// <summary>The index of an episode that is not a main episode.</summary>
		public const int NoIndex = -1;

		private static readonly Row[] s_rows =
		{
			new Row("rs:episode_1", "Episode1LevelSelection", 0),
			new Row("rs:episode_3", "Episode3LevelSelection", 1),
			new Row("rs:episode_4", "Episode4LevelSelection", 2),
			new Row("rs:episode_2", "Episode2LevelSelection", 3),
			new Row("rs:episode_5", "Episode5LevelSelection", 4),
			new Row("rs:episode_6", "Episode6LevelSelection", 5),
			new Row("rs:race", "RaceLevelSelection", -1),
			new Row("rs:sandbox", "SandboxLevelSelection", -1),
		};

		private static readonly ReadOnlyCollection<Row> s_inTableOrder = new ReadOnlyCollection<Row>(s_rows);
		private static readonly Dictionary<string, Row> s_byName = new Dictionary<string, Row>(StringComparer.Ordinal);
		private static readonly Dictionary<ResourceId, Row> s_byId = new Dictionary<ResourceId, Row>();

		// The rows of the main episodes come first, in index order.
		private static readonly ReadOnlyCollection<ResourceId> s_mainEpisodes =
			new ReadOnlyCollection<ResourceId>(Array.ConvertAll(Array.FindAll(s_rows, row => row.Index != NoIndex), row => row.Id));

		static LegacyEpisodeIds()
		{
			// Lookups only: nothing enumerates these dictionaries.
			foreach (Row row in s_rows)
			{
				s_byName.Add(row.Name, row);
				s_byId.Add(row.Id, row);
			}
		}

		/// <summary>The rows, in table order.</summary>
		public static IReadOnlyList<Row> InTableOrder => s_inTableOrder;

		/// <summary>
		/// The ID of the episode named <paramref name="name" /> (its level
		/// selection scene). A name without a row logs an error and returns
		/// <see cref="ResourceId.None" />.
		/// </summary>
		public static ResourceId FromName(string name)
		{
			if (name != null && s_byName.TryGetValue(name, out Row row))
			{
				return row.Id;
			}
			Debug.LogError($"{nameof(LegacyEpisodeIds)}: '{name}' is not one of the game's own episodes.");
			return ResourceId.None;
		}

		/// <summary>The race levels' episode.</summary>
		public static readonly ResourceId Race = ResourceId.Parse("rs:race");

		/// <summary>The sandboxes' episode.</summary>
		public static readonly ResourceId Sandbox = ResourceId.Parse("rs:sandbox");

		/// <summary>
		/// The IDs of the main episodes, by their index: <c>[3]</c> is
		/// <c>rs:episode_2</c>.
		/// </summary>
		public static IReadOnlyList<ResourceId> MainEpisodes => s_mainEpisodes;

		/// <summary>
		/// The row of <paramref name="id" />. An ID without a row, such as a
		/// mod's episode, returns false without logging.
		/// </summary>
		public static bool TryGetRow(ResourceId id, out Row row)
		{
			return s_byId.TryGetValue(id, out row);
		}

		/// <summary>
		/// The name of <paramref name="episode" />: its level selection scene,
		/// which its save keys are built from. An episode without a row, such
		/// as a mod's, logs an error and returns null.
		/// </summary>
		public static string SceneName(this EpisodeDefinition episode)
		{
			return GetRow(episode).Name;
		}

		private static Row GetRow(EpisodeDefinition episode)
		{
			if (episode != null && s_byId.TryGetValue(episode.Id, out Row row))
			{
				return row;
			}
			Debug.LogError($"{nameof(LegacyEpisodeIds)}: '{(episode != null ? episode.Id.ToString() : "null")}' is not one of the game's own episodes.");
			return default;
		}

		/// <summary>One row of the table.</summary>
		public readonly struct Row
		{
			internal Row(string id, string name, int index)
			{
				Id = ResourceId.Parse(id);
				Name = name;
				Index = index;
			}

			/// <summary>The episode's resource ID.</summary>
			public ResourceId Id { get; }

			/// <summary>The episode's name: its level selection scene.</summary>
			public string Name { get; }

			/// <summary>The episode's index in <c>GameData.m_episodeLevels</c>, or <see cref="NoIndex" />.</summary>
			public int Index { get; }
		}
	}
}
