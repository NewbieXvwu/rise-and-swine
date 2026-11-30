using UnityEngine;

public class PitchRandomizer : AudioFX
{
	protected override void ProcessAudio()
	{
		base.ProcessAudio();
		Mathf.Clamp(m_pitchMin, -3f, m_pitchMax);
		Mathf.Clamp(m_pitchMax, m_pitchMin, 3f);
		base.GetComponent<AudioSource>().pitch = UnityEngine.Random.Range(m_pitchMin, m_pitchMax);
	}

	public float m_pitchMin;

	public float m_pitchMax;
}
