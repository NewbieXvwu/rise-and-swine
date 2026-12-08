using System;
using UnityEngine;
using TMPro;
using RiseAndSwine.Core;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class DailyChallengeRevealAd : MonoBehaviour
	{
		private void Awake()
		{
			m_adLoading.SetActive(false);
			m_adDisabled.SetActive(false);
			m_adEnabled.SetActive(false);
			m_adWatched.SetActive(false);
		}

		private void OnDestroy()
		{
			if (Singleton<DailyChallenge>.IsInstantiated())
			{
				DailyChallenge dailyChallenge = Singleton<DailyChallenge>.Instance;
				dailyChallenge.OnInitialize -= new Action(Initialize);
				DailyChallenge dailyChallengeEvents = Singleton<DailyChallenge>.Instance;
				dailyChallengeEvents.OnDailyChallengeChanged -= new Action(Refresh);
			}
		}

		private void Initialize()
		{
			if (m_initialized || !Singleton<DailyChallenge>.Instance.Initialized)
			{
				return;
			}
			Singleton<DailyChallenge>.Instance.OnInitialize = (Action)Delegate.Remove(Singleton<DailyChallenge>.Instance.OnInitialize, new Action(Initialize));
			DailyChallenge dailyChallenge = Singleton<DailyChallenge>.Instance;
			dailyChallenge.OnDailyChallengeChanged += new Action(Refresh);
			m_initialized = true;
			Refresh();
		}

		private void Refresh()
		{
			if (Singleton<DailyChallenge>.Instance.Challenges[m_challengeIndex].Collected)
			{
				m_adDisabled.SetActive(false);
				m_adEnabled.SetActive(false);
				m_adLoading.SetActive(false);
				m_adWatched.SetActive(false);
			}
			else
			{
				// The location is free now: opening the challenge reveals it
				// instead of asking for a video that this fork cannot play.
				EnableLevelButton();
			}
			m_debugLootCrateLocation.text = Singleton<DailyChallenge>.Instance.Challenges[m_challengeIndex].Location;
		}

		private void OnEnable()
		{
			if (m_initialized)
			{
				Refresh();
				return;
			}
			if (Singleton<DailyChallenge>.IsInstantiated())
			{
				if (Singleton<DailyChallenge>.Instance.Initialized)
				{
					Initialize();
				}
				else
				{
					DailyChallenge dailyChallenge = Singleton<DailyChallenge>.Instance;
					dailyChallenge.OnInitialize += new Action(Initialize);
				}
			}
		}

		private void EnableLevelButton()
		{
			m_adDisabled.SetActive(false);
			m_adEnabled.SetActive(false);
			m_adLoading.SetActive(false);
			Singleton<DailyChallenge>.Instance.SetLocationRevealed(m_challengeIndex);
			// The reveal no longer downloads a challenge image, so the loader never
			// reaches ImageReady and waiting for it kept the play button hidden.
			m_adWatched.SetActive(!Singleton<DailyChallenge>.Instance.DailyChallengeCollected(m_challengeIndex));
			m_debugLootCrateLocation.transform.parent.gameObject.SetActive(!Singleton<DailyChallenge>.Instance.DailyChallengeCollected(m_challengeIndex));
			m_debugLootCrateLocation.text = Singleton<DailyChallenge>.Instance.Challenges[m_challengeIndex].Location;
		}

		public void WatchAd()
		{
			EnableLevelButton();
		}

		[FormerlySerializedAs("adEnabled")]
		[SerializeField]
		private GameObject m_adEnabled;

		[FormerlySerializedAs("adDisabled")]
		[SerializeField]
		private GameObject m_adDisabled;

		[FormerlySerializedAs("adWatched")]
		[SerializeField]
		private GameObject m_adWatched;

		[FormerlySerializedAs("adLoading")]
		[SerializeField]
		private GameObject m_adLoading;

		[FormerlySerializedAs("challengeIndex")]
		[SerializeField]
		private int m_challengeIndex;

		[FormerlySerializedAs("debugLootCrateLocation")]
		[SerializeField]
		private TMP_Text m_debugLootCrateLocation;

		private bool m_initialized;
	}
}
