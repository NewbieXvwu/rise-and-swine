using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Online;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class RewardSystem : Singleton<RewardSystem>
	{
		// The daily reward runs for thirty days, and the cheat cycles four
		// timer modes.
		private const int RewardDays = 30;
		private const int TimerModeCount = 4;

		public List<DailyRewardBundle> Rewards
		{
			get
			{
				return rewards;
			}
		}

		public bool HasTime
		{
			get
			{
				return false;
			}
		}

		public static int AmountOfDays
		{
			get
			{
				return RewardDays;
			}
		}

		public static int CurrentLevel
		{
			get
			{
				return CurrentRewardStatus.Level;
			}
		}

		public static int PendingRewardLevel
		{
			get
			{
				return CurrentRewardStatus.PendingRewardLevel;
			}
		}

		public static bool FreezeResetTime
		{
			get
			{
				return mFreezeResetTime;
			}
			set
			{
				mFreezeResetTime = value;
			}
		}

		private void Awake()
		{
			if (!Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				Destroy(gameObject);
				return;
			}
			SetAsPersistant();
			CurrentRewardStatus = LoadSavedData();
			HandleServerTime();
		}

		private void OnDestroy()
		{
			if (mLoginListener)
			{
				HatchManager.onLoginSuccess -= new Action(HandleServerTime);
			}
		}

		public void HandleServerTime()
		{
			if (HatchManager.IsLoggedIn)
			{
				CurrentRewardStatus = LoadSavedData();
			}
			else if (!mLoginListener)
			{
				mLoginListener = true;
				HatchManager.onLoginSuccess += new Action(HandleServerTime);
			}
		}

		public static int RandomSeed(int level)
		{
			return CurrentRewardStatus.RandomSeed + level;
		}

		public static RewardIcon.State GetRewardStateForDay(int dayIndex)
		{
			int level = CurrentRewardStatus.Level;
			RewardIcon.State result;
			if (dayIndex == level && Singleton<RewardSystem>.Instance.SecondsToNextReward() <= 0)
			{
				result = RewardIcon.State.ClaimNow;
			}
			else if (dayIndex < level)
			{
				result = RewardIcon.State.Claimed;
			}
			else
			{
				result = RewardIcon.State.NotAvailable;
			}
			return result;
		}

		public void ResetData()
		{
			SaveData(new RewardDataHolder
			{
				RewardTime = -1,
				Level = 0,
				TimerMode = ((!Singleton<BuildCustomizationLoader>.Instance.CheatsEnabled) ? 0 : CurrentRewardStatus.TimerMode),
				RandomSeed = UnityEngine.Random.Range(0, int.MaxValue),
				ServerTime = -1,
				ResetTime = -1,
				ServerTimeUpdated = -1,
				PendingRewardLevel = -1
			});
		}

		public int GetTimerMode()
		{
			return CurrentRewardStatus.TimerMode;
		}

		public void ChangeTimerMode()
		{
			if (Singleton<BuildCustomizationLoader>.Instance.CheatsEnabled)
			{
				if (CurrentRewardStatus.TimerMode < TimerModeCount)
				{
					CurrentRewardStatus.TimerMode = CurrentRewardStatus.TimerMode + 1;
				}
				else
				{
					CurrentRewardStatus.TimerMode = 0;
				}
			}
			else
			{
				CurrentRewardStatus.TimerMode = 0;
			}
			GameProgress.SetInt(ProgressKeys.AmazonTimerMode, CurrentRewardStatus.TimerMode, GameProgress.Location.Local);
			CurrentRewardStatus = LoadSavedData();
		}

		public void OpenDialog()
		{
			if (rewardDialog != null)
			{
				rewardDialog.Open();
			}
		}

		public void SetDialogView(RewardDialog dialog)
		{
			rewardDialog = dialog;
			HandleServerTime();
		}

		private RewardDataHolder LoadSavedData()
		{
			return new RewardDataHolder
			{
				Level = GetSavedRewardLevel(),
				RewardTime = GetSavedRewardTime(),
				ResetTime = GetSavedResetTime(),
				TimerMode = GetSavedTimerMode(),
				RandomSeed = GetSavedRandomSeed(),
				PendingRewardLevel = GetSavedPendingRewardLevel()
			};
		}

		private int GetSavedTimerMode()
		{
			return GameProgress.GetInt(ProgressKeys.AmazonTimerMode, 0, GameProgress.Location.Local, null);
		}

		private int GetSavedRewardLevel()
		{
			return GameProgress.GetInt(ProgressKeys.AmazonRewardLevel, 0, GameProgress.Location.Local, null);
		}

		private int GetSavedRewardTime()
		{
			return GameProgress.GetInt(ProgressKeys.AmazonRewardTime, 0, GameProgress.Location.Local, null);
		}

		private int GetSavedResetTime()
		{
			return GameProgress.GetInt(ProgressKeys.AmazonResetTime, 0, GameProgress.Location.Local, null);
		}

		private int GetSavedRandomSeed()
		{
			return GameProgress.GetInt(ProgressKeys.AmazonRandomRewardSeed, UnityEngine.Random.Range(0, int.MaxValue), GameProgress.Location.Local, null);
		}

		private int GetSavedPendingRewardLevel()
		{
			return GameProgress.GetInt(ProgressKeys.AmazonPendingRewardLevel, 0, GameProgress.Location.Local, null);
		}

		public bool IsRewardReady()
		{
			return SecondsToNextReward() <= 0 || PendingRewardLevel >= 0;
		}

		public int SecondsToNextReward()
		{
			int secondsAtServerTime = SecondsToTriggerTime(CurrentRewardStatus.ServerTime, CurrentRewardStatus.RewardTime);
			return secondsAtServerTime - (Mathf.RoundToInt(Time.realtimeSinceStartup) - CurrentRewardStatus.ServerTimeUpdated);
		}

		public int SecondsToNextReset()
		{
			int secondsAtServerTime = SecondsToTriggerTime(CurrentRewardStatus.ServerTime, CurrentRewardStatus.ResetTime);
			return secondsAtServerTime - (Mathf.RoundToInt(Time.realtimeSinceStartup) - CurrentRewardStatus.ServerTimeUpdated);
		}

		private int CurrentTime()
		{
			return CurrentRewardStatus.ServerTime + (Mathf.RoundToInt(Time.realtimeSinceStartup) - CurrentRewardStatus.ServerTimeUpdated);
		}

		private int SecondsToTriggerTime(int currentTime, int triggerTime)
		{
			return triggerTime - currentTime;
		}

		private void SaveData(RewardDataHolder data)
		{
			GameProgress.SetInt(ProgressKeys.AmazonPendingRewardLevel, data.PendingRewardLevel, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.AmazonRandomRewardSeed, data.RandomSeed, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.AmazonRewardTime, data.RewardTime, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.AmazonResetTime, data.ResetTime, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.AmazonRewardLevel, data.Level, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.AmazonTimerMode, data.TimerMode, GameProgress.Location.Local);
		}

		private void GiveReward(DailyRewardBundle rewardBundle)
		{
			if (rewardBundle == null)
			{
				return;
			}
			List<DailyReward> list = rewardBundle.GetRewards(CurrentRewardStatus.PendingRewardLevel);
			if (list == null)
			{
				return;
			}
			for (int i = 0; i < list.Count; i++)
			{
				DailyReward dailyReward = list[i];
				string customTypeOfGain = "Odyssey daily reward";
				switch (dailyReward.Prize)
				{
					case PrizeType.SuperGlue:
						GameProgress.AddSuperGlue(dailyReward.PrizeCount);
						break;
					case PrizeType.SuperMagnet:
						GameProgress.AddSuperMagnet(dailyReward.PrizeCount);
						break;
					case PrizeType.TurboCharge:
						GameProgress.AddTurboCharge(dailyReward.PrizeCount);
						break;
					case PrizeType.SuperMechanic:
						GameProgress.AddBluePrints(dailyReward.PrizeCount);
						break;
					case PrizeType.NightVision:
						GameProgress.AddNightVision(dailyReward.PrizeCount);
						break;
				}
			}
		}

		public void ClaimReward()
		{
			int currentTime = CurrentTime();
			if (!mFreezeResetTime && ResetTimePassed(currentTime, CurrentRewardStatus.ResetTime))
			{
				return;
			}
			if (EligibleForReward(currentTime, CurrentRewardStatus.RewardTime))
			{
				CurrentRewardStatus.PendingRewardLevel = CurrentRewardStatus.Level;
			}
			else if (CurrentRewardStatus.PendingRewardLevel < 0)
			{
				return;
			}
			DailyRewardBundle rewardBundle = rewards[CurrentRewardStatus.PendingRewardLevel];
			GiveReward(rewardBundle);
			CurrentRewardStatus.PendingRewardLevel = -1;
			CurrentRewardStatus.Level = CurrentRewardStatus.Level + 1;
		}

		private bool ResetTimePassed(int currentTime, int resetTime)
		{
			return !mFreezeResetTime && resetTime > 0 && currentTime > resetTime;
		}

		private bool EligibleForReward(int currentTime, int rewardTime)
		{
			return false;
		}

		[SerializeField]
		private List<DailyRewardBundle> rewards;

		public RewardDialog rewardDialog;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			mFreezeResetTime = false;
			CurrentRewardStatus = default;
		}

		private static bool mFreezeResetTime;

		private bool mLoginListener;

		private static RewardDataHolder CurrentRewardStatus;
	}
}
