using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class ParallaxCloudMover : CloudMover
	{
		private void Update()
		{
			Vector3 localPosition = transform.localPosition + Vector3.right * m_velocity * Time.deltaTime;
			if (Mathf.Sign(m_velocity) * localPosition.x > transform.parent.position.x + m_limits)
			{
				localPosition.x = -m_limits * Mathf.Sign(m_velocity);
			}
			if (Mathf.Sign(m_velocity) * localPosition.x < transform.parent.position.x - m_limits)
			{
				localPosition.x = m_limits * Mathf.Sign(m_velocity);
			}
			transform.localPosition = localPosition;
		}
	}
}
