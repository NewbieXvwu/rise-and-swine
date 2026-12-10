﻿using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	/// <summary>Keeps a locked part button's animation where it was when the button is hidden and shown again.</summary>
	public class PartButtonLock : MonoBehaviour
	{
		private void OnEnable()
		{
			m_playback = GetComponent<AnimationPlayback>();
			PlaybackState state = m_playback ? m_playback.DefaultState : null;
			if (state == null)
			{
				Debug.LogError("PartButtonLock needs an AnimationPlayback with a default clip.", this);
				return;
			}
			state.Time = m_savedAnimationTime;
			if (!m_playback.Play())
			{
				Debug.LogError("PartButtonLock could not play its default clip.", this);
			}
		}

		private void Update()
		{
			PlaybackState state = m_playback ? m_playback.DefaultState : null;
			if (m_playback && m_playback.IsPlaying && state != null)
			{
				m_savedAnimationTime = state.Time;
			}
		}

		private AnimationPlayback m_playback;

		private float m_savedAnimationTime;
	}
}
