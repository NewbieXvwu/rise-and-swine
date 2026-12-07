using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class RealtimeParticles : MonoBehaviour
	{
		private void Awake()
		{
			ps = GetComponent<ParticleSystem>();
		}

		private void Update()
		{
			if (ps == null)
			{
				return;
			}
			if (Time.timeScale < 0.01f)
			{
				if (emitCount > 0 && lastEmitTime + emitInterval < Time.realtimeSinceStartup)
				{
					ps.Emit(emitCount);
					lastEmitTime = Time.realtimeSinceStartup;
				}
				if (ps.particleCount > 0)
				{
					ps.Simulate(Time.unscaledDeltaTime, true, false);
				}
			}
		}

		[SerializeField]
		private float emitInterval = 1f;

		[SerializeField]
		private int emitCount;

		private ParticleSystem ps;

		private float lastEmitTime;
	}
}
