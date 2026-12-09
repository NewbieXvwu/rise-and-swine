using RiseAndSwine.SpineBake;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class AnimationLoop : MonoBehaviour
	{
		private void Start()
		{
			Play();
		}

		private void Update()
		{
			if (m_animationPlaying)
			{
				return;
			}
			m_counter -= Time.deltaTime;
			if (m_counter <= 0f)
			{
				Play();
			}
		}

		private void Play()
		{
			if (m_compactAnimation != null && m_compactAnimation.State != null)
			{
				m_compactAnimation.State.SetAnimation(0, m_animationName, false);
				m_compactAnimation.State.End -= OnCompactAnimationEnd;
				m_compactAnimation.State.End += OnCompactAnimationEnd;
				m_animationPlaying = true;
				return;
			}
			if (!m_reportedMissingPlayer)
			{
				m_reportedMissingPlayer = true;
				Debug.LogError("AnimationLoop on " + name + " has no animation player.", this);
			}
		}

		private void OnDestroy()
		{
			if (m_compactAnimation != null && m_compactAnimation.State != null)
			{
				m_compactAnimation.State.End -= OnCompactAnimationEnd;
			}
		}

		private void OnCompactAnimationEnd(SpineCompactAnimationState state, int trackIndex)
		{
			m_counter = m_interval;
			m_animationPlaying = false;
		}

		[FormerlySerializedAs("compactAnimation")]
		[SerializeField]
		private SpineCompactPlayback m_compactAnimation;

		[FormerlySerializedAs("interval")]
		[SerializeField]
		private float m_interval;

		[FormerlySerializedAs("animationName")]
		[SerializeField]
		private string m_animationName;

		private bool m_animationPlaying;

		private bool m_reportedMissingPlayer;

		private float m_counter;
	}
}
