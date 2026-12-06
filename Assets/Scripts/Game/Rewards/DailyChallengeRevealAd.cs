using System;
using UnityEngine;
using TMPro;
using RiseAndSwine.Core;

namespace RiseAndSwine.Rewards
{
	public class DailyChallengeRevealAd : MonoBehaviour
	{
		private void Awake()
		{
			adLoading.SetActive(false);
			adDisabled.SetActive(false);
			adEnabled.SetActive(false);
			adWatched.SetActive(false);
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
			if (initialized || !Singleton<DailyChallenge>.Instance.Initialized)
			{
				return;
			}
			Singleton<DailyChallenge>.Instance.OnInitialize = (Action)Delegate.Remove(Singleton<DailyChallenge>.Instance.OnInitialize, new Action(Initialize));
			DailyChallenge dailyChallenge = Singleton<DailyChallenge>.Instance;
			dailyChallenge.OnDailyChallengeChanged += new Action(Refresh);
			initialized = true;
			Refresh();
		}

		private void Refresh()
		{
			if (Singleton<DailyChallenge>.Instance.Challenges[challengeIndex].collected)
			{
				adDisabled.SetActive(false);
				adEnabled.SetActive(false);
				adLoading.SetActive(false);
				adWatched.SetActive(false);
			}
			else
			{
				// The location is free now: opening the challenge reveals it
				// instead of asking for a video that this fork cannot play.
				EnableLevelButton();
			}
			debugLootCrateLocation.text = Singleton<DailyChallenge>.Instance.Challenges[challengeIndex].Location;
		}

		private void OnEnable()
		{
			if (initialized)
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
			adDisabled.SetActive(false);
			adEnabled.SetActive(false);
			adLoading.SetActive(false);
			Singleton<DailyChallenge>.Instance.SetLocationRevealed(challengeIndex);
			// The reveal no longer downloads a challenge image, so the loader never
			// reaches ImageReady and waiting for it kept the play button hidden.
			adWatched.SetActive(!Singleton<DailyChallenge>.Instance.DailyChallengeCollected(challengeIndex));
			debugLootCrateLocation.transform.parent.gameObject.SetActive(!Singleton<DailyChallenge>.Instance.DailyChallengeCollected(challengeIndex));
			debugLootCrateLocation.text = Singleton<DailyChallenge>.Instance.Challenges[challengeIndex].Location;
		}

		public void WatchAd()
		{
			EnableLevelButton();
		}

		[SerializeField]
		private GameObject adEnabled;

		[SerializeField]
		private GameObject adDisabled;

		[SerializeField]
		private GameObject adWatched;

		[SerializeField]
		private GameObject adLoading;

		[SerializeField]
		private int challengeIndex;

		[SerializeField]
		private TMP_Text debugLootCrateLocation;

		private bool initialized;
	}
}
