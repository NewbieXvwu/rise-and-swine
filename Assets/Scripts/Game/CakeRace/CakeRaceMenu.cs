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
	public class CakeRaceMenu : WPFMonoBehaviour
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			CakeRaceMenu.CurrentSeasonIndex = 0;
			CakeRaceMenu.FindNewPlayer = false;
			CakeRaceMenu.UseDefaultReplay = false;
			CakeRaceMenu.IsCakeRaceMenuOpen = false;
			CakeRaceMenu.AllSeasonTracks = null;
			CakeRaceMenu.WinCount = -1;
		}

		private static int CurrentSeasonIndex { get; set; }

		public static bool FindNewPlayer { get; set; }

		public static bool UseDefaultReplay { get; set; }

		public static bool IsCakeRaceMenuOpen { get; private set; }

		internal bool IsLoading => lockScreenLoading.activeInHierarchy;

		internal bool IsLocked => lockScreen.activeInHierarchy;

		internal bool HasLockScreen => lockScreen != null && lockScreenLoading != null;

		internal bool HasInitializedLock { get; private set; }

		internal LeaderboardSeasonEndDialog ActiveSeasonEndDialog =>
			seasonEndDialog != null && seasonEndDialog.gameObject.activeInHierarchy ? seasonEndDialog : null;

		internal bool HasPendingSeasonReward => isRewardingPlayer || ActiveSeasonEndDialog != null;

		// The button whose action OnEnable takes away during the tutorial.
		internal GameObject LeaderboardButton => leaderboardButton;

		public static bool CakeRaceDisabled
		{
			get
			{
				return Singleton<GameConfigurationManager>.IsInstantiated() && Singleton<GameConfigurationManager>.Instance.GetValue<bool>("cake_race", "cake_race_disabled");
			}
		}

		public static bool IsTutorial
		{
			get
			{
				return GameProgress.GetInt("cake_race_total_wins", 0, GameProgress.Location.Local, null) < 3;
			}
		}

		public static string[] WeeklyTrackIdentifiers
		{
			get
			{
				int currentSeasonIndex = CakeRaceMenu.CurrentSeasonIndex;
				if (CakeRaceMenu.AllSeasonTracks != null && CakeRaceMenu.AllSeasonTracks.ContainsKey(currentSeasonIndex))
				{
					return CakeRaceMenu.AllSeasonTracks[currentSeasonIndex].ToArray();
				}
				return null;
			}
		}

		public static Dictionary<int, List<string>> AllSeasonTracks { get; private set; }

		private void Awake()
		{
			CakeRaceMenu.IsCakeRaceMenuOpen = true;
			EventManager.Connect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
			rewardPendingCup = PlayFabLeaderboard.LowestCup();
			Transform homeButtonTransform = base.transform.Find("HomeButton");
			if (homeButtonTransform != null)
			{
				backButton = homeButtonTransform.gameObject;
			}
		}

		private void OnDestroy()
		{
			closed = true;
			CakeRaceMenu.IsCakeRaceMenuOpen = false;
			HatchManager.onLoginSuccess -= OnLoginFinished;
			HatchManager.onLoginFailed -= OnLoginFinished;
			EventManager.Disconnect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
		}

		private void OnEnable()
		{
			HasInitializedLock = false;
			closed = false;
			// A menu that is opened again must not inherit the previous attempt's
			// derived week; CheckAccess will enter offline mode again if needed.
			OfflineCakeRace.LeaveOfflineMode();
			TextMeshHelper.UpdateTextMeshes(daysLeftLabel, string.Empty, false);
			TextMeshHelper.UpdateTextMeshes(winsLabel, string.Empty, false);
			WPFMonoBehaviour.mainCamera.backgroundColor = skyColor;
			KeyListener.keyReleased += HandleKeyReleased;
			// The season list must exist before CheckAccess: its callback can run
			// synchronously from the cached network result and the offline path
			// needs the track table immediately.
			InitSeasonTracks();
			ShowNotice(OnlineNotice.LocaleKey);
			if (!CakeRaceMenu.CakeRaceDisabled)
			{
				SetLockScreen(true, string.Empty, true);
				Singleton<NetworkManager>.Instance.CheckAccess(delegate (bool online)
				{
					if (closed)
					{
						return;
					}
					if (!online || HatchManager.HasLoginError)
					{
						StartOfflineRaceMenu();
						return;
					}
					if (!HatchManager.IsLoggedIn)
					{
						// The network is up but the PlayFab login is still in
						// flight. Loading the season now would fall back to week 0
						// or leave the loading lock stuck, so wait for the result.
						HatchManager.onLoginSuccess -= OnLoginFinished;
						HatchManager.onLoginSuccess += OnLoginFinished;
						HatchManager.onLoginFailed -= OnLoginFinished;
						HatchManager.onLoginFailed += OnLoginFinished;
						return;
					}
					OfflineCakeRace.LeaveOfflineMode();
					InitRaceMenu();
				});
			}
			else
			{
				SetLockScreen(true, cakeRaceDisabledErrorKey, false);
			}
			if (!GameProgress.GetBool("CakeRaceUnlockShown", false, GameProgress.Location.Local, null))
			{
				GameProgress.SetBool("CakeRaceUnlockShown", true, GameProgress.Location.Local);
			}
			bool infoVisible = false;
			if (infoLabel != null)
			{
				for (int i = 0; i < infoLabel.Length; i++)
				{
					if (infoLabel[i] != null)
					{
						infoLabel[i].gameObject.SetActive(infoVisible);
					}
				}
			}
			if (leaderboardButton != null)
			{
				Transform lockIcon = leaderboardButton.transform.Find("Lock");
				if (CakeRaceMenu.IsTutorial)
				{
					lockIcon.gameObject.SetActive(true);
					// The locked leaderboard only shakes: the button loses its
					// action, as MethodCaller.Reset emptied its MethodCaller.
					leaderboardButton.GetComponent<Button>().SetAction(null);
					leaderboardButton.AddComponent<ButtonAnimation>().ActivateAnimationName = "ButtonShake";
				}
				else
				{
					lockIcon.gameObject.SetActive(false);
				}
				bool leaderboardOpened = GameProgress.GetBool("leaderboard_opened", false, GameProgress.Location.Local, null);
				Transform newContentTag = leaderboardButton.transform.Find("NewContentTag");
				newContentTag.gameObject.SetActive(!CakeRaceMenu.IsTutorial && !leaderboardOpened);
			}
			UpdateCupIcon();
		}

		private void OnPlayerChanged(PlayerChangedEvent data)
		{
			if (Singleton<PlayerProgress>.IsInstantiated())
			{
				if (Singleton<PlayerProgress>.Instance.Level < PlayerLevelRequirement.GetRequiredLevel("cake_race"))
				{
					Singleton<GameManager>.Instance.LoadMainMenu(false);
				}
				else
				{
					Singleton<GameManager>.Instance.LoadCakeRaceMenu(false);
				}
			}
			else
			{
				Singleton<GameManager>.Instance.LoadMainMenu(false);
			}
		}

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

		private void InitRaceMenu()
		{
			if (CakeRaceMenu.FindNewPlayer && !lootCrateSlots.IsPopUpOpen())
			{
				SetInfoLabel("Seaching for new opponent...");
				// "Next race" starts matchmaking without a week fetch, so settle the
				// week that just ended here; otherwise the next win is dropped while
				// last week is still unpaid.
				SettleCompletedSeason(CakeRaceMenu.GetCurrentLeaderboardCup());
				StartRace();
				return;
			}
			UpdateWinCount();
			UpdateDaysLeft();
			if (OfflineCakeRace.Active)
			{
				ShowNotice(OnlineNotice.OfflineLocaleKey);
				SetInfoLabel("Ready to go (offline)");
				TryToUnlockCakeRaceLockScreen();
				return;
			}
			ShowNotice(OnlineNotice.LocaleKey);
			SetInfoLabel("Connecting...");
			UpdateWeeklyTracks();
			if (!fetchingWeeklyTrackData)
			{
				SetInfoLabel("Ready to go");
			}
		}

		private void SetLockScreen(bool locked, string localeKey, bool loading)
		{
			if (lockScreen != null)
			{
				lockScreen.SetActive(locked);
				TMP_Text[] textMeshes = lockScreen.GetComponentsInChildren<TMP_Text>();
				TextMeshHelper.UpdateTextMeshes(textMeshes, localeKey, !string.IsNullOrEmpty(localeKey));
			}
			if (lockScreenLoading != null)
			{
				lockScreenLoading.SetActive(loading);
			}
			HasInitializedLock = true;
		}

		private void UpdateCupIcon()
		{
			int cupOffset = -1;
			if (!CakeRaceMenu.IsTutorial)
			{
				cupOffset = CakeRaceMenu.GetCurrentLeaderboardCup() - PlayFabLeaderboard.Leaderboard.CakeRaceCupF;
			}
			for (int i = 0; i < cupIcons.Length; i++)
			{
				cupIcons[i].SetActive(cupOffset == i);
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
			if (GameProgress.GetInt("cake_race_pb_week", 0, GameProgress.Location.Local, null) == week)
			{
				return;
			}
			GameProgress.SetInt("cake_race_pb_week", week, GameProgress.Location.Local);
			CakeRaceMode.ClearPersonalBestData();
		}

		private void StartOfflineRaceMenu()
		{
			if (!CanHandleServerResponse())
			{
				return;
			}
			if (CakeRaceMenu.CakeRaceDisabled)
			{
				SetLockScreen(true, cakeRaceDisabledErrorKey, false);
				return;
			}
			if (CakeRaceMenu.AllSeasonTracks == null)
			{
				InitSeasonTracks();
			}
			if (!OfflineCakeRace.EnterOfflineMode() || !ApplyWeek(OfflineCakeRace.CurrentWeek))
			{
				SetLockScreen(true, offlineErrorKey, false);
				SetInfoLabel("Error fetching tracks");
				return;
			}
			SetLockScreen(false, string.Empty, false);
			ClearPersonalBestsForWeek();
			SettleCompletedSeason(CakeRaceMenu.GetCurrentLeaderboardCup());
			InitRaceMenu();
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
			GameProgress.SetInt(CakeRaceMenu.GAMEPROGRESS_CAKE_RACE_WEEK_KEY, weekNumber, GameProgress.Location.Local);
			int currentCup = GameProgress.GetInt(CakeRaceMenu.GAMEPROGRESS_CAKE_RACE_CUP_KEY, (int)PlayFabLeaderboard.LowestCup(), GameProgress.Location.Local, null);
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
					GameProgress.SetInt(CakeRaceMenu.GAMEPROGRESS_CAKE_RACE_CUP_KEY, currentCup, GameProgress.Location.Local);
					GameProgress.SetBool(CakeRaceMenu.ShowCupAnimationKey, true, GameProgress.Location.Local);
				}
			}
			// The records now belong to this local week even when the server week did
			// not change, so the offline path does not clear them on the same week.
			GameProgress.SetInt("cake_race_pb_week", CakeRaceMenu.LocalCakeRaceWeek(), GameProgress.Location.Local);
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

		private void TryToUnlockCakeRaceLockScreen()
		{
			bool locked = true;
			if (Singleton<GameConfigurationManager>.Instance.HasValue("cake_race", "version"))
			{
				string version = Singleton<GameConfigurationManager>.Instance.GetValue<string>("cake_race", "version");
				if (!string.IsNullOrEmpty(version) && version.Equals("1.0.0"))
				{
					locked = false;
				}
			}
			SetLockScreen(locked, cakeRaceVersionErrorKey, false);
		}

		public static int GetCupIndexFromPlayerLevel()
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

		// The tally is recorded under the local calendar week, so a week is complete
		// as soon as the clock leaves it, online or offline. The rewarded week key
		// keeps the payout exactly-once.
		private void SettleCompletedSeason(PlayFabLeaderboard.Leaderboard rewardCup)
		{
			if (isRewardingPlayer || CakeRaceMenu.IsTutorial)
			{
				return;
			}
			int recordedWeek = GameProgress.GetInt("cake_race_week_wins_week", 0, GameProgress.Location.Local, null);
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
			if (GameProgress.GetInt(CakeRaceMenu.RewardedWeekKey, -1, GameProgress.Location.Local, null) == recordedWeek)
			{
				return;
			}
			// The week fetch re-ranks the cup before the reward can be shown, and the
			// full-crate-slots popup can defer the payout to a later session. Keep the
			// cup the week was played in until it is paid.
			int pendingCup = GameProgress.GetInt("cake_race_reward_cup", -1, GameProgress.Location.Local, null);
			if (pendingCup >= 0)
			{
				rewardCup = (PlayFabLeaderboard.Leaderboard)pendingCup;
			}
			else
			{
				GameProgress.SetInt("cake_race_reward_cup", (int)rewardCup, GameProgress.Location.Local);
			}
			rewardSeasonWeek = recordedWeek;
			if (!GameProgress.HasKey(CakeRaceMenu.GAMEPROGRESS_CAKE_RACE_CUP_KEY, GameProgress.Location.Local, null))
			{
				// A first season has no cup saved yet. Pin the default cup so the
				// reward tiers and the cup animation have one, then pay the week out
				// like any other.
				GameProgress.SetInt(CakeRaceMenu.GAMEPROGRESS_CAKE_RACE_CUP_KEY, (int)PlayFabLeaderboard.LowestCup(), GameProgress.Location.Local);
				GameProgress.SetBool(CakeRaceMenu.ShowCupAnimationKey, true, GameProgress.Location.Local);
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
					GameProgress.SetInt(CakeRaceMenu.RewardedWeekKey, rewardSeasonWeek, GameProgress.Location.Local);
					GameProgress.DeleteKey("cake_race_reward_cup", GameProgress.Location.Local);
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
				int coinsWon = GameProgress.GetInt("cake_race_coins_won", 0, GameProgress.Location.Local, null);
				GameProgress.SetInt("cake_race_coins_won", coinsWon + seasonSnoutCoinReward, GameProgress.Location.Local);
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
				GameProgress.SetInt(CakeRaceMenu.RewardedWeekKey, rewardSeasonWeek, GameProgress.Location.Local);
				GameProgress.DeleteKey("cake_race_reward_cup", GameProgress.Location.Local);
			}
			GameObject go = Instantiate<GameObject>(seasonEndDialogPopup, Vector3.zero, Quaternion.identity);
			go.transform.position += Vector3.back * 20f;
			seasonEndDialog = go.GetComponent<LeaderboardSeasonEndDialog>();
			seasonEndDialog.SetSeason(rewardSeasonWeek % 100);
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
			WaitForSeconds waitInterval = new WaitForSeconds(0.1f);
			while (lootCrateSlots.IsPopUpOpen())
			{
				yield return waitInterval;
			}
			RewardLocalSeasonWins();
			yield break;
		}

		private void TryToShowCupEndAnimation(bool forceShow = false)
		{
			if (forceShow || GameProgress.GetBool("cake_race_show_cup_animation", false, GameProgress.Location.Local, null))
			{
				GameProgress.SetBool("cake_race_show_cup_animation", false, GameProgress.Location.Local);
				OpenLeaderboardDialog();
				leaderboardDialog.ShowCupAnimation(GameProgress.GetInt("cake_race_current_cup", (int)PlayFabLeaderboard.LowestCup(), GameProgress.Location.Local, null));
			}
		}

		private void OnDialogClosed()
		{
			TryToShowCupEndAnimation(false);
			TryToUnlockCakeRaceLockScreen();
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
			int recordedWeek = GameProgress.GetInt("cake_race_week_wins_week", 0, GameProgress.Location.Local, null);
			if (recordedWeek > 0 && week < recordedWeek)
			{
				// A race that started in an older week than the tally is a stale
				// result; it must not roll the tally back.
				UnityEngine.Debug.LogWarning("[CakeRaceMenu] Week " + week + " ended after the tally moved to " + recordedWeek + "; not counting this win.");
				return;
			}
			if (recordedWeek != week)
			{
				int rewardedWeek = GameProgress.GetInt(CakeRaceMenu.RewardedWeekKey, -1, GameProgress.Location.Local, null);
				if (!CakeRaceMenu.IsTutorial && CakeRaceMenu.IsPackedWeek(recordedWeek) && recordedWeek < week && recordedWeek != rewardedWeek)
				{
					// The finished week still has to be paid out. The menu settles it
					// before the next race can start, so do not replace its tally.
					UnityEngine.Debug.LogWarning("[CakeRaceMenu] Week " + recordedWeek + " awaits its season reward; not counting this win.");
					return;
				}
				GameProgress.SetInt("cake_race_week_wins_week", week, GameProgress.Location.Local);
				GameProgress.SetInt("cake_race_week_wins", 0, GameProgress.Location.Local);
			}
			int wins = GameProgress.GetInt("cake_race_week_wins", 0, GameProgress.Location.Local, null);
			GameProgress.SetInt("cake_race_week_wins", wins + 1, GameProgress.Location.Local);
		}

		public static int GetLocalSeasonWins(int week)
		{
			if (week <= 0)
			{
				return 0;
			}
			if (GameProgress.GetInt("cake_race_week_wins_week", 0, GameProgress.Location.Local, null) != week)
			{
				return 0;
			}
			return GameProgress.GetInt("cake_race_week_wins", 0, GameProgress.Location.Local, null);
		}

		// Keep the trophy case and best rank in the leaderboard dialog meaningful:
		// the three reward tiers correspond to the old gold, silver and bronze
		// ranks. A higher tier never replaces a better best rank.
		private static void UpdateSeasonStats(int rank)
		{
			string trophyKey = null;
			if (rank == 1)
			{
				trophyKey = CakeRaceMenu.GAMEPROGRESS_GOLD_TROPHIES_WON;
			}
			else if (rank == 10)
			{
				trophyKey = CakeRaceMenu.GAMEPROGRESS_SILVER_TROPHIES_WON;
			}
			else if (rank == 50)
			{
				trophyKey = CakeRaceMenu.GAMEPROGRESS_BRONZE_TROPHIES_WON;
			}
			if (!string.IsNullOrEmpty(trophyKey))
			{
				int trophies = GameProgress.GetInt(trophyKey, 0, GameProgress.Location.Local, null);
				GameProgress.SetInt(trophyKey, trophies + 1, GameProgress.Location.Local);
			}
			int highestRank = GameProgress.GetInt(CakeRaceMenu.GAMEPROGRESS_CAKE_RACE_HIGHEST_RANK, 0, GameProgress.Location.Local, null);
			if (highestRank <= 0 || rank < highestRank)
			{
				GameProgress.SetInt(CakeRaceMenu.GAMEPROGRESS_CAKE_RACE_HIGHEST_RANK, rank, GameProgress.Location.Local);
			}
		}

		// Local wins replace the server rank for the season reward tiers.
		public static int GetLocalWinRank(int wins)
		{
			if (wins >= 15)
			{
				return 1;
			}
			if (wins >= 7)
			{
				return 10;
			}
			if (wins >= 3)
			{
				return 50;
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
					coinReward += Mathf.RoundToInt((float)coinReward * (0.01f * (float)cupMultiplierPercent));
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
			if (rank > 0 && rank <= 5 && Singleton<GameConfigurationManager>.Instance.HasValue("cake_race_cup_crate_rewards", cupIndex.ToString()))
			{
				crateType = (LootCrateType)Singleton<GameConfigurationManager>.Instance.GetValue<int>("cake_race_cup_crate_rewards", cupIndex.ToString());
			}
			return crateType;
		}

		private void OnDisable()
		{
			closed = true;
			HatchManager.onLoginSuccess -= OnLoginFinished;
			HatchManager.onLoginFailed -= OnLoginFinished;
			KeyListener.keyReleased -= HandleKeyReleased;
		}

		private void OnLoginFinished()
		{
			HatchManager.onLoginSuccess -= OnLoginFinished;
			HatchManager.onLoginFailed -= OnLoginFinished;
			if (!CanHandleServerResponse())
			{
				return;
			}
			if (HatchManager.IsLoggedIn)
			{
				OfflineCakeRace.LeaveOfflineMode();
				InitRaceMenu();
			}
			else
			{
				StartOfflineRaceMenu();
			}
		}

		private bool CanHandleServerResponse()
		{
			return !closed && CakeRaceMenu.IsCakeRaceMenuOpen;
		}

		private void HandleKeyReleased(KeyCode obj)
		{
			if (Singleton<GuiManager>.Instance.enabled && obj == KeyCode.Escape)
			{
				GoToMainMenu();
			}
		}

		private void Update()
		{
			if (cloudRenderer != null)
			{
				currentOffset += GameTime.RealTimeDelta * cloudSpeed;
				if (currentOffset > 1f)
				{
					currentOffset -= 1f;
				}
				else if (currentOffset < -1f)
				{
					currentOffset += 1f;
				}
				cloudRenderer.material.SetTextureOffset("_MainTex", Vector2.right * currentOffset);
			}
		}

		private bool HasWeeklyData()
		{
			return CakeRaceMenu.WeeklyTrackIdentifiers != null && CakeRaceMenu.WeeklyTrackIdentifiers.Length >= 7;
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
			if (CakeRaceMenu.WinCount >= 14)
			{
				currentWeeklyTrackIndex = UnityEngine.Random.Range(0, 7);
			}
			else
			{
				currentWeeklyTrackIndex = CakeRaceMenu.WinCount % 7;
			}
			return currentWeeklyTrackIndex;
		}

		public void StartRace()
		{
			if (CakeRaceMenu.WinCount < 0 || !HasWeeklyData())
			{
				SetInfoLabel("Error getting cake race data");
				UpdateWeeklyTracks();
				return;
			}
			CakeRaceMenu.FindNewPlayer = false;
			CakeRaceMenu.UseDefaultReplay = false;
			useLocalOpponent = false;
			DateTime serverTime = Singleton<TimeManager>.Instance.ServerTime;
			DateTime firstPlayedDay = serverTime;
			if (!GameProgress.HasKey("cake_race_first_day", GameProgress.Location.Local, null))
			{
				GameProgress.SetString("cake_race_first_day", firstPlayedDay.ToShortDateString(), GameProgress.Location.Local);
			}
			else
			{
				firstPlayedDay = DateTime.Parse(GameProgress.GetString("cake_race_first_day", string.Empty, GameProgress.Location.Local, null));
			}
			TimeSpan daysSinceFirstPlay = serverTime.Subtract(firstPlayedDay);
			DateTime lastPlayedDay = serverTime;
			if (GameProgress.HasKey("cake_race_last_played", GameProgress.Location.Local, null))
			{
				lastPlayedDay = DateTime.Parse(GameProgress.GetString("cake_race_last_played", DateTime.MinValue.ToShortDateString(), GameProgress.Location.Local, null));
			}
			GameProgress.SetString("cake_race_last_played", serverTime.ToShortDateString(), GameProgress.Location.Local);
			int daysPlayed = GameProgress.GetInt("cake_race_days_played", 1, GameProgress.Location.Local, null);
			if (serverTime.Subtract(lastPlayedDay).TotalHours > 12.0)
			{
				GameProgress.SetInt("cake_race_days_played", ++daysPlayed, GameProgress.Location.Local);
			}
			GenerateNewWeeklyTrackIndex();
			if (CakeRaceMenu.IsTutorial)
			{
				CakeRaceMenu.UseDefaultReplay = true;
				OnReplayFetched(null);
			}
			else
			{
				FindOpponent();
			}
		}

		private void FindOpponent()
		{
			if (HasWeeklyData())
			{
				Singleton<GuiManager>.Instance.enabled = false;
				SetInfoLabel("Searching for opponent");
				useLocalOpponent = OfflineCakeRace.Active;
				if (useLocalOpponent)
				{
					OnReplayFetched(null);
					return;
				}
				Singleton<PlayFabManager>.Instance.MatchMaking.FindOpponentReplay(GetWeeklyTrackIndex(), Singleton<PlayerProgress>.Instance.Level, GetSeasonHandicap(), new Action<string>(OnOpponentReplayFetched));
			}
			else
			{
				SetInfoLabel("Error fetching tracks");
				UpdateWeeklyTracks();
			}
		}

		private void OnOpponentReplayFetched(string replayJson)
		{
			if (string.IsNullOrEmpty(replayJson))
			{
				// fetchOpponentReplay failed or returned nothing. Keep the race
				// playable by building the opponent from the local baseline.
				useLocalOpponent = true;
			}
			OnReplayFetched(replayJson);
		}

		private int GetSeasonHandicap()
		{
			string currentSeasonID = CakeRaceMode.GetCurrentSeasonID();
			int wins = GameProgress.GetInt(string.Format("Season_{0}_wins", currentSeasonID), 0, GameProgress.Location.Local, null);
			int losses = GameProgress.GetInt(string.Format("Season_{0}_losses", currentSeasonID), 0, GameProgress.Location.Local, null);
			return wins - losses;
		}

		private void OnReplayFetched(string replayJson)
		{
			if (!CanHandleServerResponse())
			{
				return;
			}
			if (CakeRaceMenu.UseDefaultReplay || string.IsNullOrEmpty(replayJson))
			{
				if (useLocalOpponent)
				{
					LoadOfflineReplay();
				}
				else
				{
					LoadDefaultReplay();
				}
			}
			else
			{
				UnityEngine.Debug.LogWarning("[OnReplayFetched]\n" + replayJson);
				Singleton<GuiManager>.Instance.enabled = true;
				CakeRaceReplay replay = new CakeRaceReplay(replayJson);
				if (replay.IsValid)
				{
					if (CakeRaceMenu.IsWeeklyTrack(currentWeeklyTrackIndex, replay.UniqueIdentifier, false))
					{
						CakeRaceInfo? cakeRaceInfo;
						if (WPFMonoBehaviour.gameData.m_cakeRaceData.GetInfo(replay.UniqueIdentifier, out cakeRaceInfo))
						{
							CakeRaceMode.OpponentReplay = replay;
							SetInfoLabel("Opponent found");
							LoadCakeRaceLevel(cakeRaceInfo.Value);
						}
						else
						{
							SetInfoLabel("Opponent replay has unknown level");
							LoadDefaultReplay();
						}
					}
					else
					{
						SetInfoLabel("Opponent replay not from this week");
						LoadDefaultReplay();
					}
				}
				else
				{
					SetInfoLabel("Opponent replay is invalid");
					LoadDefaultReplay();
				}
			}
		}

		private void LoadOfflineReplay()
		{
			useLocalOpponent = false;
			CakeRaceMenu.UseDefaultReplay = false;
			bool handedOff = false;
			try
			{
				string[] tracks = CakeRaceMenu.WeeklyTrackIdentifiers;
				int trackIndex = GetWeeklyTrackIndex();
				if (tracks == null || trackIndex < 0 || trackIndex >= tracks.Length)
				{
					SetInfoLabel("Error fetching tracks");
					return;
				}
				CakeRaceInfo? info;
				if (!WPFMonoBehaviour.gameData.m_cakeRaceData.GetInfo(tracks[trackIndex], out info))
				{
					SetInfoLabel("Error 404 for track " + tracks[trackIndex]);
					return;
				}
				CakeRaceReplay replay = OfflineCakeRace.CreateReplay(info.Value, Singleton<PlayerProgress>.Instance.Level, GetSeasonHandicap());
				if (replay == null)
				{
					SetInfoLabel("Error generating offline opponent");
					// Restore input before handing off; a successful level load
					// turns the GUI off again for the race.
					Singleton<GuiManager>.Instance.enabled = true;
					handedOff = true;
					LoadDefaultReplay();
					return;
				}
				Singleton<GuiManager>.Instance.enabled = true;
				CakeRaceMode.OpponentReplay = replay;
				ShowNotice(OnlineNotice.OfflineLocaleKey);
				SetInfoLabel("Offline opponent found");
				handedOff = true;
				LoadCakeRaceLevel(info.Value);
			}
			finally
			{
				if (!handedOff)
				{
					// FindOpponent disabled all input; every error return has to
					// re-enable it or the menu freezes.
					Singleton<GuiManager>.Instance.enabled = true;
				}
			}
		}

		private void LoadDefaultReplay()
		{
			useLocalOpponent = false;
			CakeRaceMenu.UseDefaultReplay = false;
			CakeRaceInfo? cakeRaceInfo;
			if (WPFMonoBehaviour.gameData.m_cakeRaceData.GetInfo(CakeRaceMenu.WeeklyTrackIdentifiers[GetWeeklyTrackIndex()], out cakeRaceInfo))
			{
				CakeRaceMode.OpponentReplay = new CakeRaceReplay(cakeRaceInfo.Value.Replay);
				CakeRaceMode.OpponentReplay.SetPlayerLevel(Singleton<PlayerProgress>.Instance.Level);
				CakeRaceMode.OpponentReplay.SetPlayerName("Hogster");
				UnityEngine.Debug.LogWarning("[OnReplayFetched] DefaultOpponent\n" + cakeRaceInfo.Value.Replay);
				SetInfoLabel("Default Opponent found");
				LoadCakeRaceLevel(cakeRaceInfo.Value);
			}
			else
			{
				SetInfoLabel("Error 404 for track " + CakeRaceMenu.WeeklyTrackIdentifiers[GetWeeklyTrackIndex()]);
			}
		}

		private void LoadCakeRaceLevel(CakeRaceInfo info)
		{
			CakeRaceMode.CurrentCakeRaceInfo = info;
			if (!string.IsNullOrEmpty(info.Identifier))
			{
				if (info.Identifier.StartsWith("S"))
				{
					LevelManager.GameModeIndex = 1;
					Singleton<GameManager>.Instance.LoadSandboxLevel(info.Identifier, 0);
					Singleton<GuiManager>.Instance.enabled = false;
				}
				else if (info.Identifier.StartsWith("R"))
				{
					LevelManager.GameModeIndex = 1;
					Singleton<GameManager>.Instance.LoadRaceLevel(info.Identifier);
					Singleton<GuiManager>.Instance.enabled = false;
				}
				else
				{
					SetInfoLabel("Replay not supported");
				}
			}
			else
			{
				SetInfoLabel("Level type not supported");
			}
		}

		private void UpdateWinCount()
		{
			if (CakeRaceMenu.WinCount >= 0)
			{
				SetWinCount(CakeRaceMenu.WinCount);
				return;
			}
			// Wins are counted locally now that nothing is uploaded. The server
			// statistic is only a fallback for a fresh install with no local wins
			// yet; it is never written back into GameProgress.
			int localWins = GameProgress.GetInt("cake_race_total_wins", -1, GameProgress.Location.Local, null);
			if (localWins >= 0)
			{
				SetWinCount(localWins);
			}
			else if (!OfflineCakeRace.Active && Singleton<PlayFabManager>.Instance.Initialized)
			{
				Singleton<PlayFabManager>.Instance.Leaderboard.GetScore(PlayFabLeaderboard.Leaderboard.CakeRaceWins, new Action<PlayFabRest.PlayerStatisticsResult>(OnWinCountSuccess), new Action<string>(OnWinCountError));
			}
			else
			{
				SetWinCount(0);
			}
		}

		private void OnWinCountSuccess(PlayFabRest.PlayerStatisticsResult result)
		{
			if (!CanHandleServerResponse())
			{
				return;
			}
			string statisticName = PlayFabLeaderboard.Leaderboard.CakeRaceWins.ToString();
			foreach (PlayFabRest.StatisticValue statistic in result.Statistics)
			{
				if (statistic.StatisticName.Equals(statisticName))
				{
					SetWinCount(statistic.Value);
					return;
				}
			}
			SetWinCount(0);
		}

		private void OnWinCountError(string error)
		{
			if (!CanHandleServerResponse())
			{
				return;
			}
			SetWinCount(0);
		}

		private void SetWinCount(int wins)
		{
			CakeRaceMenu.WinCount = wins;
			if (CakeRaceMenu.IsTutorial)
			{
				Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(winsLabelKey, null);
				TextMeshHelper.UpdateTextMeshes(winsLabel, string.Format(localeParameters.translation, CakeRaceMenu.WinCount), false);
				TextMeshHelper.Wrap(winsLabel, (!TextMeshHelper.UsesKanjiCharacters()) ? 1 : 6);
			}
			else
			{
				TextMeshHelper.UpdateTextMeshes(winsLabel, string.Empty, false);
			}
		}

		private void UpdateDaysLeft()
		{
			string daysLeft = string.Format("{0}", SeasonDaysLeft());
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(daysLeftLabelKey, null);
			TextMeshHelper.UpdateTextMeshes(daysLeftLabel, string.Format(localeParameters.translation, daysLeft), false);
			TextMeshHelper.Wrap(daysLeftLabel, 5);
		}

		private int SeasonDaysLeft()
		{
			return (0 - Singleton<TimeManager>.Instance.ServerTime.DayOfWeek + 7) % 7;
		}

		public void GoToMainMenu()
		{
			LevelManager.GameModeIndex = 0;
			Singleton<GameManager>.Instance.LoadMainMenu(false);
		}

		private void SetInfoLabel(string text = "")
		{
		}

		public void OpenLeaderboardDialog()
		{
			if (leaderboardDialogPrefab == null)
			{
				return;
			}
			if (leaderboardDialog == null)
			{
				GameObject dialogObject = Instantiate<GameObject>(leaderboardDialogPrefab, 15f * Vector3.back + Vector3.down, Quaternion.identity);
				leaderboardDialog = dialogObject.GetComponent<LeaderboardDialog>();
			}
			leaderboardDialog.Open();
			if (!GameProgress.GetBool("leaderboard_opened", false, GameProgress.Location.Local, null))
			{
				GameProgress.SetBool("leaderboard_opened", true, GameProgress.Location.Local);
				Transform transform = leaderboardButton.transform.Find("NewContentTag");
				transform.gameObject.SetActive(false);
			}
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

		private void ShowNotice(string localeKey)
		{
			if (notice != null && noticeKey == localeKey)
			{
				return;
			}
			if (notice != null)
			{
				Destroy(notice.gameObject);
				notice = null;
			}
			if (daysLeftLabel == null || daysLeftLabel.Length == 0)
			{
				return;
			}
			// Centred above the StartRace button, not under the small days-left
			// banner at the left edge. The offline line is longer, so it uses a
			// slightly smaller scale than the read-only line.
			Vector3 position = new Vector3(0f, -2.1f, -10f);
			Transform startRaceButton = transform.Find("StartRace");
			if (startRaceButton != null)
			{
				position = startRaceButton.localPosition + new Vector3(0f, 1.55f, 0f);
			}
			float noticeScale = (localeKey == OnlineNotice.LocaleKey) ? 0.36f : 0.32f;
			notice = OnlineNotice.Add(daysLeftLabel[0], transform, position, new Vector3(noticeScale, noticeScale, 1f), localeKey);
			noticeKey = localeKey;
		}

		public static PlayFabLeaderboard.Leaderboard GetCurrentLeaderboardCup()
		{
			return (PlayFabLeaderboard.Leaderboard)GameProgress.GetInt("cake_race_current_cup", (int)PlayFabLeaderboard.LowestCup(), GameProgress.Location.Local, null);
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
			return value >= 100000;
		}

		public static int CurrentCakeRaceWeek()
		{
			if (OfflineCakeRace.CurrentWeek > 0)
			{
				return OfflineCakeRace.CurrentWeek;
			}
			return GameProgress.GetInt("cake_race_current_week", 0, GameProgress.Location.Local, null);
		}

		[SerializeField]
		private Color skyColor;

		[SerializeField]
		private MeshRenderer cloudRenderer;

		[SerializeField]
		private float cloudSpeed = 0.1f;

		[SerializeField]
		private TMP_Text[] infoLabel;

		[SerializeField]
		private TMP_Text[] daysLeftLabel;

		[SerializeField]
		private string daysLeftLabelKey;

		[SerializeField]
		private TMP_Text[] winsLabel;

		[SerializeField]
		private string winsLabelKey;

		[SerializeField]
		private LootCrateSlots lootCrateSlots;

		[SerializeField]
		private GameObject lockScreen;

		[SerializeField]
		private GameObject leaderboardButton;

		[SerializeField]
		private GameObject lockScreenLoading;

		[SerializeField]
		private string cakeRaceVersionErrorKey;

		[SerializeField]
		private string offlineErrorKey;

		[SerializeField]
		private string cakeRaceDisabledErrorKey;

		[SerializeField]
		private GameObject leaderboardDialogPrefab;

		[SerializeField]
		private GameObject seasonEndDialogPopup;

		[SerializeField]
		private GameObject[] cupIcons;

		private LeaderboardDialog leaderboardDialog;

		private TMP_Text notice;

		private string noticeKey;

		private LeaderboardSeasonEndDialog seasonEndDialog;

		private float currentOffset;

		private bool fetchingWeeklyTrackData;

		private bool useLocalOpponent;

		private bool closed;

		private bool isRewardingPlayer;

		private int rewardSeasonWeek = -1;

		private int currentWeeklyTrackIndex;

		private PlayFabLeaderboard.Leaderboard rewardPendingCup;

		private GameObject backButton;

		public static int WinCount = -1;

		public const string GAMEPROGRESS_CAKE_RACE_CUP_KEY = "cake_race_current_cup";

		public const string GAMEPROGRESS_CAKE_RACE_WEEK_KEY = "cake_race_current_week";

		private const string ShowCupAnimationKey = "cake_race_show_cup_animation";

		public const string GAMEPROGRESS_GOLD_TROPHIES_WON = "cake_race_gold_trophies_won";

		public const string GAMEPROGRESS_SILVER_TROPHIES_WON = "cake_race_silver_trophies_won";

		public const string GAMEPROGRESS_BRONZE_TROPHIES_WON = "cake_race_bronze_trophies_won";

		public const string GAMEPROGRESS_CAKE_RACE_COINS_WON = "cake_race_coins_won";

		private const string RewardedWeekKey = "cake_race_rewarded_week";

		public const string GAMEPROGRESS_CAKE_RACE_HIGHEST_RANK = "cake_race_highest_rank";

	}
}
