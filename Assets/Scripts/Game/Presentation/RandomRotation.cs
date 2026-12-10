using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class RandomRotation : MonoBehaviour
	{
		private void Awake()
		{
			m_rotationVelocity = UnityEngine.Random.Range(m_minRotation, m_maxRotation);
			m_currentRotation = transform.rotation.eulerAngles;
		}

		private void Update()
		{
			m_currentRotation.z = m_currentRotation.z + m_rotationVelocity * Time.unscaledDeltaTime;
			transform.rotation = Quaternion.Euler(m_currentRotation);
		}

		[FormerlySerializedAs("maxRotation")]
		[SerializeField]
		private float m_maxRotation;

		[FormerlySerializedAs("minRotation")]
		[SerializeField]
		private float m_minRotation;

		private float m_rotationVelocity;

		private Vector3 m_currentRotation;
	}
}
