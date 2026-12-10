using System;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>A serialized reference to one asset in an AssetBundle, by bundle and asset name, so a prefab can point at content that is not in the player build.</summary>
	[Serializable]
	public class BundleDataObject
	{
		public BundleDataObject()
		{
			assetBundle = string.Empty;
			assetName = string.Empty;
		}

		public BundleDataObject(string assetBundle, string assetName)
		{
			this.assetBundle = assetBundle;
			this.assetName = assetName;
		}

		public string AssetBundle
		{
			get
			{
				return assetBundle;
			}
		}

		public string AssetName
		{
			get
			{
				return assetName;
			}
			set
			{
				assetName = value;
			}
		}

		public T LoadValue<T>() where T : UnityEngine.Object
		{
			string text = assetName;
			if (typeof(T) == typeof(GameObject))
			{
				text += ".prefab";
			}
			else if (typeof(T) == typeof(TextAsset))
			{
				text += ".bytes";
			}
			if (string.IsNullOrEmpty(assetName))
			{
				return default(T);
			}
			if (string.IsNullOrEmpty(assetBundle))
			{
				return Bundle.LoadObject<T>(text);
			}
#if UNITY_EDITOR
			if ((PhysicsReplay.ReadsEpisodeAssets || PhysicsReplay.ProfilePath != null) && !PhysicsReplay.UseStagedEpisodeBundles &&
				assetBundle.StartsWith("Episode_", StringComparison.Ordinal))
			{
				return PhysicsReplay.LoadEpisodeAsset<T>(assetBundle, text);
			}
#endif
			return Bundle.LoadObject<T>(assetBundle, text);
		}

		[SerializeField]
		private string assetBundle;

		[SerializeField]
		private string assetName;
	}
}
