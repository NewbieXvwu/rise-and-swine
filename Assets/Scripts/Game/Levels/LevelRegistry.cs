using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>
	/// The game's episodes and levels by resource ID (the level and episode
	/// definitions note, I3): the definition assets <see cref="GameData" />
	/// lists, the main episodes in their index order, then the race levels and
	/// the sandboxes, and the levels episode by episode in each episode's
	/// order. Both registries are frozen once built.
	/// </summary>
	/// <remarks>
	/// <see cref="GameManager" /> builds them in <c>Awake</c>, next to the part
	/// registry. Building registers the definitions GameData already holds: it
	/// loads no level, instantiates nothing, runs no component callback and
	/// calls no <c>UnityEngine.Random</c>. A level's content stays a path
	/// until the level is entered (<see cref="LoadContent" />), so the list of
	/// every level loads none of them.
	/// The game reads episodes and levels only through here: the main
	/// episodes by their index (<see cref="MainEpisodes" />), the race levels
	/// and sandboxes by their episodes, and each episode's levels resolved
	/// once, after the registries are frozen (<see cref="LevelsOf" />).
	/// </remarks>
	public static class LevelRegistry
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_source = null;
			s_episodes = null;
			s_levels = null;
			s_mainEpisodes = null;
			s_episodeLevels = null;
			s_episodeOfLevel = null;
		}

		// Every row of five levels of a main episode ends in its star level.
		private const int LevelsPerRow = 5;

		private static GameData s_source;
		private static Registry<EpisodeDefinition> s_episodes;
		private static Registry<LevelDefinition> s_levels;
		private static ReadOnlyCollection<EpisodeDefinition> s_mainEpisodes;
		// Lookups only: nothing enumerates it, so no order depends on a hash.
		private static Dictionary<ResourceId, ReadOnlyCollection<LevelDefinition>> s_episodeLevels;
		// Lookups only, as above: the first episode that lists each level.
		private static Dictionary<ResourceId, EpisodeDefinition> s_episodeOfLevel;

		/// <summary>
		/// The episodes: the main episodes in <see cref="GameData.m_episodeLevels" />
		/// order, then the race levels and the sandboxes. Null, with an error,
		/// before <see cref="Initialize" /> has run.
		/// </summary>
		public static Registry<EpisodeDefinition> Episodes
		{
			get
			{
				if (s_episodes == null)
				{
					Debug.LogError($"{nameof(LevelRegistry)}: the episodes were read before {nameof(GameManager)} registered them.");
				}
				return s_episodes;
			}
		}

		/// <summary>
		/// The levels, episode by episode in <see cref="Episodes" /> order. Null,
		/// with an error, before <see cref="Initialize" /> has run.
		/// </summary>
		public static Registry<LevelDefinition> Levels
		{
			get
			{
				if (s_levels == null)
				{
					Debug.LogError($"{nameof(LevelRegistry)}: the levels were read before {nameof(GameManager)} registered them.");
				}
				return s_levels;
			}
		}

		/// <summary>
		/// The main episodes by their index (<see cref="LegacyEpisodeIds" />),
		/// which save keys and saved values use: <c>[3]</c> is episode 2.
		/// Null, with an error, before <see cref="Initialize" /> has run.
		/// </summary>
		public static IReadOnlyList<EpisodeDefinition> MainEpisodes
		{
			get
			{
				if (s_mainEpisodes == null)
				{
					Debug.LogError($"{nameof(LevelRegistry)}: the main episodes were read before {nameof(GameManager)} registered them.");
				}
				return s_mainEpisodes;
			}
		}

		/// <summary>The race levels' episode.</summary>
		public static EpisodeDefinition Race => Episodes.Get(LegacyEpisodeIds.Race);

		/// <summary>The sandboxes' episode.</summary>
		public static EpisodeDefinition Sandbox => Episodes.Get(LegacyEpisodeIds.Sandbox);

		/// <summary>
		/// The levels of <paramref name="episode" />, in its order, resolved
		/// through <see cref="Levels" /> when the registries were built. An
		/// episode that was not registered logs an error and has none.
		/// </summary>
		public static IReadOnlyList<LevelDefinition> LevelsOf(EpisodeDefinition episode)
		{
			if (s_episodeLevels == null)
			{
				Debug.LogError($"{nameof(LevelRegistry)}: the levels were read before {nameof(GameManager)} registered them.");
				return Array.Empty<LevelDefinition>();
			}
			if (episode == null || !s_episodeLevels.TryGetValue(episode.Id, out ReadOnlyCollection<LevelDefinition> levels))
			{
				Debug.LogError($"{nameof(LevelRegistry)}: '{(episode != null ? episode.Id.ToString() : "null")}' is not a registered episode.");
				return Array.Empty<LevelDefinition>();
			}
			return levels;
		}

		/// <summary>
		/// The level of <paramref name="episode" /> with the sandbox or race
		/// identifier <paramref name="identifier" /> (<c>S-1</c>, <c>R-1</c>),
		/// or null without logging: a miss is normal for some callers.
		/// </summary>
		public static LevelDefinition FindByIdentifier(EpisodeDefinition episode, string identifier)
		{
			int index = IndexOfIdentifier(episode, identifier);
			return index < 0 ? null : LevelsOf(episode)[index];
		}

		/// <summary>
		/// <see cref="FindByIdentifier" /> for callers that cannot do without
		/// the level: a miss logs an error and returns null, so the caller
		/// fails the way it always did.
		/// </summary>
		public static LevelDefinition GetRequiredByIdentifier(EpisodeDefinition episode, string identifier)
		{
			LevelDefinition level = FindByIdentifier(episode, identifier);
			if (level == null)
			{
				Debug.LogError($"{nameof(LevelRegistry)}: '{(episode != null ? episode.Id.ToString() : "null")}' has no level with the identifier '{identifier}'.");
			}
			return level;
		}

		/// <summary>
		/// The index in <paramref name="episode" /> of the level with the
		/// identifier <paramref name="identifier" />, or -1 without logging.
		/// </summary>
		public static int IndexOfIdentifier(EpisodeDefinition episode, string identifier)
		{
			IReadOnlyList<LevelDefinition> levels = LevelsOf(episode);
			for (int i = 0; i < levels.Count; i++)
			{
				if (levels[i].Identifier() == identifier)
				{
					return i;
				}
			}
			return -1;
		}

		/// <summary>
		/// The asset bundle the game loads before it enters
		/// <paramref name="level" />: the level's own
		/// (<see cref="LevelDefinition.Bundle" />), or the default of the
		/// first episode that lists it. A level no episode lists logs an error
		/// and has none.
		/// </summary>
		public static string BundleOf(LevelDefinition level)
		{
			if (level.Bundle.Length > 0)
			{
				return level.Bundle;
			}
			if (s_episodeOfLevel == null || !s_episodeOfLevel.TryGetValue(level.Id, out EpisodeDefinition episode))
			{
				Debug.LogError($"{nameof(LevelRegistry)}: no episode lists '{level.Id}', so it has no bundle.");
				return string.Empty;
			}
			return episode.DefaultBundle;
		}

		/// <summary>
		/// Loads the content of <paramref name="level" /> (<see cref="LevelDefinition.Content" />),
		/// the level's loader prefab in <c>Resources</c>. A level whose content
		/// is not there logs an error and returns null.
		/// </summary>
		public static GameObject LoadContent(LevelDefinition level)
		{
			const string resources = "Assets/Resources/";
			string path = level.Content;
			if (path == null || !path.StartsWith(resources, StringComparison.OrdinalIgnoreCase) || path.LastIndexOf('.') < resources.Length)
			{
				Debug.LogError($"{nameof(LevelRegistry)}: the content of '{level.Id}', '{path}', is not an asset in Resources.");
				return null;
			}
			path = path.Remove(0, resources.Length);
			path = path.Remove(path.LastIndexOf('.'));
			GameObject content = (GameObject)Resources.Load(path, typeof(GameObject));
			if (content == null)
			{
				Debug.LogError($"{nameof(LevelRegistry)}: the content of '{level.Id}', '{level.Content}', is not in Resources.");
			}
			return content;
		}

		/// <summary>
		/// Registers the episodes and levels of <paramref name="gameData" />,
		/// once; a second call with the same data does nothing.
		/// <see cref="GameManager" /> calls it, and so does
		/// <see cref="Saves.GameProgress" />, which can wake first.
		/// </summary>
		public static void Initialize(GameData gameData)
		{
			if (gameData == null)
			{
				Debug.LogError($"{nameof(LevelRegistry)}: there is no {nameof(GameData)} to register the levels from.");
				return;
			}
			if (ReferenceEquals(s_source, gameData) && s_episodes != null)
			{
				return;
			}
			(s_episodes, s_levels) = Build(gameData);
			List<EpisodeDefinition> mainEpisodes = new List<EpisodeDefinition>();
			foreach (ResourceId id in LegacyEpisodeIds.MainEpisodes)
			{
				if (s_episodes.TryGet(id, out EpisodeDefinition episode))
				{
					mainEpisodes.Add(episode);
				}
				else
				{
					Debug.LogError($"{nameof(LevelRegistry)}: the main episode '{id}' is not registered.");
				}
			}
			s_mainEpisodes = new ReadOnlyCollection<EpisodeDefinition>(mainEpisodes);
			s_episodeLevels = new Dictionary<ResourceId, ReadOnlyCollection<LevelDefinition>>();
			s_episodeOfLevel = new Dictionary<ResourceId, EpisodeDefinition>();
			foreach (EpisodeDefinition episode in s_episodes.All)
			{
				List<LevelDefinition> levels = new List<LevelDefinition>();
				foreach (ResourceId id in episode.Levels)
				{
					if (s_levels.TryGet(id, out LevelDefinition level))
					{
						levels.Add(level);
						s_episodeOfLevel.TryAdd(id, episode);
					}
					else
					{
						Debug.LogError($"{nameof(LevelRegistry)}: the episode '{episode.Id}' lists '{id}', which is not a registered level.");
					}
				}
				s_episodeLevels.Add(episode.Id, new ReadOnlyCollection<LevelDefinition>(levels));
			}
			s_source = gameData;
		}

		/// <summary>
		/// New frozen registries of the definitions <paramref name="gameData" />
		/// lists, in its order. An empty entry or a second definition of an ID
		/// logs an error and is left out; null <paramref name="gameData" /> logs
		/// an error and throws.
		/// </summary>
		public static (Registry<EpisodeDefinition> Episodes, Registry<LevelDefinition> Levels) Build(GameData gameData)
		{
			if (gameData == null)
			{
				Debug.LogError($"{nameof(LevelRegistry)}: there is no {nameof(GameData)} to build the levels from.");
				throw new ArgumentNullException(nameof(gameData));
			}
			Registry<EpisodeDefinition> episodes = new Registry<EpisodeDefinition>();
			Registry<LevelDefinition> levels = new Registry<LevelDefinition>();
			Register(episodes, gameData.Episodes);
			Register(levels, gameData.Levels);
			episodes.Freeze();
			levels.Freeze();
			return (episodes, levels);
		}

		private static void Register<T>(Registry<T> registry, IReadOnlyList<T> definitions) where T : ContentDefinition
		{
			foreach (T definition in definitions)
			{
				if (definition == null)
				{
					Debug.LogError($"{nameof(LevelRegistry)}: {nameof(GameData)} lists an empty {typeof(T).Name}.");
				}
				else if (registry.TryGet(definition.Id, out _))
				{
					Debug.LogError($"{nameof(LevelRegistry)}: {nameof(GameData)} lists '{definition.Id}' twice; the first one counts.");
				}
				else
				{
					registry.Register(definition);
				}
			}
		}

		/// <summary>
		/// New frozen registries built in memory from GameData's episode
		/// prefabs, as the game read them before the definition assets, for
		/// LevelDefinitionMigration and the check of its assets. Each level has
		/// the loader path the prefab stores and no bundle of its own; each
		/// episode no default bundle. It goes with the episode prefabs.
		/// </summary>
		public static (Registry<EpisodeDefinition> Episodes, Registry<LevelDefinition> Levels) BuildFromEpisodePrefabs(GameData gameData)
		{
			if (gameData == null)
			{
				Debug.LogError($"{nameof(LevelRegistry)}: there is no {nameof(GameData)} to build the levels from.");
				throw new ArgumentNullException(nameof(gameData));
			}
			Registry<EpisodeDefinition> episodes = new Registry<EpisodeDefinition>();
			Registry<LevelDefinition> levels = new Registry<LevelDefinition>();
			foreach (Episode episode in gameData.m_episodeLevels)
			{
				if (episode == null)
				{
					Debug.LogError($"{nameof(LevelRegistry)}: {nameof(GameData)}.{nameof(GameData.m_episodeLevels)} has an empty entry.");
					continue;
				}
				List<ResourceId> levelIds = new List<ResourceId>();
				for (int i = 0; i < episode.LevelInfos.Count; i++)
				{
					// Every fifth level is a star level, unlocked by the stars of
					// the four before it; the limits are in star level order.
					// Episode 5 lists 9 limits for its 6 star levels: the last
					// three were never read.
					int starLevel = i / LevelsPerRow;
					int starsToUnlock = i % LevelsPerRow == LevelsPerRow - 1 && starLevel < episode.StarLevelLimits.Count ? episode.StarLevelLimits[starLevel] : 0;
					EpisodeLevelInfo level = episode.LevelInfos[i];
					Add(levels, levelIds, level.sceneName, LevelDefinition.Create(LegacyLevelIds.FromSceneName(level.sceneName), level.levelLoaderPath, string.Empty, starsToUnlock, 0, string.Empty, null));
				}
				Add(episodes, episode.Name, LegacyEpisodeIds.FromName(episode.Name), id => EpisodeDefinition.Create(id, EpisodeKind.Normal, episode.Label, levelIds, string.Empty, episode.TotalLevelCount, episode.m_showStarLevelTransition,
					Music(episode.OverrideInFlightMusic, episode.InFlightMusicAsset), Music(episode.OverrideBuildMusic, episode.BuildingMusicAsset)));
			}
			if (gameData.m_raceLevels != null)
			{
				List<ResourceId> levelIds = new List<ResourceId>();
				foreach (RaceLevels.LevelData level in gameData.m_raceLevels.Levels)
				{
					List<PartUnlock> parts = new List<PartUnlock>();
					RaceLevels.LevelUnlockablePartsData unlockables = gameData.m_raceLevels.GetLevelUnlockableData(level.m_identifier);
					if (unlockables != null)
					{
						foreach (RaceLevels.UnlockableTier tier in unlockables.m_tiers)
						{
							parts.Add(new PartUnlock(LegacyPartIds.ToId(tier.m_part), tier.m_starLimit));
						}
					}
					Add(levels, levelIds, level.SceneName, LevelDefinition.Create(LegacyLevelIds.FromSceneName(level.SceneName), level.m_levelLoaderPath, string.Empty, 0, 0, level.m_leaderboardId, parts));
				}
				Add(episodes, gameData.m_raceLevels.Name, LegacyEpisodeIds.FromName(gameData.m_raceLevels.Name), id => EpisodeDefinition.Create(id, EpisodeKind.Race, gameData.m_raceLevels.Label, levelIds));
			}
			else
			{
				Debug.LogError($"{nameof(LevelRegistry)}: {nameof(GameData)} has no race levels.");
			}
			if (gameData.m_sandboxLevels != null)
			{
				List<ResourceId> levelIds = new List<ResourceId>();
				foreach (SandboxLevels.LevelData level in gameData.m_sandboxLevels.Levels)
				{
					Add(levels, levelIds, level.SceneName, LevelDefinition.Create(LegacyLevelIds.FromSceneName(level.SceneName), level.m_levelLoaderPath, string.Empty, 0, level.m_starBoxCount, string.Empty, null));
				}
				Add(episodes, gameData.m_sandboxLevels.Name, LegacyEpisodeIds.FromName(gameData.m_sandboxLevels.Name), id => EpisodeDefinition.Create(id, EpisodeKind.Sandbox, gameData.m_sandboxLevels.Label, levelIds));
			}
			else
			{
				Debug.LogError($"{nameof(LevelRegistry)}: {nameof(GameData)} has no sandboxes.");
			}
			episodes.Freeze();
			levels.Freeze();
			return (episodes, levels);
		}

		private static BundledAsset Music(bool overridden, BundleDataObject music)
		{
			return overridden ? new BundledAsset(music.AssetBundle, music.AssetName) : default;
		}

		private static void Add(Registry<LevelDefinition> levels, List<ResourceId> levelIds, string sceneName, LevelDefinition definition)
		{
			ResourceId id = definition.Id;
			if (!id.IsValid)
			{
				return;
			}
			if (levels.TryGet(id, out _))
			{
				Debug.LogError($"{nameof(LevelRegistry)}: the level '{id}' ({sceneName}) is listed twice; the first one counts.");
				return;
			}
			definition.name = sceneName;
			levels.Register(definition);
			levelIds.Add(id);
		}

		private static void Add(Registry<EpisodeDefinition> episodes, string name, ResourceId id, Func<ResourceId, EpisodeDefinition> create)
		{
			if (!id.IsValid)
			{
				return;
			}
			if (episodes.TryGet(id, out _))
			{
				Debug.LogError($"{nameof(LevelRegistry)}: the episode '{id}' ({name}) is listed twice; the first one counts.");
				return;
			}
			EpisodeDefinition definition = create(id);
			definition.name = name;
			episodes.Register(definition);
		}
	}
}
