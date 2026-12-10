using System;
using UnityEngine;

namespace RiseAndSwine.Modding
{
	/// <summary>
	/// An asset the game loads by name from an asset bundle when it needs it,
	/// such as an episode's own music. The empty value means "none".
	/// </summary>
	[Serializable]
	public struct BundledAsset
	{
		[SerializeField] private string m_bundle;
		[SerializeField] private string m_name;

		public BundledAsset(string bundle, string name)
		{
			m_bundle = bundle;
			m_name = name;
		}

		/// <summary>The asset bundle's name; empty for an asset outside any bundle.</summary>
		public readonly string Bundle => m_bundle ?? string.Empty;

		/// <summary>The asset's name in the bundle, without its extension.</summary>
		public readonly string Name => m_name ?? string.Empty;

		/// <summary>Whether this names no asset.</summary>
		public readonly bool IsEmpty => string.IsNullOrEmpty(m_name);
	}
}
