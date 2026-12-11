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
		// A season has seven tracks; after two full rotations the weekly track
		// is picked at random instead of following the win count.
		private const int TracksPerSeason = 7;
		private const int RandomTrackWinThreshold = 2 * TracksPerSeason;
		private const int DaysPerWeek = 7;

		// The days-left label wraps at this many characters per row.
		private const int DaysLeftWrapLength = 5;

		// Week keys written before the year was packed into them hold a bare
		// week number; a packed key is at least 1000 * 100.
		private const int PackedWeekMinimum = 100000;

		private void InitSeasonTracks()
		{
			CakeRaceMenu.CurrentSeasonIndex = 0;
			CakeRaceMenu.AllSeasonTracks = new Dictionary<int, List<string>>();
			if (Singleton<GameConfigurationManager>.Instance.HasConfig("weekly_cake_race_tracks"))
			{
				ConfigData weeklyTracksConfig = Singleton<GameConfigurationManager>.Instance.GetConfig("weekly_cake_race_tracks");
				for (int i = 0; i < weeklyTracksConfig.Count; i++)
				{
					string key = i.ToString();
					if (weeklyTracksConfig.HasKey(key))
					{
						string[] trackIdentifiers = weeklyTracksConfig[key].Split(new char[]
						{
							','
						});
						List<string> tracks = new List<string>(trackIdentifiers);
						CakeRaceMenu.AllSeasonTracks.Add(i, tracks);
					}
				}
			}
		}

		private void UpdateWeeklyTracks()
		{
			if (fetchingWeeklyTrackData)
			{
				return;
			}
			fetchingWeeklyTrackData = true;
			Singleton<PlayFabManager>.Instance.MatchMaking.GetCakeRaceWeek(new Action<string, string>(OnCakeRaceWeekFetched));
		}

		// The offline rotation follows the local week, so a new week brings a new set
		// of tracks and last week's records no longer belong on them.
		private void ClearPersonalBestsForWeek()
		{
			int week = CakeRaceMenu.LocalCakeRaceWeek();
			if (GameProgress.GetInt(ProgressKeys.CakeRacePersonalBestWeek, 0, GameProgress.Location.Local, null) == week)
			{
				return;
			}
			GameProgress.SetInt(ProgressKeys.CakeRacePersonalBestWeek, week, GameProgress.Location.Local);
			CakeRaceMode.ClearPersonalBestData();
		}

		// The online code divides the week by the current season's list length
		// (seven tracks), not by the number of season entries in the config.
		// Mirror that exactly so a week picks the same seven tracks online and
		// offline.
		private static int GetSeasonIndexForWeek(int weekNumber)
		{
			if (weekNumber <= 0 || CakeRaceMenu.AllSeasonTracks == null)
			{
				return -1;
			}
			string[] tracks = CakeRaceMenu.WeeklyTrackIdentifiers;
			if (tracks == null || tracks.Length == 0)
			{
				return -1;
			}
			int weekOffset = 0;
			if (Singleton<GameConfigurationManager>.Instance.HasValue("cake_race", "week_offset"))
			{
				weekOffset = Singleton<GameConfigurationManager>.Instance.GetValue<int>("cake_race", "week_offset");
			}
			int seasonIndex = Mathf.Clamp(weekNumber + weekOffset, 0, int.MaxValue) % tracks.Length;
			if (!CakeRaceMenu.AllSeasonTracks.ContainsKey(seasonIndex))
			{
				seasonIndex = 0;
			}
			return CakeRaceMenu.AllSeasonTracks.ContainsKey(seasonIndex) ? seasonIndex : -1;
		}

		private bool ApplyWeek(int weekNumber)
		{
			int seasonIndex = CakeRaceMenu.GetSeasonIndexForWeek(weekNumber);
			if (seasonIndex < 0)
			{
				return false;
			}
			CakeRaceMenu.CurrentSeasonIndex = seasonIndex;
			return HasWeeklyData();
		}

		private void OnCakeRaceWeekFetched(string week, string daysLeft)
		{
			if (!CanHandleServerResponse())
			{
				return;
			}
			fetchingWeeklyTrackData = false;

			int weekNumber;
			if (!int.TryParse(week, out weekNumber) || weekNumber <= 0)
			{
				// The cloud script failed even though network and login may be
				// fine. Play the saved or locally derived week with a generated
				// opponent instead of locking the menu.
				StartOfflineRaceMenu();
				return;
			}

			// A valid response ends any offline fallback before previousWeek is
			// read: the derived offline week must not look like a season change
			// and must not trigger a season reward.
			OfflineCakeRace.LeaveOfflineMode();
			int previousWeek = CakeRaceMenu.CurrentCakeRaceWeek();
			GameProgress.SetInt(ProgressKeys.CakeRaceCurrentWeek, weekNumber, GameProgress.Location.Local);
			int currentCup = GameProgress.GetInt(ProgressKeys.CakeRaceCurrentCup, (int)PlayFabLeaderboard.LowestCup(), GameProgress.Location.Local, null);
			// Last season is paid out in the cup it was played in, so read it before
			// the level-based re-rank below can overwrite the key.
			PlayFabLeaderboard.Leaderboard rewardCup = CakeRaceMenu.GetCurrentLeaderboardCup();
			bool seasonChanged = previousWeek > 0 && previousWeek != weekNumber;
			if (seasonChanged && !CakeRaceMenu.IsTutorial)
			{
				Singleton<CakeRaceKingsFavorite>.Instance.ClearCurrentFavorite();
				CakeRaceMode.ClearPersonalBestData();
				int cupIndexFromPlayerLevel = CakeRaceMenu.GetCupIndexFromPlayerLevel();
				if (currentCup != cupIndexFromPlayerLevel)
				{
					currentCup = cupIndexFromPlayerLevel;
					GameProgress.SetInt(ProgressKeys.CakeRaceCurrentCup, currentCup, GameProgress.Location.Local);
					GameProgress.SetBool(ProgressKeys.CakeRaceShowCupAnimation, true, GameProgress.Location.Local);
				}
			}
			// The records now belong to this local week even when the server week did
			// not change, so the offline path does not clear them on the same week.
			GameProgress.SetInt(ProgressKeys.CakeRacePersonalBestWeek, CakeRaceMenu.LocalCakeRaceWeek(), GameProgress.Location.Local);
			SettleCompletedSeason(rewardCup);
			UnityEngine.Debug.LogWarning("[CakeRaceMenu] current cup is " + ((PlayFabLeaderboard.Leaderboard)currentCup).ToString());
			ShowNotice(OnlineNotice.LocaleKey);
			if (!ApplyWeek(weekNumber))
			{
				SetLockScreen(true, offlineErrorKey, false);
				SetInfoLabel("Error fetching tracks");
				return;
			}
			SetInfoLabel("Ready to go");
			UpdateDaysLeft();
			if (!isRewardingPlayer)
			{
				TryToUnlockCakeRaceLockScreen();
			}
		}

		private bool HasWeeklyData()
		{
			return CakeRaceMenu.WeeklyTrackIdentifiers != null && CakeRaceMenu.WeeklyTrackIdentifiers.Length >= TracksPerSeason;
		}

		public static bool IsWeeklyTrack(int index, string uniqueIdentifier, bool ignoreTutorial = false)
		{
			return CakeRaceMenu.GetTrackIndex(uniqueIdentifier, ignoreTutorial) == index;
		}

		private int GetWeeklyTrackIndex()
		{
			return currentWeeklyTrackIndex;
		}

		private int GenerateNewWeeklyTrackIndex()
		{
			if (CakeRaceMenu.WinCount >= RandomTrackWinThreshold)
			{
				currentWeeklyTrackIndex = UnityEngine.Random.Range(0, TracksPerSeason);
			}
			else
			{
				currentWeeklyTrackIndex = CakeRaceMenu.WinCount % TracksPerSeason;
			}
			return currentWeeklyTrackIndex;
		}

		private void UpdateDaysLeft()
		{
			string daysLeft = string.Format("{0}", SeasonDaysLeft());
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(daysLeftLabelKey, null);
			TextMeshHelper.UpdateTextMeshes(daysLeftLabel, string.Format(localeParameters.translation, daysLeft), false);
			TextMeshHelper.Wrap(daysLeftLabel, DaysLeftWrapLength);
		}

		private int SeasonDaysLeft()
		{
			return (0 - Singleton<TimeManager>.Instance.ServerTime.DayOfWeek + DaysPerWeek) % DaysPerWeek;
		}

		public static int GetTrackIndex(string uniqueIdentifier, bool ignoreTutorial = false)
		{
			string[] trackIdentifiers = CakeRaceMenu.WeeklyTrackIdentifiers;
			if (ignoreTutorial)
			{
				if (CakeRaceMenu.AllSeasonTracks == null || !CakeRaceMenu.AllSeasonTracks.ContainsKey(CakeRaceMenu.CurrentSeasonIndex))
				{
					return -1;
				}
				trackIdentifiers = CakeRaceMenu.AllSeasonTracks[CakeRaceMenu.CurrentSeasonIndex].ToArray();
			}
			if (trackIdentifiers != null && trackIdentifiers.Length > 0)
			{
				for (int i = 0; i < trackIdentifiers.Length; i++)
				{
					if (trackIdentifiers[i] != null && trackIdentifiers[i].Equals(uniqueIdentifier))
					{
						return i;
					}
				}
			}
			return -1;
		}

		// The week the local calendar is in, as year * 100 + week so the season keys
		// stay ordered across the ISO year boundary. Season wins and settlements use
		// it so an offline season completes like an online one.
		public static int LocalCakeRaceWeek()
		{
			return OfflineCakeRace.LocalWeekKey();
		}

		// Keys written before the week carried its year hold a bare week number.
		// Those saves never shipped beyond the maintainer, so they are treated as
		// already settled rather than mapped to a guessed year.
		public static bool IsPackedWeek(int value)
		{
			return value >= PackedWeekMinimum;
		}

		public static int CurrentCakeRaceWeek()
		{
			if (OfflineCakeRace.CurrentWeek > 0)
			{
				return OfflineCakeRace.CurrentWeek;
			}
			return GameProgress.GetInt(ProgressKeys.CakeRaceCurrentWeek, 0, GameProgress.Location.Local, null);
		}
	}
}
