using UnityEngine;

namespace RiseAndSwine.Audio
{
	public class PitchRandomizer : AudioFX
	{
		protected override void ProcessAudio()
		{
			base.ProcessAudio();
			Mathf.Clamp(m_pitchMin, -3f, m_pitchMax);
			Mathf.Clamp(m_pitchMax, m_pitchMin, 3f);
			GetComponent<AudioSource>().pitch = UnityEngine.Random.Range(m_pitchMin, m_pitchMax);
		}

		[SerializeField]
		private float m_pitchMin;

		[SerializeField]
		private float m_pitchMax;
	}
}
