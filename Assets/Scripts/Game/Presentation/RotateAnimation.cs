using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class RotateAnimation : MonoBehaviour
	{
		private void Update()
		{
			float realtimeSinceStartup = Time.realtimeSinceStartup;
			float deltaTime = Time.realtimeSinceStartup - m_lastRealtimeSinceStartup;
			m_lastRealtimeSinceStartup = realtimeSinceStartup;
			transform.Rotate(Vector3.back, deltaTime * m_speed);
		}

		[FormerlySerializedAs("speed")]
		[SerializeField]
		private float m_speed = 90f;

		private float m_lastRealtimeSinceStartup;
	}
}
