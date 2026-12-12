using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class ParallaxCloudMover : CloudMover
	{
		private void Update()
		{
			Vector3 localPosition = transform.localPosition + Vector3.right * Velocity * Time.deltaTime;
			if (Mathf.Sign(Velocity) * localPosition.x > transform.parent.position.x + Limits)
			{
				localPosition.x = -Limits * Mathf.Sign(Velocity);
			}
			if (Mathf.Sign(Velocity) * localPosition.x < transform.parent.position.x - Limits)
			{
				localPosition.x = Limits * Mathf.Sign(Velocity);
			}
			transform.localPosition = localPosition;
		}
	}
}
