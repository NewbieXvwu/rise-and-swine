using RiseAndSwine.Core;

namespace RiseAndSwine.Levels
{
	public struct PressureButtonPressed : EventManager.Event
	{
		public PressureButtonPressed(int _id)
		{
			id = _id;
		}

		public int id;
	}
}
