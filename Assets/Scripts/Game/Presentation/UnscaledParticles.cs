using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class UnscaledParticles : MonoBehaviour
	{
		private void Awake()
		{
			if (m_particles == null)
			{
				m_particles = GetComponent<ParticleSystem>();
			}
		}

		private void Update()
		{
			if (Time.timeScale != 1f)
			{
				m_particles.Simulate(Time.unscaledDeltaTime, true, false);
			}
		}

		[FormerlySerializedAs("particles")]
		[SerializeField]
		private ParticleSystem m_particles;
	}
}
