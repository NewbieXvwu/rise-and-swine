#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.MessageTests
{
	/// <summary>Records the messages it receives for MessageDispatchTests.</summary>
	public abstract class MessageProbeBase : MonoBehaviour
	{
		public static readonly List<string> Log = new List<string>();

		public string label;

		public bool throws;

		protected void Record(string entry)
		{
			Log.Add(entry);
			if (throws)
			{
				throw new InvalidOperationException($"MessageProbe {label}");
			}
		}
	}
}
#endif
