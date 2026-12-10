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
		/// The handler must be a single method, not a combined delegate.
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
			if (handler.GetInvocationList().Length > 1)
			{
				// Disconnect matches an owned entry by the one handler it
				// wraps, so a combined delegate could never be disconnected.
				Debug.LogError($"EventManager.Connect<{typeof(T).Name}>: an owned handler must be a single method, not a combined delegate; the handler is not connected");
				return;
			}
			EventManager.EventTypeManager<T>.handler += new OwnedHandler<T>(owner, handler).Invoke;
			EventManager.EventTypeManager<T>.OwnedCount++;
		}

		public static void Disconnect<T>(OnEvent<T> handler) where T : Event
		{
			if (EventManager.EventTypeManager<T>.OwnedCount > 0 && handler != null)
			{
				OwnedHandler<T> owned = EventManager.LastOwnedMatch(handler);
				if (owned != null)
				{
					owned.Remove();
					return;
				}
			}
			EventManager.EventTypeManager<T>.handler -= handler;
		}

		// Disconnect removes the last entry equal to its argument, as -= does,
		// where an owned entry counts as equal to the handler it wraps. This is
		// that entry when it is an owned one, and null when it is a plain one or
		// there is none, so the plain -= of the original removes it: without
		// owned subscriptions Disconnect is exactly what it always was, and
		// does not even read the invocation list.
		private static OwnedHandler<T> LastOwnedMatch<T>(OnEvent<T> handler) where T : Event
		{
			OnEvent<T> connected = EventManager.EventTypeManager<T>.handler;
			if (connected == null)
			{
				return null;
			}
			Delegate[] entries = connected.GetInvocationList();
			Delegate[] parts = handler.GetInvocationList();
			if (parts.Length > 1)
			{
				// -= removes a combined delegate as a run of entries, which an
				// owned entry can never be part of: only the plain entries can
				// go, and an owned handler named in it stays connected.
				foreach (Delegate entry in entries)
				{
					if (entry.Target is OwnedHandler<T> owned && Array.Exists(parts, part => owned.Wraps(part)))
					{
						Debug.LogError($"EventManager.Disconnect<{typeof(T).Name}>: {owned.Name} was connected with an owner and cannot be disconnected as part of a combined delegate; disconnect it on its own");
						break;
					}
				}
				return null;
			}
			for (int i = entries.Length - 1; i >= 0; i--)
			{
				if (entries[i].Target is OwnedHandler<T> owned)
				{
					if (owned.Wraps(handler))
					{
						return owned;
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
			// Each Connect makes its own wrapper, so a wrapper is on the bus
			// at most once; this says whether it still is.
			private bool m_connected = true;

			public OwnedHandler(UnityEngine.Object owner, OnEvent<T> handler)
			{
				m_owner = owner;
				m_handler = handler;
			}

			public string Name => m_handler.Method.Name;

			public void Invoke(T data)
			{
				if (m_owner == null)
				{
					// Send calls the handlers it read before the first one ran,
					// so leaving the bus here does not change who else this send
					// reaches. A nested send may already have removed it.
					if (m_connected)
					{
						Remove();
					}
					return;
				}
				m_handler(data);
			}

			public bool Wraps(Delegate handler) => m_handler.Equals(handler);

			public void Remove()
			{
				// Only once: a second remove would count OwnedCount down for an entry that is already gone.
				if (!m_connected)
					return;
				// Mono's Delegate.Remove leaves a multicast delegate with a
				// single entry when removing a combined delegate leaves one
				// (Disconnect(a + b) on [x, a, b]), and then throws
				// InvalidOperationException when that entry is removed. The
				// plain -= has always failed the same way, but an owned entry
				// also removes itself during a send, where a throw would stop
				// the handlers after it. When this wrapper is all that is
				// left, the bus is empty.
				OnEvent<T> connected = EventManager.EventTypeManager<T>.handler;
				Delegate[] entries = connected?.GetInvocationList();
				if (entries != null && entries.Length == 1 && ReferenceEquals(entries[0].Target, this))
				{
					EventManager.EventTypeManager<T>.handler = null;
				}
				else
				{
					EventManager.EventTypeManager<T>.handler -= Invoke;
				}
				EventManager.EventTypeManager<T>.OwnedCount--;
				m_connected = false;
			}
		}

		private class EventTypeManager<T> where T : Event
		{
			// Without a domain reload the handlers the last Play session
			// connected and never disconnected would still be called.
			static EventTypeManager()
			{
				StaticState.ResetOnPlay(() =>
				{
					EventManager.EventTypeManager<T>.handler = null;
					EventManager.EventTypeManager<T>.OwnedCount = 0;
				});
			}

			public static OnEvent<T> handler;

			// How many owned entries handler holds: while there are none,
			// Disconnect is the plain -= and reads nothing else.
			public static int OwnedCount;
		}
	}
}
