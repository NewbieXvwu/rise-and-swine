using System.Collections;
using UnityEngine;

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
		isBeingUnlocked = base.GetComponent<Animation>().isPlaying;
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
			base.gameObject.SetActive(false);
		}
		else if (buttonUnlockState == GameProgress.ButtonUnlockState.UnlockNow)
		{
			Unlock();
		}
		else
		{
			base.gameObject.SetActive(true);
			if (base.transform.parent.GetComponent<TooltipInfo>() == null)
			{
				base.transform.parent.GetComponent<Button>().Lock(true);
			}
		}
	}

	private void Unlock()
	{
		base.gameObject.SetActive(true);
		GameProgress.SetButtonUnlockState(m_buttonId, GameProgress.ButtonUnlockState.Unlocked);
		base.transform.parent.GetComponent<Button>().Lock(false);
		RaceLevelButton component = base.transform.parent.GetComponent<RaceLevelButton>();
		if (m_raceLevelSelector != null)
		{
			string sceneName = m_raceLevelSelector.m_raceLevels.GetLevelData(component.m_raceLevelIdentifier).SceneName;
			if (GameProgress.IsLevelCompleted(sceneName))
			{
				base.gameObject.SetActive(false);
				return;
			}
		}
		base.GetComponent<Animation>().Play();
		if (m_unlockSound)
		{
			Singleton<AudioManager>.Instance.Play2dEffect(m_unlockSound);
		}
		if (m_unlockParticles)
		{
			base.StartCoroutine(StartParticles(base.GetComponent<Animation>().clip.length));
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

	public string m_buttonId = "undefined";

	public AudioSource m_unlockSound;

	public ParticleSystem m_unlockParticles;

	private bool m_started;

	[SerializeField]
	private RaceLevelSelector m_raceLevelSelector;

	private bool isBeingUnlocked;
}
