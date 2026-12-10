using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class RealtimeParticles : MonoBehaviour
	{
		private void Awake()
		{
			m_particleSystem = GetComponent<ParticleSystem>();
		}

		private void Update()
		{
			if (m_particleSystem == null)
			{
				return;
			}
			if (Time.timeScale < 0.01f)
			{
				if (m_emitCount > 0 && m_lastEmitTime + m_emitInterval < Time.realtimeSinceStartup)
				{
					m_particleSystem.Emit(m_emitCount);
					m_lastEmitTime = Time.realtimeSinceStartup;
				}
				if (m_particleSystem.particleCount > 0)
				{
					m_particleSystem.Simulate(Time.unscaledDeltaTime, true, false);
				}
			}
		}

		[FormerlySerializedAs("emitInterval")]
		[SerializeField]
		private float m_emitInterval = 1f;

		[FormerlySerializedAs("emitCount")]
		[SerializeField]
		private int m_emitCount;

		private ParticleSystem m_particleSystem;

		private float m_lastEmitTime;
	}
}
