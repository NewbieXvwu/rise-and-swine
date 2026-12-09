using System;

namespace RiseAndSwine.Levels
{
	/// <summary>An AssetBundle id and whether Bundle loads it at start.</summary>
	[Serializable]
	public class LoadObject
	{
		public string assetBundleId;

		public bool loadAtStart;
	}
}
