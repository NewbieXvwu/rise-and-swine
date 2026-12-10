using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace RiseAndSwine.Modding
{
	/// <summary>
	/// One episode: its kind, its label and its levels in order (the level and
	/// episode definitions note, I3). The levels are IDs, resolved through the
	/// level registry when they are used, so a level whose definition is
	/// replaced there is the replacement in every episode that lists it.
	/// </summary>
	public sealed class EpisodeDefinition : ContentDefinition
	{
		[SerializeField] private EpisodeKind m_kind;
		[SerializeField] private string m_label;
		[SerializeField] private List<ResourceId> m_levels = new List<ResourceId>();
		[SerializeField] private string m_defaultBundle;
		[SerializeField] private int m_totalLevelCount;
		[SerializeField] private bool m_showStarLevelTransition;
		[SerializeField] private BundledAsset m_inFlightMusic;
		[SerializeField] private BundledAsset m_buildingMusic;
		// A read-only view of m_levels, made again when Unity replaces the list.
		[NonSerialized] private ReadOnlyCollection<ResourceId> m_levelsView;
		[NonSerialized] private List<ResourceId> m_levelsViewSource;

		/// <summary>How the game labels, unlocks and lists the episode's levels.</summary>
		public EpisodeKind Kind => m_kind;

		/// <summary>The label the game shows for the episode, such as <c>1</c>.</summary>
		public string Label => m_label;

		/// <summary>
		/// The episode's levels, in the order the game lists them. A level's
		/// position in this list is its index in the episode, from which the
		/// game derives its label (<c>1-5</c>, <c>1-I</c>) and whether it is a
		/// star level.
		/// </summary>
		public IReadOnlyList<ResourceId> Levels
		{
			get
			{
				if (!ReferenceEquals(m_levelsViewSource, m_levels))
				{
					m_levelsView = m_levels.AsReadOnly();
					m_levelsViewSource = m_levels;
				}
				return m_levelsView;
			}
		}

		/// <summary>
		/// The asset bundle of the episode's levels, unless a level names its
		/// own (<see cref="LevelDefinition.Bundle" />), and the bundle whose
		/// absence makes the episode's button unavailable.
		/// </summary>
		public string DefaultBundle => m_defaultBundle ?? string.Empty;

		/// <summary>
		/// The number of levels the episode has when it is complete, which a
		/// main episode with pages still to come exceeds; 0 for the race
		/// levels and the sandboxes.
		/// </summary>
		public int TotalLevelCount => m_totalLevelCount;

		/// <summary>Whether the game shows its transition before a star level.</summary>
		public bool ShowStarLevelTransition => m_showStarLevelTransition;

		/// <summary>The music played in flight, or empty for the game's own.</summary>
		public BundledAsset InFlightMusic => m_inFlightMusic;

		/// <summary>The music played while building, or empty for the game's own.</summary>
		public BundledAsset BuildingMusic => m_buildingMusic;

		/// <summary>
		/// Creates a definition in memory, not as an asset, for
		/// <see cref="Registry{T}.Register" />, with no default bundle, no
		/// total level count, no star level transition and the game's own
		/// music. An invalid <paramref name="id" /> is refused when it is
		/// registered.
		/// </summary>
		public static EpisodeDefinition Create(ResourceId id, EpisodeKind kind, string label, IEnumerable<ResourceId> levels)
		{
			return Create(id, kind, label, levels, string.Empty, 0, false, default, default);
		}

		/// <summary>
		/// Creates a definition in memory, not as an asset, for
		/// <see cref="Registry{T}.Register" />. An invalid
		/// <paramref name="id" /> is refused when it is registered.
		/// </summary>
		public static EpisodeDefinition Create(ResourceId id, EpisodeKind kind, string label, IEnumerable<ResourceId> levels, string defaultBundle, int totalLevelCount, bool showStarLevelTransition, BundledAsset inFlightMusic, BundledAsset buildingMusic)
		{
			EpisodeDefinition definition = CreateInstance<EpisodeDefinition>();
			definition.SetId(id);
			definition.m_kind = kind;
			definition.m_label = label;
			definition.m_levels = new List<ResourceId>(levels);
			definition.m_defaultBundle = defaultBundle ?? string.Empty;
			definition.m_totalLevelCount = totalLevelCount;
			definition.m_showStarLevelTransition = showStarLevelTransition;
			definition.m_inFlightMusic = inFlightMusic;
			definition.m_buildingMusic = buildingMusic;
			return definition;
		}
	}
}
