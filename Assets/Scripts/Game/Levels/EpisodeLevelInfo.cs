using System;

namespace RiseAndSwine.Levels
{
	/// <summary>One level of an episode in GameData: its scene name and its level loader prefab.</summary>
	[Serializable]
	public class EpisodeLevelInfo
	{
		public string sceneName;

		public string levelLoaderGUID;

		public string levelLoaderPath;
	}
}
