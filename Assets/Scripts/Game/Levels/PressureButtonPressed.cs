using RiseAndSwine.Core;

namespace RiseAndSwine.Levels
{
	/// <summary>Sent when a pressure plate is pressed, with the plate's id.</summary>
	public struct PressureButtonPressed : EventManager.Event
	{
		public PressureButtonPressed(int _id)
		{
			id = _id;
		}

		public int id;
	}
}
