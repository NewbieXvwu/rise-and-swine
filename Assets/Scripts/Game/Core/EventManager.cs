using System;
using System.Collections;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>The game's typed event bus: Send calls every handler connected for the event type, synchronously and in connection order, so a handler that throws stops the ones after it.</summary>
	public static class EventManager
	{
		public static void Send<T>(T data) where T : Event
		{
			OnEvent<T> handler = EventManager.EventTypeManager<T>.handler;
			if (handler != null)
			{
				handler(data);
			}
		}

		public static void Connect<T>(OnEvent<T> handler) where T : Event
		{
			EventManager.EventTypeManager<T>.handler += handler;
		}

		public static void Disconnect<T>(OnEvent<T> handler) where T : Event
		{
			EventManager.EventTypeManager<T>.handler -= handler;
		}

		public static void SendOnNextUpdate<T>(MonoBehaviour sender, T data) where T : Event
		{
			sender.StartCoroutine(EventManager.SendCoroutine<T>(data));
		}

		public static IEnumerator SendCoroutine<T>(T data) where T : Event
		{
			yield return 0;
			EventManager.Send<T>(data);
			yield break;
		}

		/// <summary>A handler for events of type T.</summary>
		public delegate void OnEvent<T>(T data) where T : Event;

		/// <summary>Marks a type as an event EventManager can send.</summary>
		public interface Event
		{
		}

		private class EventTypeManager<T> where T : Event
		{
			// Without a domain reload the handlers the last Play session
			// connected and never disconnected would still be called.
			static EventTypeManager()
			{
				StaticState.ResetOnPlay(() => EventManager.EventTypeManager<T>.handler = null);
			}

			public static OnEvent<T> handler;
		}
	}
}
