﻿using RiseAndSwine.Modding;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class DisableAfterAnimation : MonoBehaviour
	{
		private void OnEnable()
		{
			m_playback = GetComponent<AnimationPlayback>();
			if (!m_playback)
			{
				Debug.LogError("DisableAfterAnimation needs an AnimationPlayback.", this);
				return;
			}
			AnimationClip clip = string.IsNullOrEmpty(m_animationName) ? m_playback.Clip : m_playback.GetClip(m_animationName);
			if (!clip)
			{
				Debug.LogError($"DisableAfterAnimation could not resolve clip '{m_animationName}'.", this);
				return;
			}
			m_clipName = clip.name;
			m_playback.StateCompleted += OnStateCompleted;
		}

		private void OnDisable()
		{
			if (m_playback)
			{
				m_playback.StateCompleted -= OnStateCompleted;
			}
		}

		private void OnStateCompleted(PlaybackState state)
		{
			if (m_targetObject && state != null && state.Name == m_clipName)
			{
				m_targetObject.SetActive(false);
			}
		}

		private AnimationPlayback m_playback;

		private string m_clipName;

		[FormerlySerializedAs("target")]
		[SerializeField]
		private GameObject m_targetObject;

		[FormerlySerializedAs("animName")]
		[SerializeField]
		private string m_animationName;
	}
}
