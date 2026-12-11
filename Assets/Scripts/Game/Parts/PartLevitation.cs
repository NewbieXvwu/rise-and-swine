using System;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>Pushes its part up with a constant force every physics step, a different one when the part is inside a frame.</summary>
	public class PartLevitation : WPFMonoBehaviour
	{
		private void Awake()
		{
			part = GetComponent<BasePart>();
		}

		private void FixedUpdate()
		{
			if (CachedRigidbody != null)
			{
				float d = (!(part.enclosedInto == null)) ? enclosedForce : force;
				CachedRigidbody.AddForce(Vector3.up * d, ForceMode.Force);
			}
		}

		[SerializeField]
		private float force;

		[SerializeField]
		private float enclosedForce;

		private BasePart part;
	}
}
