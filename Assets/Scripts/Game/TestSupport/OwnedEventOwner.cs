#if UNITY_EDITOR
using System;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// An owner for OwnedEventTestSupport's subscriptions: a component that
	/// does nothing but report its OnDestroy, so a check can see what Unity's
	/// == says while it runs.
	/// </summary>
	public sealed class OwnedEventOwner : MonoBehaviour
	{
		public Action<OwnedEventOwner> Destroying { get; set; }

		private void OnDestroy()
		{
			Destroying?.Invoke(this);
		}
	}
}
#endif
