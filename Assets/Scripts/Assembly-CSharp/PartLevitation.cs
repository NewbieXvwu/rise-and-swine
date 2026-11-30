using System;
using UnityEngine;

public class PartLevitation : WPFMonoBehaviour
{
	private void Awake()
	{
		part = GetComponent<BasePart>();
	}

	private void FixedUpdate()
	{
		if (rigidbody != null)
		{
			float d = (!(part.enclosedInto == null)) ? enclosedForce : force;
			rigidbody.AddForce(Vector3.up * d, ForceMode.Force);
		}
	}

	[SerializeField]
	private float force;

	[SerializeField]
	private float enclosedForce;

	private BasePart part;
}
