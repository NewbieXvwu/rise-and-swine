using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class CloudMover : MonoBehaviour
	{
		// Defaults of the serialized tuning; the scene's values take precedence.
		private const float DefaultVelocity = 10f;

		private const float DefaultLimits = 100f;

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
		[SerializeField]
		private float m_velocity = DefaultVelocity;
		public float Velocity { get => m_velocity; set => m_velocity = value; }

		[HideInInspector]
		[SerializeField]
		private float m_limits = DefaultLimits;
		public float Limits { get => m_limits; set => m_limits = value; }
	}
}
