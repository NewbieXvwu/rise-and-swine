using System;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>A serialized AssetBundle name. Its load and unload methods are empty: the decompiled code kept only their signatures.</summary>
	[Serializable]
	public class BundleSelector
	{
		public BundleSelector()
		{
			assetBundle = string.Empty;
		}

		public string AssetBundle
		{
			get
			{
				return assetBundle;
			}
		}

		public void LoadAssetBundle()
		{
		}

		public void UnloadAssetBundle()
		{
		}

		[SerializeField]
		private string assetBundle;
	}
}
