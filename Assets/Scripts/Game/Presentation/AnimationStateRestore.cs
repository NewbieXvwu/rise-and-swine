using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class AnimationStateRestore : MonoBehaviour
	{
		private void OnEnable()
		{
			m_animation = GetComponent<AnimationPlayback>();
			if (!m_animation)
			{
				Debug.LogError("AnimationStateRestore requires an AnimationPlayback.", this);
				return;
			}
			if (!m_animation.Clip)
			{
				Debug.LogError("AnimationStateRestore has no default clip.", this);
				return;
			}
			if (m_time > 0f)
			{
				PlaybackState state = m_animation.GetState(m_animation.Clip);
				if (state == null)
				{
					Debug.LogError($"AnimationStateRestore has no state for {m_animation.Clip.name}.", this);
				}
				else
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
				PlaybackState state = m_animation.GetState(m_animation.Clip);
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
}
