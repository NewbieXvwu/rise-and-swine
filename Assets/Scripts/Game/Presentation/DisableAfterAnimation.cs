﻿using RiseAndSwine.Modding;
using UnityEngine;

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
			AnimationClip clip = string.IsNullOrEmpty(animName) ? m_playback.Clip : m_playback.GetClip(animName);
			if (!clip)
			{
				Debug.LogError($"DisableAfterAnimation could not resolve clip '{animName}'.", this);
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
			if (target && state != null && state.Name == m_clipName)
			{
				target.SetActive(false);
			}
		}

		private AnimationPlayback m_playback;

		private string m_clipName;

		public GameObject target;

		public string animName;
	}
}
