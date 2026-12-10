using RiseAndSwine.Core;

namespace RiseAndSwine.Saves
{
	/// <summary>Sent when the save profile changes and the progress has been reloaded.</summary>
	public class PlayerChangedEvent : EventManager.Event
	{
		public PlayerChangedEvent(string playerName)
		{
			this.playerName = playerName;
		}

		public string playerName;
	}
}
