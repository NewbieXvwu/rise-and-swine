using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class RigidbodyRotationConstraints : MonoBehaviour
{
	private void Start()
	{
		rb = base.GetComponent<Rigidbody>();
		startRotation = base.transform.localRotation;
	}

	private void LateUpdate()
	{
		byte b = (byte)rb.constraints;
		Quaternion localRotation = new Quaternion(((b & 16) == 0) ? base.transform.localRotation.x : startRotation.x, ((b & 32) == 0) ? base.transform.localRotation.y : startRotation.y, ((b & 64) == 0) ? base.transform.localRotation.z : startRotation.z, base.transform.localRotation.w);
		base.transform.localRotation = localRotation;
	}

	private Rigidbody rb;

	private Quaternion startRotation;
}
