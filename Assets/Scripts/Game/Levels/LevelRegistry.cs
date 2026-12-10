using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>
	/// The game's episodes and levels by resource ID (the level and episode
	/// definitions note, I3 D1): one <see cref="EpisodeDefinition" /> per main
	/// episode of <see cref="GameData.m_episodeLevels" />, in that list's
	/// order, then the race levels and the sandboxes; one
	/// <see cref="LevelDefinition" /> per level, episode by episode in each
	/// episode's order. Both registries are frozen once built.
	/// </summary>
	/// <remarks>
	/// <see cref="GameManager" /> builds them in <c>Awake</c>, next to the part
	/// registry. Building reads the episode prefabs' serialized lists only: it
	/// loads no level, instantiates nothing, runs no component callback and
	/// calls no <c>UnityEngine.Random</c>. A level's or episode's ID comes from
	/// the frozen tables (<see cref="LegacyLevelIds" />,
	/// <see cref="LegacyEpisodeIds" />); a name without a row logs an error
	/// and is left out. The definitions are in memory until the definition
	/// assets replace the episode prefabs (D2); their order stays the lists'.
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
		}

		private static GameData s_source;
		private static Registry<EpisodeDefinition> s_episodes;
		private static Registry<LevelDefinition> s_levels;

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
		/// Registers the episodes and levels of <paramref name="gameData" />,
		/// once; a second call with the same data does nothing.
		/// <see cref="GameManager" /> calls it.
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
			s_source = gameData;
		}

		/// <summary>
		/// New frozen registries of the episodes and levels of
		/// <paramref name="gameData" />. Null <paramref name="gameData" /> logs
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
			foreach (Episode episode in gameData.m_episodeLevels)
			{
				if (episode == null)
				{
					Debug.LogError($"{nameof(LevelRegistry)}: {nameof(GameData)}.{nameof(GameData.m_episodeLevels)} has an empty entry.");
					continue;
				}
				List<ResourceId> levelIds = new List<ResourceId>();
				foreach (EpisodeLevelInfo level in episode.LevelInfos)
				{
					Add(levels, levelIds, level.sceneName, level.levelLoaderPath);
				}
				Add(episodes, episode.Name, EpisodeKind.Normal, episode.Label, levelIds);
			}
			if (gameData.m_raceLevels != null)
			{
				List<ResourceId> levelIds = new List<ResourceId>();
				foreach (RaceLevels.LevelData level in gameData.m_raceLevels.Levels)
				{
					Add(levels, levelIds, level.SceneName, level.m_levelLoaderPath);
				}
				Add(episodes, gameData.m_raceLevels.Name, EpisodeKind.Race, gameData.m_raceLevels.Label, levelIds);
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
					Add(levels, levelIds, level.SceneName, level.m_levelLoaderPath);
				}
				Add(episodes, gameData.m_sandboxLevels.Name, EpisodeKind.Sandbox, gameData.m_sandboxLevels.Label, levelIds);
			}
			else
			{
				Debug.LogError($"{nameof(LevelRegistry)}: {nameof(GameData)} has no sandboxes.");
			}
			episodes.Freeze();
			levels.Freeze();
			return (episodes, levels);
		}

		private static void Add(Registry<LevelDefinition> levels, List<ResourceId> levelIds, string sceneName, string loaderPath)
		{
			ResourceId id = LegacyLevelIds.FromSceneName(sceneName);
			if (!id.IsValid)
			{
				return;
			}
			if (levels.TryGet(id, out _))
			{
				Debug.LogError($"{nameof(LevelRegistry)}: the level '{id}' ({sceneName}) is listed twice; the first one counts.");
				return;
			}
			LevelDefinition definition = LevelDefinition.Create(id, loaderPath);
			definition.name = sceneName;
			levels.Register(definition);
			levelIds.Add(id);
		}

		private static void Add(Registry<EpisodeDefinition> episodes, string name, EpisodeKind kind, string label, List<ResourceId> levelIds)
		{
			ResourceId id = LegacyEpisodeIds.FromName(name);
			if (!id.IsValid)
			{
				return;
			}
			if (episodes.TryGet(id, out _))
			{
				Debug.LogError($"{nameof(LevelRegistry)}: the episode '{id}' ({name}) is listed twice; the first one counts.");
				return;
			}
			EpisodeDefinition definition = EpisodeDefinition.Create(id, kind, label, levelIds);
			definition.name = name;
			episodes.Register(definition);
		}
	}
}
