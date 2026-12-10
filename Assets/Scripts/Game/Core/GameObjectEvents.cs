using System;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>Forwards Unity's enable, disable and visibility messages of its GameObject to callbacks, for code that watches an object it does not own.</summary>
	public class GameObjectEvents : MonoBehaviour
	{
		private void OnEnable()
		{
			if (OnEnabled != null)
			{
				OnEnabled(true);
			}
		}

		private void OnDisable()
		{
			if (OnEnabled != null)
			{
				OnEnabled(false);
			}
		}

		private void OnBecameVisible()
		{
			if (OnVisible != null)
			{
				OnVisible(true);
			}
		}

		private void OnBecameInvisible()
		{
			if (OnVisible != null)
			{
				OnVisible(false);
			}
		}

		public Action<bool> OnVisible;

		public Action<bool> OnEnabled;
	}
}
