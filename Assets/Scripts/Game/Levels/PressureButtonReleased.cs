using RiseAndSwine.Core;

namespace RiseAndSwine.Levels
{
	/// <summary>Sent when a pressure plate is released, with the plate's id.</summary>
	public struct PressureButtonReleased : EventManager.Event
	{
		public PressureButtonReleased(int _id)
		{
			id = _id;
		}

		public int id;
	}
}
