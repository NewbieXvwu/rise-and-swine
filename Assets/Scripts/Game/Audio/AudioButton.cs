using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Audio
{
	public class AudioButton : MonoBehaviour
	{
		private void OnEnable()
		{
			AudioManager.AudioMuteChanged += HandleAudioMuteChanged;
			m_audioOffButton = transform.Find("AudioOffButton").gameObject;
			m_audioOnButton = transform.Find("AudioOnButton").gameObject;
			m_audioOnButton.SetActive(false);
			m_audioOffButton.SetActive(false);
			RefreshAudioButtonState();
		}

		private void OnDisable()
		{
			AudioManager.AudioMuteChanged -= HandleAudioMuteChanged;
		}

		private void HandleAudioMuteChanged(bool muted)
		{
			RefreshAudioButtonState();
		}

		private void RefreshAudioButtonState()
		{
			if (Singleton<AudioManager>.IsInstantiated() && Singleton<AudioManager>.Instance.AudioMuted)
			{
				m_audioOnButton.SetActive(false);
				m_audioOffButton.SetActive(true);
			}
			else
			{
				m_audioOffButton.SetActive(false);
				m_audioOnButton.SetActive(true);
			}
		}

		public void ToggleAudio()
		{
			Singleton<AudioManager>.Instance.ToggleMute();
			RefreshAudioButtonState();
		}

		private GameObject m_audioOffButton;

		private GameObject m_audioOnButton;
	}
}
