using System;
using UnityEngine;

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
