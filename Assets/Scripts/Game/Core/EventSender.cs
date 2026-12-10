using System;
using System.Collections.Generic;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>The serialized event of a button and the arguments to build it with; Send builds the event and sends it through EventManager.</summary>
	[Serializable]
	public class EventSender
	{
		public EventProperty.EventType EventType
		{
			get
			{
				return m_event.m_eventType;
			}
		}

		// The value a UI event sends, from the first parameter. It is stored as the
		// enum's number in a string ("8"), which Enum.Parse reads as before.
		public UIEvent.Type UIEventType
		{
			get
			{
				return (UIEvent.Type)Enum.Parse(typeof(UIEvent.Type), m_parameters[0].stringValue);
			}
		}

		public bool HasEvent()
		{
			return m_event.m_eventType != EventProperty.EventType.None;
		}

		public void Send()
		{
			switch (m_event.m_eventType)
			{
				case EventProperty.EventType.None:
					break;
				case EventProperty.EventType.UI:
					EventManager.Send(new UIEvent(UIEventType));
					break;
				case EventProperty.EventType.TimeBombExplode:
					// The stored parameters (two GameStates) are stale: the event has no
					// constructor parameters, so they were never passed.
					EventManager.Send(new TimeBombExplodeEvent());
					break;
				default:
					Debug.LogError($"EventSender: unknown event type {(int)m_event.m_eventType}");
					break;
			}
		}

		[SerializeField]
		private EventProperty m_event = new EventProperty();

		// The event's constructor arguments in order. typeName and name describe the
		// parameter; the value is in the field that matches its type (an enum is
		// stored in stringValue). Events with no parameters ignore the list.
		[SerializeField]
		private List<Parameter> m_parameters;

		/// <summary>One stored constructor argument of a button's event.</summary>
		[Serializable]
		public class Parameter
		{
			public string typeName;

			public string name;

			public string stringValue;

			public int intValue;

			public bool boolValue;
		}
	}
}
