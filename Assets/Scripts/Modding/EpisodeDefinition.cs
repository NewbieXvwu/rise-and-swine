using System.Collections.Generic;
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
		public IReadOnlyList<ResourceId> Levels => m_levels;

		/// <summary>
		/// Creates a definition in memory, not as an asset, for
		/// <see cref="Registry{T}.Register" />. An invalid
		/// <paramref name="id" /> is refused when it is registered.
		/// </summary>
		public static EpisodeDefinition Create(ResourceId id, EpisodeKind kind, string label, IEnumerable<ResourceId> levels)
		{
			EpisodeDefinition definition = CreateInstance<EpisodeDefinition>();
			definition.SetId(id);
			definition.m_kind = kind;
			definition.m_label = label;
			definition.m_levels = new List<ResourceId>(levels);
			return definition;
		}
	}
}
