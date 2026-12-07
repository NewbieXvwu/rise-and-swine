using UnityEngine;

namespace RiseAndSwine.Modding
{
	/// <summary>
	/// One part: its <see cref="ContentDefinition.Id" /> and the prefab the game
	/// instantiates for it. Tiers, categories, build menu order, pig reactions
	/// and skins join it with the definition assets (resource IDs note, I3).
	/// </summary>
	/// <remarks>
	/// A definition answers which prefab a part comes from. A placed part's
	/// identity is the part's own ID, which some parts rewrite at run time
	/// (several balloons become one balloon each): compare that ID, never the
	/// definition.
	/// </remarks>
	public sealed class PartDefinition : ContentDefinition
	{
		[SerializeField] private GameObject m_prefab;

		/// <summary>The part's prefab.</summary>
		public GameObject Prefab => m_prefab;

		/// <summary>
		/// Creates a definition in memory, not as an asset, for
		/// <see cref="Registry{T}.Register" />. An invalid
		/// <paramref name="id" /> is refused when it is registered.
		/// </summary>
		public static PartDefinition Create(ResourceId id, GameObject prefab)
		{
			PartDefinition definition = CreateInstance<PartDefinition>();
			definition.SetId(id);
			definition.m_prefab = prefab;
			return definition;
		}
	}
}
