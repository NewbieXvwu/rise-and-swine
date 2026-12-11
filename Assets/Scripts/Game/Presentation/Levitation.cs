using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class Levitation : WPFMonoBehaviour
	{
		// One full turn in radians.
		private const float FullTurn = 2f * Mathf.PI;

		private void Awake()
		{
			m_cachedTransform = transform;
			m_original = m_cachedTransform.localPosition;
			m_max = FullTurn;
		}

		private void Update()
		{
			m_elapsed += Time.unscaledDeltaTime * m_speed;
			m_elapsed %= m_max;
			m_cachedTransform.localPosition = m_original + new Vector3(0f, FloatMath.Sin(m_elapsed) * m_magnitude);
		}

		[FormerlySerializedAs("magnitude")]
		[SerializeField]
		private float m_magnitude;

		[FormerlySerializedAs("speed")]
		[SerializeField]
		private float m_speed = 1f;

		private Vector3 m_original;

		private Transform m_cachedTransform;

		private float m_elapsed;

		private float m_max;
	}
}
