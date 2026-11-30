using UnityEngine;

public class AudioButton : MonoBehaviour
{
	private void OnEnable()
	{
		AudioManager.onAudioMuted += HandleAudioManageronAudioMuted;
		audioOffButton = base.transform.Find("AudioOffButton").gameObject;
		audioOnButton = base.transform.Find("AudioOnButton").gameObject;
		audioOnButton.SetActive(false);
		audioOffButton.SetActive(false);
		RefreshAudioButtonState();
	}

	private void OnDisable()
	{
		AudioManager.onAudioMuted -= HandleAudioManageronAudioMuted;
	}

	private void HandleAudioManageronAudioMuted(bool muted)
	{
		RefreshAudioButtonState();
	}

	private void RefreshAudioButtonState()
	{
		if (Singleton<AudioManager>.IsInstantiated() && Singleton<AudioManager>.Instance.AudioMuted)
		{
			audioOnButton.SetActive(false);
			audioOffButton.SetActive(true);
		}
		else
		{
			audioOffButton.SetActive(false);
			audioOnButton.SetActive(true);
		}
	}

	public void ToggleAudio()
	{
		Singleton<AudioManager>.Instance.ToggleMute();
		RefreshAudioButtonState();
	}

	private GameObject audioOffButton;

	private GameObject audioOnButton;
}
