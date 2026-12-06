using System;
using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class DoubleRewardManager : Singleton<DoubleRewardManager>
	{
		public bool HasDoubleReward
		{
			get
			{
				return DoubleRewardTimeRemaining > 0f;
			}
		}

		public bool CanClaimReward
		{
			get
			{
				if (HasDoubleReward || !Singleton<TimeManager>.IsInstantiated())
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
				return doubleRewardEndTime - Time.realtimeSinceStartup;
			}
		}

		public int RewardCoins
		{
			get
			{
				return rewardCoins;
			}
		}

		public string FormattedRewardTime
		{
			get
			{
				TimeSpan time = TimeSpan.FromSeconds((double)Mathf.Clamp((float)rewardTime, 0f, float.MaxValue));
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
				TimeSpan time = TimeSpan.FromSeconds((double)Mathf.Clamp(DoubleRewardTimeRemaining, 0f, float.MaxValue));
				if (time.TotalMinutes > 0.0)
				{
					return TimeFormatter.Format2Minutes(time);
				}
				return TimeFormatter.Format2Seconds(time);
			}
		}

		private void Awake()
		{
			SetAsPersistant();
			if (Singleton<GameConfigurationManager>.Instance.HasData)
			{
				ReadConfiguration();
				Initialize();
			}
			else
			{
				GameConfigurationManager instance = Singleton<GameConfigurationManager>.Instance;
				instance.OnHasData += new Action(delegate ()
				{
					ReadConfiguration();
					Initialize();
				});
			}
		}

		private void ReadConfiguration()
		{
			rewardTime = Singleton<GameConfigurationManager>.Instance.GetValue<int>("double_reward_duration", "seconds");
			cooldownTime = Singleton<GameConfigurationManager>.Instance.GetValue<int>("double_reward_interval", "seconds");
			rewardCoins = Singleton<GameConfigurationManager>.Instance.GetValue<int>("double_reward_coin_reward", "coin_reward");
		}

		private void Initialize()
		{
			RestoreActiveReward();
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
			if (start > 0 && now >= start && now < start + rewardTime)
			{
				doubleRewardEndTime = Time.realtimeSinceStartup + (float)(start + rewardTime - now);
			}
		}

		public bool ClaimReward()
		{
			if (!CanClaimReward)
			{
				return false;
			}
			int now = Singleton<TimeManager>.Instance.CurrentEpochTime;
			GameProgress.SetDoubleRewardStartTime(now);
			GameProgress.StartDoubleRewardCooldown(cooldownTime);
			doubleRewardEndTime = Time.realtimeSinceStartup + (float)rewardTime;
			if (DoubleRewardIcon.Instance != null)
			{
				DoubleRewardIcon.Instance.gameObject.SetActive(true);
			}
			if (OnRewardClaimed != null)
			{
				OnRewardClaimed();
				OnRewardClaimed = null;
			}
			return true;
		}

		public Action OnRewardClaimed;

		private int rewardTime;

		private int cooldownTime;

		private int rewardCoins;

		private float doubleRewardEndTime;
	}
}
