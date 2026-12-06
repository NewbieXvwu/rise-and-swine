using UnityEngine;

namespace RiseAndSwine.Levels
{
	[RequireComponent(typeof(Rigidbody))]
	public class RigidbodyRotationConstraints : MonoBehaviour
	{
		private void Start()
		{
			rb = GetComponent<Rigidbody>();
			startRotation = transform.localRotation;
		}

		private void LateUpdate()
		{
			byte b = (byte)rb.constraints;
			Quaternion localRotation = new Quaternion(((b & 16) == 0) ? transform.localRotation.x : startRotation.x, ((b & 32) == 0) ? transform.localRotation.y : startRotation.y, ((b & 64) == 0) ? transform.localRotation.z : startRotation.z, transform.localRotation.w);
			transform.localRotation = localRotation;
		}

		private Rigidbody rb;

		private Quaternion startRotation;
	}
}
