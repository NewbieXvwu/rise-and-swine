using RiseAndSwine.Core;

namespace RiseAndSwine.Saves
{
	/// <summary>Sent when the player reaches a new level.</summary>
	public class LevelUpEvent : EventManager.Event
	{
		public LevelUpEvent(int newLevel)
		{
			this.newLevel = newLevel;
		}

		public int newLevel;
	}
}
