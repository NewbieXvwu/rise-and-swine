using UnityEngine;

public class RotateAnimation : MonoBehaviour
{
	private void Update()
	{
		float realtimeSinceStartup = Time.realtimeSinceStartup;
		float num = Time.realtimeSinceStartup - lastRealtimeSinceStartup;
		lastRealtimeSinceStartup = realtimeSinceStartup;
		transform.Rotate(Vector3.back, num * speed);
	}

	public float speed = 90f;

	private float lastRealtimeSinceStartup;
}
