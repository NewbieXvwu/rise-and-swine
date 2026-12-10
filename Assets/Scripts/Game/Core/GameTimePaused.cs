namespace RiseAndSwine.Core
{
	/// <summary>Sent when the game pauses or resumes.</summary>
	public struct GameTimePaused : EventManager.Event
	{
		public GameTimePaused(bool paused)
		{
			this.paused = paused;
		}

		public bool paused;
	}
}
