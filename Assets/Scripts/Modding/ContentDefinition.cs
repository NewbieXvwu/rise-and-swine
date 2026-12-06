using UnityEngine;

namespace RiseAndSwine.Modding
{
	/// <summary>
	/// Base class for one registered piece of content. A definition carries its
	/// stable <see cref="Id" />; concrete definitions add the content's data.
	/// </summary>
	public abstract class ContentDefinition : ScriptableObject
	{
		[SerializeField] private ResourceId m_id;

		/// <summary>The stable identity this definition is registered under.</summary>
		public ResourceId Id => m_id;

		/// <summary>
		/// Sets the identity once, before the definition is registered. The game
		/// builds definitions in memory during I2; I3 loads them from assets.
		/// </summary>
		protected void SetId(ResourceId id)
		{
			m_id = id;
		}
	}
}
