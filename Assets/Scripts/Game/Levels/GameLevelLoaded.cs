using RiseAndSwine.Core;

namespace RiseAndSwine.Levels
{
	/// <summary>A level-loaded event with the level and episode index. Nothing sends it today; DailyChallenge still listens for it.</summary>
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
