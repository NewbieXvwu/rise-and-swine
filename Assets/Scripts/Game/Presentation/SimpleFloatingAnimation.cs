using UnityEngine;
using RiseAndSwine.Core;

namespace RiseAndSwine.Presentation
{
	public class SimpleFloatingAnimation : MonoBehaviour
	{
		// The sine starts this far into its cycle.
		private const float PhaseOffset = 5f;

		private void Awake()
		{
			m_transform = transform;
			m_startingPosition = Vector3.zero;
			m_timer = 0f;
		}

		private void Update()
		{
			if (m_startingPosition == Vector3.zero)
			{
				m_startingPosition = m_transform.position;
			}
			if (enabled)
			{
				m_transform.position = m_startingPosition + m_direction * FloatMath.Sin((m_timer - PhaseOffset) * m_power);
			}
			m_timer += Time.deltaTime;
		}

		[SerializeField]
		private Vector3 m_direction;

		[SerializeField]
		private float m_power;

		private Vector3 m_startingPosition;

		private float m_timer;

		private Transform m_transform;
	}
}
