using RiseAndSwine.Core;

namespace RiseAndSwine.Levels
{
	/// <summary>Sent when the level's game state changes, with the new and the previous state. Physics objects subscribe to it, so it is sent synchronously.</summary>
	public struct GameStateChanged : EventManager.Event
	{
		public GameStateChanged(LevelManager.GameState state, LevelManager.GameState prevState)
		{
			this.state = state;
			this.prevState = prevState;
		}

		public LevelManager.GameState state;

		public LevelManager.GameState prevState;
	}
}
