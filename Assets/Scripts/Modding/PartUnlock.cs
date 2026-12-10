using System;
using UnityEngine;

namespace RiseAndSwine.Modding
{
	/// <summary>
	/// A part a race level lets the player use once they have collected
	/// <see cref="Stars" /> stars (<see cref="LevelDefinition.UnlockableParts" />).
	/// </summary>
	[Serializable]
	public struct PartUnlock
	{
		[SerializeField] private ResourceId m_part;
		[SerializeField] private int m_stars;

		public PartUnlock(ResourceId part, int stars)
		{
			m_part = part;
			m_stars = stars;
		}

		/// <summary>The part.</summary>
		public readonly ResourceId Part => m_part;

		/// <summary>The stars the player needs for the part.</summary>
		public readonly int Stars => m_stars;
	}
}
