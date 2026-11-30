using UnityEngine;

public class UnscaledParticles : MonoBehaviour
{
	private void Awake()
	{
		if (particles == null)
		{
			particles = base.GetComponent<ParticleSystem>();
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
