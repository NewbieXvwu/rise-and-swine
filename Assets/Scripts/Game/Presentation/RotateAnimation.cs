using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class RotateAnimation : MonoBehaviour
	{
		private void Update()
		{
			float realtimeSinceStartup = Time.realtimeSinceStartup;
			float deltaTime = Time.realtimeSinceStartup - lastRealtimeSinceStartup;
			lastRealtimeSinceStartup = realtimeSinceStartup;
			transform.Rotate(Vector3.back, deltaTime * speed);
		}

		public float speed = 90f;

		private float lastRealtimeSinceStartup;
	}
}
