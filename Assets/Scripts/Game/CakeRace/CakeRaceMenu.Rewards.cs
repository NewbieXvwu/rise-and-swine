using System;
using TMPro;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.CakeRace;
using UnityEngine;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Localization;
using RiseAndSwine.Online;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;

namespace RiseAndSwine.CakeRace
{
	public partial class CakeRaceMenu
	{
		// The packed week key is year * 100 + week, and the season dialog is
		// pushed this far back.
		private const int WeekKeyYearScale = 100;
		private const float PopupDepth = 20f;

		// The season settles after the crate-slot popup closes, rechecking this
		// often.
		private const float PopupWaitInterval = 0.1f;

		// The local win tally maps to the old gold, silver and bronze ranks.
		private const int GoldWinThreshold = 15;
		private const int SilverWinThreshold = 7;
		private const int BronzeWinThreshold = 3;
		private const int SilverRank = 10;
		private const int BronzeRank = 50;
		private const int MaxCrateRank = 5;

		// A cup multiplier is a whole percent.
		private const float PercentToFraction = 0.01f;

		private void UpdateCupIcon()
		{
			int cupOffset = -1;
			if (!CakeRaceMenu.IsTutorial)
			{
				cupOffset = CakeRaceMenu.CurrentLeaderboardCup - PlayFabLeaderboard.Leaderboard.CakeRaceCupF;
			}
			for (int i = 0; i < cupIcons.Length; i++)
			{
				cupIcons[i].SetActive(cupOffset == i);
			}
		}

		public static int CupIndexFromPlayerLevel
		{
			get
			{
				int lowestCup = (int)PlayFabLeaderboard.LowestCup();
				int level = Singleton<PlayerProgress>.Instance.Level;
				if (Singleton<PlayerProgress>.IsInstantiated())
				{
					for (int i = (int)PlayFabLeaderboard.HighestCup(); i >= (int)PlayFabLeaderboard.LowestCup(); i--)
					{
						string cupRequirementKey = i.ToString();
						if (Singleton<GameConfigurationManager>.Instance.HasValue("cake_race_cup_requirements", cupRequirementKey) && level >= Singleton<GameConfigurationManager>.Instance.GetValue<int>("cake_race_cup_requirements", cupRequirementKey))
						{
							return i;
						}
					}
				}
				return (int)PlayFabLeaderboard.LowestCup();
			}
		}

		// The tally is recorded under the local calendar week, so a week is complete
		// as soon as the clock leaves it, online or offline. The rewarded week key
		// keeps the payout exactly-once.
		private void SettleCompletedSeason(PlayFabLeaderboard.Leaderboard rewardCup)
		{
			if (isRewardingPlayer || CakeRaceMenu.IsTutorial)
			{
				return;
			}
			int recordedWeek = GameProgress.GetInt(ProgressKeys.CakeRaceWeekWinsWeek, 0, GameProgress.Location.Local, null);
			if (recordedWeek <= 0 || recordedWeek >= CakeRaceMenu.LocalCakeRaceWeek())
			{
				return;
			}
			if (!CakeRaceMenu.IsPackedWeek(recordedWeek))
			{
				// A bare week number from before the key carried its year. Treat it as
				// already paid out instead of guessing which year it meant.
				return;
			}
			if (GameProgress.GetInt(ProgressKeys.CakeRaceRewardedWeek, -1, GameProgress.Location.Local, null) == recordedWeek)
			{
				return;
			}
			// The week fetch re-ranks the cup before the reward can be shown, and the
			// full-crate-slots popup can defer the payout to a later session. Keep the
			// cup the week was played in until it is paid.
			int pendingCup = GameProgress.GetInt(ProgressKeys.CakeRaceRewardCup, -1, GameProgress.Location.Local, null);
			if (pendingCup >= 0)
			{
				rewardCup = (PlayFabLeaderboard.Leaderboard)pendingCup;
			}
			else
			{
				GameProgress.SetInt(ProgressKeys.CakeRaceRewardCup, (int)rewardCup, GameProgress.Location.Local);
			}
			rewardSeasonWeek = recordedWeek;
			if (!GameProgress.HasKey(ProgressKeys.CakeRaceCurrentCup, GameProgress.Location.Local, null))
			{
				// A first season has no cup saved yet. Pin the default cup so the
				// reward tiers and the cup animation have one, then pay the week out
				// like any other.
				GameProgress.SetInt(ProgressKeys.CakeRaceCurrentCup, (int)PlayFabLeaderboard.LowestCup(), GameProgress.Location.Local);
				GameProgress.SetBool(ProgressKeys.CakeRaceShowCupAnimation, true, GameProgress.Location.Local);
			}
			RewardCupPlayer(rewardCup);
		}

		private void RewardCupPlayer(PlayFabLeaderboard.Leaderboard currentLeaderboard)
		{
			rewardPendingCup = currentLeaderboard;
			isRewardingPlayer = true;
			RewardLocalSeasonWins();
		}

		private void RewardLocalSeasonWins()
		{
			if (!CanHandleServerResponse())
			{
				return;
			}
			if (lootCrateSlots.IsPopUpOpen())
			{
				StartCoroutine(WaitPopUpAndRewardLocalWins());
				return;
			}
			int wins = CakeRaceMenu.GetLocalSeasonWins(rewardSeasonWeek);
			int rank = CakeRaceMenu.GetLocalWinRank(wins);
			if (rank <= 0)
			{
				if (rewardSeasonWeek > 0)
				{
					GameProgress.SetInt(ProgressKeys.CakeRaceRewardedWeek, rewardSeasonWeek, GameProgress.Location.Local);
					GameProgress.DeleteKey(ProgressKeys.CakeRaceRewardCup, GameProgress.Location.Local);
				}
				isRewardingPlayer = false;
				TryToShowCupEndAnimation(false);
				TryToUnlockCakeRaceLockScreen();
				return;
			}
			CakeRaceMenu.UpdateSeasonStats(rank);
			int currentCupIndex = (int)rewardPendingCup;
			int seasonSnoutCoinReward = CakeRaceMenu.GetSeasonSnoutCoinReward(currentCupIndex, rank);
			if (seasonSnoutCoinReward > 0)
			{
				GameProgress.AddSnoutCoins(seasonSnoutCoinReward);
				int coinsWon = GameProgress.GetInt(ProgressKeys.CakeRaceCoinsWon, 0, GameProgress.Location.Local, null);
				GameProgress.SetInt(ProgressKeys.CakeRaceCoinsWon, coinsWon + seasonSnoutCoinReward, GameProgress.Location.Local);
			}
			LootCrateType crateType = CakeRaceMenu.GetSeasonCrateReward(currentCupIndex, rank);
			if (crateType != LootCrateType.None)
			{
				// Grant the chest with the coins. It used to be created only in the
				// popup's close callback, so quitting on the dialog lost it while the
				// settled week was already stored. The opener below consumes it.
				GameProgress.AddLootcrate(crateType, 1);
			}
			if (rewardSeasonWeek > 0)
			{
				// Mark the season only once everything is granted, so a late duplicate
				// week response cannot reward it twice and a quit cannot lose it.
				GameProgress.SetInt(ProgressKeys.CakeRaceRewardedWeek, rewardSeasonWeek, GameProgress.Location.Local);
				GameProgress.DeleteKey(ProgressKeys.CakeRaceRewardCup, GameProgress.Location.Local);
			}
			GameObject go = Instantiate<GameObject>(seasonEndDialogPopup, Vector3.zero, Quaternion.identity);
			go.transform.position += Vector3.back * PopupDepth;
			seasonEndDialog = go.GetComponent<LeaderboardSeasonEndDialog>();
			seasonEndDialog.SetSeason(rewardSeasonWeek % WeekKeyYearScale);
			seasonEndDialog.onClose += delegate ()
			{
				Destroy(go);
			};
			if (crateType != LootCrateType.None)
			{
				seasonEndDialog.onClose += delegate ()
				{
					LootCrate.SpawnLootCrateOpeningDialog(crateType, 1, WPFMonoBehaviour.s_hudCamera, new Dialog.OnClose(OnDialogClosed), new LootCrate.AnalyticData(string.Format("{0}_reward", (PlayFabLeaderboard.Leaderboard)currentCupIndex), "0", LootCrate.AdWatched.NotApplicaple));
				};
			}
			else
			{
				seasonEndDialog.onClose += OnDialogClosed;
			}
			seasonEndDialog.SetCrateRankAndReward(crateType, rank, seasonSnoutCoinReward);
			isRewardingPlayer = false;
		}

		private IEnumerator WaitPopUpAndRewardLocalWins()
		{
			WaitForSeconds waitInterval = new WaitForSeconds(PopupWaitInterval);
			while (lootCrateSlots.IsPopUpOpen())
			{
				yield return waitInterval;
			}
			RewardLocalSeasonWins();
			yield break;
		}

		private void TryToShowCupEndAnimation(bool forceShow = false)
		{
			if (forceShow || GameProgress.GetBool(ProgressKeys.CakeRaceShowCupAnimation, false, GameProgress.Location.Local, null))
			{
				GameProgress.SetBool(ProgressKeys.CakeRaceShowCupAnimation, false, GameProgress.Location.Local);
				OpenLeaderboardDialog();
				leaderboardDialog.ShowCupAnimation(GameProgress.GetInt(ProgressKeys.CakeRaceCurrentCup, (int)PlayFabLeaderboard.LowestCup(), GameProgress.Location.Local, null));
			}
		}

		// The leaderboard is read-only in this fork, so a local win tally replaces
		// the server rank for the season reward tiers. The week comes from the local
		// clock so the tally is the same online and offline, and it resets only once
		// that week has been settled.
		public static void RecordLocalWin(int week)
		{
			if (week <= 0)
			{
				return;
			}
			int recordedWeek = GameProgress.GetInt(ProgressKeys.CakeRaceWeekWinsWeek, 0, GameProgress.Location.Local, null);
			if (recordedWeek > 0 && week < recordedWeek)
			{
				// A race that started in an older week than the tally is a stale
				// result; it must not roll the tally back.
				UnityEngine.Debug.LogWarning("[CakeRaceMenu] Week " + week + " ended after the tally moved to " + recordedWeek + "; not counting this win.");
				return;
			}
			if (recordedWeek != week)
			{
				int rewardedWeek = GameProgress.GetInt(ProgressKeys.CakeRaceRewardedWeek, -1, GameProgress.Location.Local, null);
				if (!CakeRaceMenu.IsTutorial && CakeRaceMenu.IsPackedWeek(recordedWeek) && recordedWeek < week && recordedWeek != rewardedWeek)
				{
					// The finished week still has to be paid out. The menu settles it
					// before the next race can start, so do not replace its tally.
					UnityEngine.Debug.LogWarning("[CakeRaceMenu] Week " + recordedWeek + " awaits its season reward; not counting this win.");
					return;
				}
				GameProgress.SetInt(ProgressKeys.CakeRaceWeekWinsWeek, week, GameProgress.Location.Local);
				GameProgress.SetInt(ProgressKeys.CakeRaceWeekWins, 0, GameProgress.Location.Local);
			}
			int wins = GameProgress.GetInt(ProgressKeys.CakeRaceWeekWins, 0, GameProgress.Location.Local, null);
			GameProgress.SetInt(ProgressKeys.CakeRaceWeekWins, wins + 1, GameProgress.Location.Local);
		}

		public static int GetLocalSeasonWins(int week)
		{
			if (week <= 0)
			{
				return 0;
			}
			if (GameProgress.GetInt(ProgressKeys.CakeRaceWeekWinsWeek, 0, GameProgress.Location.Local, null) != week)
			{
				return 0;
			}
			return GameProgress.GetInt(ProgressKeys.CakeRaceWeekWins, 0, GameProgress.Location.Local, null);
		}

		// Keep the trophy case and best rank in the leaderboard dialog meaningful:
		// the three reward tiers correspond to the old gold, silver and bronze
		// ranks. A higher tier never replaces a better best rank.
		private static void UpdateSeasonStats(int rank)
		{
			if (rank == 1)
			{
				CakeRaceMenu.AddTrophy(ProgressKeys.CakeRaceGoldTrophiesWon);
			}
			else if (rank == SilverRank)
			{
				CakeRaceMenu.AddTrophy(ProgressKeys.CakeRaceSilverTrophiesWon);
			}
			else if (rank == BronzeRank)
			{
				CakeRaceMenu.AddTrophy(ProgressKeys.CakeRaceBronzeTrophiesWon);
			}
			int highestRank = GameProgress.GetInt(ProgressKeys.CakeRaceHighestRank, 0, GameProgress.Location.Local, null);
			if (highestRank <= 0 || rank < highestRank)
			{
				GameProgress.SetInt(ProgressKeys.CakeRaceHighestRank, rank, GameProgress.Location.Local);
			}
		}

		private static void AddTrophy([SaveKey] string trophyKey)
		{
			int trophies = GameProgress.GetInt(trophyKey, 0, GameProgress.Location.Local, null);
			GameProgress.SetInt(trophyKey, trophies + 1, GameProgress.Location.Local);
		}

		// Local wins replace the server rank for the season reward tiers.
		public static int GetLocalWinRank(int wins)
		{
			if (wins >= GoldWinThreshold)
			{
				return 1;
			}
			if (wins >= SilverWinThreshold)
			{
				return SilverRank;
			}
			if (wins >= BronzeWinThreshold)
			{
				return BronzeRank;
			}
			return 0;
		}

		public static int GetSeasonSnoutCoinReward(int cupIndex, int rank)
		{
			if (rank <= 0)
			{
				return 0;
			}
			int cupMultiplierPercent = 0;
			if (Singleton<GameConfigurationManager>.Instance.HasValue("cake_race_cup_reward_multipliers", cupIndex.ToString()))
			{
				cupMultiplierPercent = Singleton<GameConfigurationManager>.Instance.GetValue<int>("cake_race_cup_reward_multipliers", cupIndex.ToString());
			}
			ConfigData snoutRewardsConfig = Singleton<GameConfigurationManager>.Instance.GetConfig("cake_race_cup_snout_rewards");
			int coinReward = 0;
			if (snoutRewardsConfig != null && snoutRewardsConfig.Keys != null && snoutRewardsConfig.Keys.Length > 0)
			{
				int rewardKeyIndex = -1;
				int smallestRankLimit = int.MaxValue;
				for (int i = 0; i < snoutRewardsConfig.Keys.Length; i++)
				{
					int rankLimit;
					if (int.TryParse(snoutRewardsConfig.Keys[i], out rankLimit) && rankLimit > 0 && rankLimit < smallestRankLimit && rank <= rankLimit)
					{
						smallestRankLimit = rankLimit;
						rewardKeyIndex = i;
					}
				}
				if (rewardKeyIndex >= 0 && rewardKeyIndex < snoutRewardsConfig.Values.Length && int.TryParse(snoutRewardsConfig.Values[rewardKeyIndex], out coinReward))
				{
					coinReward += Mathf.RoundToInt((float)coinReward * (PercentToFraction * (float)cupMultiplierPercent));
				}
				else
				{
					coinReward = 0;
				}
			}
			return coinReward;
		}

		public static LootCrateType GetSeasonCrateReward(int cupIndex, int rank)
		{
			LootCrateType crateType = LootCrateType.None;
			if (rank > 0 && rank <= MaxCrateRank && Singleton<GameConfigurationManager>.Instance.HasValue("cake_race_cup_crate_rewards", cupIndex.ToString()))
			{
				crateType = (LootCrateType)Singleton<GameConfigurationManager>.Instance.GetValue<int>("cake_race_cup_crate_rewards", cupIndex.ToString());
			}
			return crateType;
		}

		public static PlayFabLeaderboard.Leaderboard CurrentLeaderboardCup => (PlayFabLeaderboard.Leaderboard)GameProgress.GetInt(ProgressKeys.CakeRaceCurrentCup, (int)PlayFabLeaderboard.LowestCup(), GameProgress.Location.Local, null);
	}
}
