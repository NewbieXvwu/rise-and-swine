using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class CloudMover : MonoBehaviour
	{
		private void Update()
		{
			Vector3 position = transform.position + Vector3.right * m_velocity * Time.deltaTime;
			if (Mathf.Sign(m_velocity) * position.x > transform.parent.position.x + m_limits)
			{
				position.x = -m_limits * Mathf.Sign(m_velocity);
			}
			if (Mathf.Sign(m_velocity) * position.x < transform.parent.position.x - m_limits)
			{
				position.x = m_limits * Mathf.Sign(m_velocity);
			}
			transform.position = position;
		}

		[HideInInspector]
		public float m_velocity = 10f;

		[HideInInspector]
		public float m_limits = 100f;
	}
}
