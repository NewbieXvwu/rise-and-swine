using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class ButtonLock : MonoBehaviour
	{
		private void OnEnable()
		{
			if (isBeingUnlocked)
			{
				NotifyUnlocked();
			}
		}

		private void OnDisable()
		{
			AnimationPlayback playback = GetComponent<AnimationPlayback>();
			isBeingUnlocked = playback && playback.IsPlaying;
		}

		private void Start()
		{
			UpdateState();
			m_started = true;
		}

		public void NotifyUnlocked()
		{
			if (m_started)
			{
				UpdateState();
			}
		}

		private void UpdateState()
		{
			GameProgress.ButtonUnlockState buttonUnlockState = GameProgress.GetButtonUnlockState(m_buttonId);
			if (buttonUnlockState == GameProgress.ButtonUnlockState.Unlocked)
			{
				gameObject.SetActive(false);
			}
			else if (buttonUnlockState == GameProgress.ButtonUnlockState.UnlockNow)
			{
				Unlock();
			}
			else
			{
				gameObject.SetActive(true);
				if (transform.parent.GetComponent<TooltipInfo>() == null)
				{
					transform.parent.GetComponent<Button>().Lock(true);
				}
			}
		}

		private void Unlock()
		{
			gameObject.SetActive(true);
			GameProgress.SetButtonUnlockState(m_buttonId, GameProgress.ButtonUnlockState.Unlocked);
			transform.parent.GetComponent<Button>().Lock(false);
			RaceLevelButton component = transform.parent.GetComponent<RaceLevelButton>();
			if (m_raceLevelSelector != null)
			{
				string sceneName = LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Race, component.m_raceLevelIdentifier).SceneName();
				if (GameProgress.IsLevelCompleted(sceneName))
				{
					gameObject.SetActive(false);
					return;
				}
			}
			AnimationPlayback playback = GetComponent<AnimationPlayback>();
			if (!playback || !playback.Play())
			{
				Debug.LogError("ButtonLock could not play its unlock animation.", this);
			}
			if (m_unlockSound)
			{
				Singleton<AudioManager>.Instance.Play2dEffect(m_unlockSound);
			}
			if (m_unlockParticles)
			{
				StartCoroutine(StartParticles(playback && playback.Clip ? playback.Clip.length : 0f));
			}
		}

		private IEnumerator StartParticles(float delay)
		{
			yield return new WaitForSeconds(delay);
			if (m_unlockParticles)
			{
				m_unlockParticles.Play();
			}
			yield break;
		}

		[SerializeField]
		private string m_buttonId = "undefined";

		[SerializeField]
		private AudioSource m_unlockSound;

		[SerializeField]
		private ParticleSystem m_unlockParticles;

		private bool m_started;

		[SerializeField]
		private RaceLevelSelector m_raceLevelSelector;

		private bool isBeingUnlocked;
	}
}
