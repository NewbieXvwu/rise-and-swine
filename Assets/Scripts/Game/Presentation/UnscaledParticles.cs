using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class UnscaledParticles : MonoBehaviour
	{
		private void Awake()
		{
			if (particles == null)
			{
				particles = GetComponent<ParticleSystem>();
			}
		}

		private void Update()
		{
			if (Time.timeScale != 1f)
			{
				particles.Simulate(Time.unscaledDeltaTime, true, false);
			}
		}

		[SerializeField]
		private ParticleSystem particles;
	}
}
