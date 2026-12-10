using RiseAndSwine.Core;

namespace RiseAndSwine.Levels
{
	/// <summary>Sent by LevelManager once a level's data has loaded and its game mode is set up, with the level and episode index.</summary>
	public class GameLevelLoaded : EventManager.Event
	{
		public GameLevelLoaded(int levelIndex, int episodeIndex)
		{
			this.levelIndex = levelIndex;
			this.episodeIndex = episodeIndex;
		}

		public int levelIndex;

		public int episodeIndex;
	}
}
