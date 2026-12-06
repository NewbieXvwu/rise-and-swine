using RiseAndSwine.Core;

namespace RiseAndSwine.Levels
{
	public struct BirdWakeUpEvent : EventManager.Event
	{
		public BirdWakeUpEvent(Bird bird)
		{
			Bird = bird;
		}

		public Bird Bird;
	}
}
