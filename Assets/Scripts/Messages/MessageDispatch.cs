using System;
using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Messages
{
	/// <summary>Sends a typed message to the components of a GameObject, as SendMessage did.</summary>
	// Typed replacement for GameObject.SendMessage / SendMessageUpwards with
	// SendMessageOptions.DontRequireReceiver.
	//
	// The original game used string messages ("Lit", "OnDataLoaded", ...). They are
	// now interfaces (see MessageReceivers.cs), so a rename is a compile error
	// instead of a silently dropped message. The receivers and their order must
	// stay exactly what SendMessage gave, because some messages are part of level
	// loading and gameplay. MessageDispatchTests checks every rule below against
	// Unity's own SendMessage:
	//  * every component on the object that implements the interface, in the
	//    order the components appear on the GameObject;
	//  * disabled components receive the message too;
	//  * nothing is sent to an object that is not active in the hierarchy;
	//  * SendMessageUpwards visits the object, then its parent, and so on up to the
	//    root, skipping objects that are not active in the hierarchy;
	//  * an exception in one receiver is logged and the remaining receivers still
	//    run, and the sender carries on;
	//  * no receiver is not an error.
	public static class MessageDispatch
	{
		public static void Send<T>(GameObject target, Action<T> invoke) where T : class
		{
			if (!target.activeInHierarchy)
			{
				return;
			}
			// Receivers can send messages themselves (TextUpdated does), so each call
			// takes its own list from the pool.
			List<T> receivers = ListPool<T>.Rent();
			target.GetComponents(receivers);
			for (int i = 0; i < receivers.Count; i++)
			{
				try
				{
					invoke(receivers[i]);
				}
				catch (Exception e)
				{
					Debug.LogException(e, receivers[i] as UnityEngine.Object);
				}
			}
			ListPool<T>.Return(receivers);
		}

		public static void Send<T>(Component target, Action<T> invoke) where T : class
		{
			Send(target.gameObject, invoke);
		}

		public static void SendUpwards<T>(GameObject target, Action<T> invoke) where T : class
		{
			for (Transform transform = target.transform; transform != null; transform = transform.parent)
			{
				Send(transform.gameObject, invoke);
			}
		}

		public static void SendUpwards<T>(Component target, Action<T> invoke) where T : class
		{
			SendUpwards(target.gameObject, invoke);
		}

		private static class ListPool<T>
		{
			private static readonly Stack<List<T>> s_free = new Stack<List<T>>();

			public static List<T> Rent()
			{
				return s_free.Count > 0 ? s_free.Pop() : new List<T>();
			}

			public static void Return(List<T> list)
			{
				list.Clear();
				s_free.Push(list);
			}
		}
	}
}
