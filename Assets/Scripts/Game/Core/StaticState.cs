using System;
using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>
	/// Resets static state when Play mode starts without a domain reload (the
	/// only option from Unity 6.8), for the types that cannot hold a
	/// [RuntimeInitializeOnLoadMethod] reset of their own: generic types, whose
	/// closed types Unity cannot call, and structs. Such a type registers its
	/// reset from its static constructor, so only a type that has been
	/// initialized is reset, and nothing is initialized earlier than the game
	/// would. After a domain reload nothing is registered yet and ResetAll does
	/// nothing. tools/namecheck (StaticStateChecks) checks that each registered
	/// assignment restores the member's initializer.
	/// </summary>
	public static class StaticState
	{
		// Unity may run a MonoBehaviour's static constructor on a loading thread.
		private static readonly List<Action> s_resets = new List<Action>();

		public static void ResetOnPlay(Action reset)
		{
			lock (s_resets)
			{
				s_resets.Add(reset);
			}
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetAll()
		{
			Action[] resets;
			lock (s_resets)
			{
				resets = s_resets.ToArray();
			}
			foreach (Action reset in resets)
			{
				reset();
			}
		}
	}
}
