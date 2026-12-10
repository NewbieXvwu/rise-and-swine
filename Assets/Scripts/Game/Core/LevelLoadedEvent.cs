namespace RiseAndSwine.Core
{
	/// <summary>Sent when a scene has finished loading, with the game state it loaded into.</summary>
	public struct LevelLoadedEvent : EventManager.Event
	{
		public LevelLoadedEvent(GameManager.GameState currentGameState)
		{
			this.currentGameState = currentGameState;
		}

		public GameManager.GameState currentGameState;
	}
}
