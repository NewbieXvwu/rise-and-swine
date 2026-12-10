using UnityEngine;

namespace RiseAndSwine.Modding
{
	/// <summary>
	/// One level (the level and episode definitions note, I3). The level's
	/// objects, blueprints and goals are its content, which the game loads
	/// only when the level is entered; the definition says where that content
	/// is, so the list of every level can be read without loading any.
	/// </summary>
	public sealed class LevelDefinition : ContentDefinition
	{
		[SerializeField] private string m_content;

		/// <summary>
		/// Where the level's content is: the asset path of the level's loader
		/// prefab, under <c>Resources</c>.
		/// </summary>
		public string Content => m_content;

		/// <summary>
		/// Creates a definition in memory, not as an asset, for
		/// <see cref="Registry{T}.Register" />. An invalid
		/// <paramref name="id" /> is refused when it is registered.
		/// </summary>
		public static LevelDefinition Create(ResourceId id, string content)
		{
			LevelDefinition definition = CreateInstance<LevelDefinition>();
			definition.SetId(id);
			definition.m_content = content;
			return definition;
		}
	}
}
