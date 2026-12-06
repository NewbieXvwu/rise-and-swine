using System;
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
		/// Sets a valid identity once, before the definition is registered. A call
		/// while <see cref="Id" /> is already valid logs an error and throws.
		/// Registration requires a valid ID, so this also prevents changing the
		/// ID after the definition is registered.
		/// </summary>
		protected void SetId(ResourceId id)
		{
			if (m_id.IsValid)
			{
				Debug.LogError($"{GetType().Name} already has the resource ID '{m_id}' and cannot be reassigned.");
				throw new InvalidOperationException($"{GetType().Name} already has a resource ID.");
			}
			m_id = id;
		}
	}
}
