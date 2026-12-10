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

		/// <summary>
		/// Connects a handler that lives only as long as its owner: it takes the
		/// slot a plain Connect would, so the order handlers run in is the same,
		/// and once the owner is destroyed it is no longer called and leaves the
		/// bus the next time the event is sent. Disconnect still ends it early.
		/// </summary>
		public static void Connect<T>(UnityEngine.Object owner, OnEvent<T> handler) where T : Event
		{
			if (owner == null)
			{
				// Connecting a destroyed object's handler is a bug the plain
				// Connect hid: the handler would answer every later send.
				Debug.LogError($"EventManager.Connect<{typeof(T).Name}>: the owner of {handler?.Method.Name} is null or destroyed; the handler is not connected");
				return;
			}
			if (handler == null)
			{
				return;
			}
			EventManager.EventTypeManager<T>.handler += new OwnedHandler<T>(owner, handler).Invoke;
		}

		public static void Disconnect<T>(OnEvent<T> handler) where T : Event
		{
			Delegate owned = EventManager.LastOwnedMatch(handler);
			if (owned != null)
			{
				EventManager.EventTypeManager<T>.handler = (OnEvent<T>)Delegate.Remove(EventManager.EventTypeManager<T>.handler, owned);
			}
			else
			{
				EventManager.EventTypeManager<T>.handler -= handler;
			}
		}

		// Disconnect removes the last entry equal to its argument, as -= does,
		// where an owned entry counts as equal to the handler it wraps. This is
		// that entry when it is an owned one, and null when it is a plain one or
		// there is none, so the plain -= of the original removes it: without
		// owned subscriptions Disconnect is exactly what it always was.
		private static Delegate LastOwnedMatch<T>(OnEvent<T> handler) where T : Event
		{
			OnEvent<T> connected = EventManager.EventTypeManager<T>.handler;
			if (connected == null || handler == null)
			{
				return null;
			}
			Delegate[] entries = connected.GetInvocationList();
			for (int i = entries.Length - 1; i >= 0; i--)
			{
				if (entries[i].Target is OwnedHandler<T> owned)
				{
					if (owned.Wraps(handler))
					{
						return entries[i];
					}
				}
				else if (entries[i].Equals(handler))
				{
					return null;
				}
			}
			return null;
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

		// An owned subscription: the handler, called only while its owner is
		// alive. Unity's == is what tells a destroyed owner, so the field is a
		// UnityEngine.Object and the check never uses is null or ?.
		private sealed class OwnedHandler<T> where T : Event
		{
			private readonly UnityEngine.Object m_owner;
			private readonly OnEvent<T> m_handler;

			public OwnedHandler(UnityEngine.Object owner, OnEvent<T> handler)
			{
				m_owner = owner;
				m_handler = handler;
			}

			public void Invoke(T data)
			{
				if (m_owner == null)
				{
					// Send calls the handlers it read before the first one ran,
					// so leaving the bus here does not change who else this send
					// reaches.
					EventManager.EventTypeManager<T>.handler -= Invoke;
					return;
				}
				m_handler(data);
			}

			public bool Wraps(OnEvent<T> handler) => m_handler.Equals(handler);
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
