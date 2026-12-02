using RiseAndSwine.Modding;
using UnityEngine;

public class AnimationStateRestore : MonoBehaviour
{
	private void OnEnable()
	{
		m_animation = GetComponent<AnimationPlayback>();
		if (m_animation && m_animation.Clip && m_time > 0f)
		{
			PlaybackState state = m_animation[m_animation.Clip.name];
			if (state != null)
			{
				state.Time = m_time;
			}
			m_animation.Play();
		}
	}

	private void Update()
	{
		if (m_animation && m_animation.IsPlaying)
		{
			PlaybackState state = m_animation[m_animation.Clip.name];
			if (state != null)
			{
				m_time = state.Time;
			}
		}
		else
		{
			m_time = 0f;
		}
	}

	private AnimationPlayback m_animation;

	private float m_time;
}
