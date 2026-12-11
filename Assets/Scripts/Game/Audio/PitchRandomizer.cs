using UnityEngine;

namespace RiseAndSwine.Audio
{
	public class PitchRandomizer : AudioFX
	{
		// The pitch shift is clamped to this range.
		private const float MaxPitchShift = 3f;

		protected override void ProcessAudio()
		{
			base.ProcessAudio();
			Mathf.Clamp(m_pitchMin, -MaxPitchShift, m_pitchMax);
			Mathf.Clamp(m_pitchMax, m_pitchMin, MaxPitchShift);
			GetComponent<AudioSource>().pitch = UnityEngine.Random.Range(m_pitchMin, m_pitchMax);
		}

		[SerializeField]
		private float m_pitchMin;

		[SerializeField]
		private float m_pitchMax;
	}
}
