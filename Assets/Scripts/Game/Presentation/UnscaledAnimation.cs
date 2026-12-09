using RiseAndSwine.Modding;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class UnscaledAnimation : MonoBehaviour
	{
		private void Start()
		{
			if (!m_animationPlayback)
			{
				Debug.LogError("UnscaledAnimation requires an AnimationPlayback.", this);
			}
		}

		private void Update()
		{
			if (!m_animationPlayback)
			{
				return;
			}
			PlaybackState state = m_animationPlayback.GetState(m_animationPlayback.Clip);
			if (state == null)
			{
				return;
			}
			if (m_animationPlayback.IsPlaying && Time.timeScale != 1f)
			{
				state.Time = (m_elapsedTime += Time.unscaledDeltaTime);
				m_animationPlayback.Sample();
			}
			if (state.Time > m_animationPlayback.Clip.length)
			{
				m_animationPlayback.Stop();
				m_elapsedTime = 0f;
			}
		}

		[FormerlySerializedAs("animation")]
		[SerializeField]
		private AnimationPlayback m_animationPlayback;

		private bool m_playing;

		private float m_elapsedTime;
	}
}
