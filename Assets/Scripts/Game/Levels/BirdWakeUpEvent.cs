using RiseAndSwine.Core;

namespace RiseAndSwine.Levels
{
	/// <summary>Sent when a bird wakes up and starts to chase the contraption.</summary>
	public struct BirdWakeUpEvent : EventManager.Event
	{
		public BirdWakeUpEvent(Bird bird)
		{
			Bird = bird;
		}

		public Bird Bird;
	}
}
