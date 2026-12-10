using System;

namespace RiseAndSwine.Core
{
	/// <summary>Which event a Button or AnimatedButton sends.</summary>
	// The event a Button or AnimatedButton sends (see EventSender).
	//
	// It used to store the event's class name and find it with Type.GetType, so a
	// rename or a namespace silently broke every button. The value is now an enum,
	// stored as its integer in prefabs and scenes: never renumber a value
	// (tools/namecheck/expected/event-enums.txt). To add an event, add a value here
	// and a case in EventSender.Send. The commit "Migrate EventProperty data to the
	// event type enum" describes how the old names were converted.
	[Serializable]
	public class EventProperty
	{
		/// <summary>The events a button can send. Prefabs and scenes store the number: never renumber.</summary>
		public enum EventType
		{
			None = 0,
			UI = 1,
			TimeBombExplode = 2
		}

		public EventType m_eventType;
	}
}
