using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class RealtimeParticles : MonoBehaviour
	{
		// A time scale below this is treated as paused, so particles run on
		// real time.
		private const float PausedTimeScale = 0.01f;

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
			if (Time.timeScale < PausedTimeScale)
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
