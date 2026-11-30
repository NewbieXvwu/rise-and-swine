using System;
using UnityEngine;

public class DailyChallengeRevealAd : MonoBehaviour
{
	private void Awake()
	{
		this.adLoading.SetActive(false);
		this.adDisabled.SetActive(false);
		this.adEnabled.SetActive(false);
		this.adWatched.SetActive(false);
	}

	private void OnDestroy()
	{
		if (Singleton<DailyChallenge>.IsInstantiated())
		{
			DailyChallenge instance = Singleton<DailyChallenge>.Instance;
			instance.OnInitialize = (Action)Delegate.Remove(instance.OnInitialize, new Action(this.Initialize));
			DailyChallenge instance2 = Singleton<DailyChallenge>.Instance;
			instance2.OnDailyChallengeChanged = (Action)Delegate.Remove(instance2.OnDailyChallengeChanged, new Action(this.Refresh));
		}
	}

	private void Initialize()
	{
		if (this.initialized || !Singleton<DailyChallenge>.Instance.Initialized)
		{
			return;
		}
		Singleton<DailyChallenge>.Instance.OnInitialize = (Action)Delegate.Remove(Singleton<DailyChallenge>.Instance.OnInitialize, new Action(this.Initialize));
		DailyChallenge instance = Singleton<DailyChallenge>.Instance;
		instance.OnDailyChallengeChanged = (Action)Delegate.Combine(instance.OnDailyChallengeChanged, new Action(this.Refresh));
		this.initialized = true;
		this.Refresh();
	}

	private void Refresh()
	{
		if (Singleton<DailyChallenge>.Instance.Challenges[this.challengeIndex].collected)
		{
			this.adDisabled.SetActive(false);
			this.adEnabled.SetActive(false);
			this.adLoading.SetActive(false);
			this.adWatched.SetActive(false);
		}
		else
		{
			// The location is free now: opening the challenge reveals it
			// instead of asking for a video that this fork cannot play.
			this.EnableLevelButton();
		}
		this.debugLootCrateLocation.text = Singleton<DailyChallenge>.Instance.Challenges[this.challengeIndex].Location;
	}

	private void OnEnable()
	{
		if (this.initialized)
		{
			this.Refresh();
			return;
		}
		if (Singleton<DailyChallenge>.IsInstantiated())
		{
			if (Singleton<DailyChallenge>.Instance.Initialized)
			{
				this.Initialize();
			}
			else
			{
				DailyChallenge instance = Singleton<DailyChallenge>.Instance;
				instance.OnInitialize = (Action)Delegate.Combine(instance.OnInitialize, new Action(this.Initialize));
			}
		}
	}

	private void EnableLevelButton()
	{
		this.adDisabled.SetActive(false);
		this.adEnabled.SetActive(false);
		this.adLoading.SetActive(false);
		Singleton<DailyChallenge>.Instance.SetLocationRevealed(this.challengeIndex);
		if (Singleton<DailyChallenge>.Instance.DailyChallengeCollected(this.challengeIndex))
		{
			this.adWatched.SetActive(false);
		}
		else if (this.loaders.ImageReady)
		{
			this.adWatched.SetActive(true);
		}
		else
		{
			this.adWatched.SetActive(false);
			DailyChallengeLoader dailyChallengeLoader = this.loaders;
			dailyChallengeLoader.OnImageReady = (Action)Delegate.Combine(dailyChallengeLoader.OnImageReady, new Action(delegate()
			{
				if (this.adWatched != null)
				{
					this.adWatched.SetActive(true);
				}
			}));
		}
		this.debugLootCrateLocation.transform.parent.gameObject.SetActive(!Singleton<DailyChallenge>.Instance.DailyChallengeCollected(this.challengeIndex));
		this.debugLootCrateLocation.text = Singleton<DailyChallenge>.Instance.Challenges[this.challengeIndex].Location;
	}

	public void WatchAd()
	{
		this.EnableLevelButton();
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
	private TextMesh loadingIndicator;

	[SerializeField]
	private int challengeIndex;

	[SerializeField]
	private DailyChallengeLoader loaders;

	[SerializeField]
	private TextMesh debugLootCrateLocation;

	private bool initialized;
}
