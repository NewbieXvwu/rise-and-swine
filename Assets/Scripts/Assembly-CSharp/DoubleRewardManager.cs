using System;
using UnityEngine;

public class DoubleRewardManager : Singleton<DoubleRewardManager>
{
	public bool HasDoubleReward
	{
		get
		{
			return this.DoubleRewardTimeRemaining > 0f;
		}
	}

	public bool CanClaimReward
	{
		get
		{
			if (this.HasDoubleReward || !Singleton<TimeManager>.IsInstantiated())
			{
				return false;
			}
			return !GameProgress.IsDoubleRewardCooldownActive();
		}
	}

	public float DoubleRewardTimeRemaining
	{
		get
		{
			return this.doubleRewardEndTime - Time.realtimeSinceStartup;
		}
	}

	public int RewardCoins
	{
		get
		{
			return this.rewardCoins;
		}
	}

	public string FormattedRewardTime
	{
		get
		{
			TimeSpan time = TimeSpan.FromSeconds((double)Mathf.Clamp((float)this.rewardTime, 0f, float.MaxValue));
			if (time.TotalMinutes > 0.0)
			{
				return TimeFormatter.Format2Minutes(time);
			}
			return TimeFormatter.Format2Seconds(time);
		}
	}

	public string FormattedDoubleRewardTimeRemaining
	{
		get
		{
			TimeSpan time = TimeSpan.FromSeconds((double)Mathf.Clamp(this.DoubleRewardTimeRemaining, 0f, float.MaxValue));
			if (time.TotalMinutes > 0.0)
			{
				return TimeFormatter.Format2Minutes(time);
			}
			return TimeFormatter.Format2Seconds(time);
		}
	}

	private void Awake()
	{
		base.SetAsPersistant();
		if (Singleton<GameConfigurationManager>.Instance.HasData)
		{
			this.ReadConfiguration();
			this.Initialize();
		}
		else
		{
			GameConfigurationManager instance = Singleton<GameConfigurationManager>.Instance;
			instance.OnHasData = (Action)Delegate.Combine(instance.OnHasData, new Action(delegate ()
			{
				this.ReadConfiguration();
				this.Initialize();
			}));
		}
	}

	private void ReadConfiguration()
	{
		this.rewardTime = Singleton<GameConfigurationManager>.Instance.GetValue<int>("double_reward_duration", "seconds");
		this.cooldownTime = Singleton<GameConfigurationManager>.Instance.GetValue<int>("double_reward_interval", "seconds");
		this.rewardCoins = Singleton<GameConfigurationManager>.Instance.GetValue<int>("double_reward_coin_reward", "coin_reward");
	}

	private void Initialize()
	{
		this.RestoreActiveReward();
	}

	// The reward window survives leaving the level; the icon counts down the
	// remaining time and the cooldown key stops a second claim.
	private void RestoreActiveReward()
	{
		if (!Singleton<TimeManager>.IsInstantiated())
		{
			return;
		}
		int start = GameProgress.GetDoubleRewardStartTime();
		int now = Singleton<TimeManager>.Instance.CurrentEpochTime;
		if (start > 0 && now >= start && now < start + this.rewardTime)
		{
			this.doubleRewardEndTime = Time.realtimeSinceStartup + (float)(start + this.rewardTime - now);
		}
	}

	public bool ClaimReward()
	{
		if (!this.CanClaimReward)
		{
			return false;
		}
		int now = Singleton<TimeManager>.Instance.CurrentEpochTime;
		GameProgress.SetDoubleRewardStartTime(now);
		GameProgress.StartDoubleRewardCooldown(this.cooldownTime);
		this.doubleRewardEndTime = Time.realtimeSinceStartup + (float)this.rewardTime;
		if (DoubleRewardIcon.Instance != null)
		{
			DoubleRewardIcon.Instance.gameObject.SetActive(true);
		}
		if (this.OnRewardClaimed != null)
		{
			this.OnRewardClaimed();
			this.OnRewardClaimed = null;
		}
		return true;
	}

	public Action OnRewardClaimed;

	private int rewardTime;

	private int cooldownTime;

	private int rewardCoins;

	private float doubleRewardEndTime;
}
