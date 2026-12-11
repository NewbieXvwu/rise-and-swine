using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class RotateAnimation : MonoBehaviour
	{
		// Serialized default rotation speed, in degrees per second.
		private const float DefaultSpeed = 90f;

		private void Update()
		{
			float realtimeSinceStartup = Time.realtimeSinceStartup;
			float deltaTime = Time.realtimeSinceStartup - m_lastRealtimeSinceStartup;
			m_lastRealtimeSinceStartup = realtimeSinceStartup;
			transform.Rotate(Vector3.back, deltaTime * m_speed);
		}

		[FormerlySerializedAs("speed")]
		[SerializeField]
		private float m_speed = DefaultSpeed;

		private float m_lastRealtimeSinceStartup;
	}
}
