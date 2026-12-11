using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace RiseAndSwine.Modding
{
	/// <summary>
	/// One level (the level and episode definitions note, I3). The level's
	/// objects, blueprints and goals are its content, which the game loads
	/// only when the level is entered; the definition says where that content
	/// is, so the list of every level can be read without loading any.
	/// </summary>
	/// <remarks>
	/// Which data the game reads depends on the kind of the episode that lists
	/// the level: <see cref="StarsToUnlock" /> for a main episode's star
	/// level, <see cref="StarBoxCount" /> for a sandbox,
	/// <see cref="LeaderboardId" /> and <see cref="UnlockableParts" /> for a
	/// race level. The others are left at their defaults.
	/// </remarks>
	public sealed class LevelDefinition : ContentDefinition
	{
		[SerializeField] private string m_content;
		[SerializeField] private string m_bundle;
		[SerializeField] private int m_starsToUnlock;
		[SerializeField] private int m_starBoxCount;
		[SerializeField] private string m_leaderboardId;
		[SerializeField] private List<PartUnlock> m_unlockableParts = new List<PartUnlock>();
		[SerializeField] private LevelAmbient m_ambient;
		// A read-only view of m_unlockableParts, made again when Unity replaces the list.
		[NonSerialized] private ReadOnlyCollection<PartUnlock> m_unlockablePartsView;
		[NonSerialized] private List<PartUnlock> m_unlockablePartsViewSource;

		/// <summary>
		/// Where the level's content is: the asset path of the level's loader
		/// prefab, under <c>Resources</c>.
		/// </summary>
		public string Content => m_content;

		/// <summary>
		/// The asset bundle the game loads before it enters the level; empty
		/// for the default bundle of the level's episode
		/// (<see cref="EpisodeDefinition.DefaultBundle" />).
		/// </summary>
		public string Bundle => m_bundle ?? string.Empty;

		/// <summary>
		/// The stars a main episode's star level needs from the four levels
		/// before it to unlock; 0 for every other level.
		/// </summary>
		public int StarsToUnlock => m_starsToUnlock;

		/// <summary>The number of star boxes in a sandbox; 0 for every other level.</summary>
		public int StarBoxCount => m_starBoxCount;

		/// <summary>A race level's leaderboard; empty for every other level.</summary>
		public string LeaderboardId => m_leaderboardId ?? string.Empty;

		/// <summary>
		/// The parts a race level unlocks as the player collects stars, in the
		/// order the game checks them; empty for every other level.
		/// </summary>
		public IReadOnlyList<PartUnlock> UnlockableParts
		{
			get
			{
				if (!ReferenceEquals(m_unlockablePartsViewSource, m_unlockableParts))
				{
					m_unlockablePartsView = m_unlockableParts.AsReadOnly();
					m_unlockablePartsViewSource = m_unlockableParts;
				}
				return m_unlockablePartsView;
			}
		}

		/// <summary>
		/// The ambient sound the level loops while it is played. The game's own
		/// levels have the loop the original game chose for them from the name
		/// of the background object in the loaded level.
		/// </summary>
		public LevelAmbient Ambient => m_ambient;

		/// <summary>
		/// Creates a definition in memory, not as an asset, for
		/// <see cref="Registry{T}.Register" />, with the episode's default
		/// bundle, no data of a particular kind of episode and no ambient
		/// sound. An invalid <paramref name="id" /> is refused when it is
		/// registered.
		/// </summary>
		public static LevelDefinition Create(ResourceId id, string content)
		{
			return Create(id, content, string.Empty, 0, 0, string.Empty, null, LevelAmbient.None);
		}

		/// <summary>
		/// Creates a definition in memory, not as an asset, for
		/// <see cref="Registry{T}.Register" />. An empty
		/// <paramref name="bundle" /> means the episode's default bundle; null
		/// <paramref name="unlockableParts" /> means none. An invalid
		/// <paramref name="id" /> is refused when it is registered.
		/// </summary>
		public static LevelDefinition Create(ResourceId id, string content, string bundle, int starsToUnlock, int starBoxCount, string leaderboardId, IEnumerable<PartUnlock> unlockableParts, LevelAmbient ambient)
		{
			LevelDefinition definition = CreateInstance<LevelDefinition>();
			definition.SetId(id);
			definition.m_content = content;
			definition.m_bundle = bundle ?? string.Empty;
			definition.m_starsToUnlock = starsToUnlock;
			definition.m_starBoxCount = starBoxCount;
			definition.m_leaderboardId = leaderboardId ?? string.Empty;
			definition.m_unlockableParts = unlockableParts == null ? new List<PartUnlock>() : new List<PartUnlock>(unlockableParts);
			definition.m_ambient = ambient;
			return definition;
		}
	}
}
