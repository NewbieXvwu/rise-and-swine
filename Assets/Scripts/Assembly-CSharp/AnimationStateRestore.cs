using UnityEngine;

public class AnimationStateRestore : MonoBehaviour
{
	private void OnEnable()
	{
		m_animation = base.GetComponent<Animation>();
		if (m_time > 0f)
		{
			m_animation[base.GetComponent<Animation>().clip.name].time = m_time;
			m_animation.Play();
		}
	}

	private void Update()
	{
		if (m_animation.isPlaying)
		{
			m_time = m_animation[m_animation.clip.name].time;
		}
		else
		{
			m_time = 0f;
		}
	}

	private Animation m_animation;

	private float m_time;
}
