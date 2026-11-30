using System;
using System.Collections;
using System.Collections.Generic;
using CakeRace;
using UnityEngine;

public class CakeRaceMenu : WPFMonoBehaviour
{
	private static int CurrentSeasonIndex { get; set; }

	public static bool FindNewPlayer { get; set; }

	public static bool UseDefaultReplay { get; set; }

	public static bool IsCakeRaceMenuOpen { get; private set; }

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
		EventManager.Connect(new EventManager.OnEvent<PlayerChangedEvent>(this.OnPlayerChanged));
		this.rewardPendingCup = PlayFabLeaderboard.LowestCup();
		Transform transform = base.transform.Find("HomeButton");
		if (transform != null)
		{
			this.backButton = transform.gameObject;
		}
	}

	private void OnDestroy()
	{
		this.closed = true;
		CakeRaceMenu.IsCakeRaceMenuOpen = false;
		HatchManager.onLoginSuccess -= this.OnLoginFinished;
		HatchManager.onLoginFailed -= this.OnLoginFinished;
		EventManager.Disconnect(new EventManager.OnEvent<PlayerChangedEvent>(this.OnPlayerChanged));
	}

	private void OnEnable()
	{
		this.closed = false;
		// A menu that is opened again must not inherit the previous attempt's
		// derived week; CheckAccess will enter offline mode again if needed.
		OfflineCakeRace.LeaveOfflineMode();
		TextMeshHelper.UpdateTextMeshes(this.daysLeftLabel, string.Empty, false);
		TextMeshHelper.UpdateTextMeshes(this.winsLabel, string.Empty, false);
		WPFMonoBehaviour.mainCamera.backgroundColor = this.skyColor;
		KeyListener.keyReleased += this.HandleKeyListenerkeyReleased;
		// The season list must exist before CheckAccess: its callback can run
		// synchronously from the cached network result and the offline path
		// needs the track table immediately.
		this.InitSeasonTracks();
		this.ShowNotice(OnlineNotice.LocaleKey);
		if (!CakeRaceMenu.CakeRaceDisabled)
		{
			this.SetLockScreen(true, string.Empty, true);
			Singleton<NetworkManager>.Instance.CheckAccess(delegate (bool online)
			{
				if (this.closed)
				{
					return;
				}
				if (!online || HatchManager.HasLoginError)
				{
					this.StartOfflineRaceMenu();
					return;
				}
				if (!HatchManager.IsLoggedIn)
				{
					// The network is up but the PlayFab login is still in
					// flight. Loading the season now would fall back to week 0
					// or leave the loading lock stuck, so wait for the result.
					HatchManager.onLoginSuccess -= this.OnLoginFinished;
					HatchManager.onLoginSuccess += this.OnLoginFinished;
					HatchManager.onLoginFailed -= this.OnLoginFinished;
					HatchManager.onLoginFailed += this.OnLoginFinished;
					return;
				}
				OfflineCakeRace.LeaveOfflineMode();
				this.InitRaceMenu();
			});
		}
		else
		{
			this.SetLockScreen(true, this.cakeRaceDisabledErrorKey, false);
		}
		if (!GameProgress.GetBool("CakeRaceUnlockShown", false, GameProgress.Location.Local, null))
		{
			GameProgress.SetBool("CakeRaceUnlockShown", true, GameProgress.Location.Local);
		}
		bool active = false;
		if (this.infoLabel != null)
		{
			for (int i = 0; i < this.infoLabel.Length; i++)
			{
				if (this.infoLabel[i] != null)
				{
					this.infoLabel[i].gameObject.SetActive(active);
				}
			}
		}
		if (this.leaderboardButton != null)
		{
			Transform transform = this.leaderboardButton.transform.Find("Lock");
			if (CakeRaceMenu.IsTutorial)
			{
				transform.gameObject.SetActive(true);
				this.leaderboardButton.GetComponent<Button>().MethodToCall.Reset();
				this.leaderboardButton.AddComponent<ButtonAnimation>().ActivateAnimationName = "ButtonShake";
			}
			else
			{
				transform.gameObject.SetActive(false);
			}
			bool @bool = GameProgress.GetBool("leaderboard_opened", false, GameProgress.Location.Local, null);
			Transform transform2 = this.leaderboardButton.transform.Find("NewContentTag");
			transform2.gameObject.SetActive(!CakeRaceMenu.IsTutorial && !@bool);
		}
		this.UpdateCupIcon();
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
			ConfigData config = Singleton<GameConfigurationManager>.Instance.GetConfig("weekly_cake_race_tracks");
			for (int i = 0; i < config.Count; i++)
			{
				string key = i.ToString();
				if (config.HasKey(key))
				{
					string[] collection = config[key].Split(new char[]
					{
						','
					});
					List<string> value = new List<string>(collection);
					CakeRaceMenu.AllSeasonTracks.Add(i, value);
				}
			}
		}
	}

	private void InitRaceMenu()
	{
		if (CakeRaceMenu.FindNewPlayer && !this.lootCrateSlots.IsPopUpOpen())
		{
			this.SetInfoLabel("Seaching for new opponent...");
			// "Next race" starts matchmaking without a week fetch, so settle the
			// week that just ended here; otherwise the next win is dropped while
			// last week is still unpaid.
			this.SettleCompletedSeason(CakeRaceMenu.GetCurrentLeaderboardCup());
			this.StartRace();
			return;
		}
		this.UpdateWinCount();
		this.UpdateDaysLeft();
		if (OfflineCakeRace.Active)
		{
			this.ShowNotice(OnlineNotice.OfflineLocaleKey);
			this.SetInfoLabel("Ready to go (offline)");
			this.TryToUnlockCakeRaceLockScreen();
			return;
		}
		this.ShowNotice(OnlineNotice.LocaleKey);
		this.SetInfoLabel("Connecting...");
		this.UpdateWeeklyTracks();
		if (!this.fetchingWeeklyTrackData)
		{
			this.SetInfoLabel("Ready to go");
		}
	}

	private void SetLockScreen(bool locked, string localeKey, bool loading)
	{
		if (this.lockScreen != null)
		{
			this.lockScreen.SetActive(locked);
			TextMesh[] componentsInChildren = this.lockScreen.GetComponentsInChildren<TextMesh>();
			TextMeshHelper.UpdateTextMeshes(componentsInChildren, localeKey, !string.IsNullOrEmpty(localeKey));
		}
		if (this.lockScreenLoading != null)
		{
			this.lockScreenLoading.SetActive(loading);
		}
	}

	private void UpdateCupIcon()
	{
		int num = -1;
		if (!CakeRaceMenu.IsTutorial)
		{
			num = CakeRaceMenu.GetCurrentLeaderboardCup() - PlayFabLeaderboard.Leaderboard.CakeRaceCupF;
		}
		for (int i = 0; i < this.cupIcons.Length; i++)
		{
			this.cupIcons[i].SetActive(num == i);
		}
	}

	private void UpdateWeeklyTracks()
	{
		if (this.fetchingWeeklyTrackData)
		{
			return;
		}
		this.fetchingWeeklyTrackData = true;
		Singleton<PlayFabManager>.Instance.MatchMaking.GetCakeRaceWeek(new Action<string, string>(this.OnCakeRaceWeekFetched));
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
		if (!this.CanHandleServerResponse())
		{
			return;
		}
		if (CakeRaceMenu.CakeRaceDisabled)
		{
			this.SetLockScreen(true, this.cakeRaceDisabledErrorKey, false);
			return;
		}
		if (CakeRaceMenu.AllSeasonTracks == null)
		{
			this.InitSeasonTracks();
		}
		if (!OfflineCakeRace.EnterOfflineMode() || !this.ApplyWeek(OfflineCakeRace.CurrentWeek))
		{
			this.SetLockScreen(true, this.offlineErrorKey, false);
			this.SetInfoLabel("Error fetching tracks");
			return;
		}
		this.SetLockScreen(false, string.Empty, false);
		this.ClearPersonalBestsForWeek();
		this.SettleCompletedSeason(CakeRaceMenu.GetCurrentLeaderboardCup());
		this.InitRaceMenu();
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
		int index = Mathf.Clamp(weekNumber + weekOffset, 0, int.MaxValue) % tracks.Length;
		if (!CakeRaceMenu.AllSeasonTracks.ContainsKey(index))
		{
			index = 0;
		}
		return CakeRaceMenu.AllSeasonTracks.ContainsKey(index) ? index : -1;
	}

	private bool ApplyWeek(int weekNumber)
	{
		int seasonIndex = CakeRaceMenu.GetSeasonIndexForWeek(weekNumber);
		if (seasonIndex < 0)
		{
			return false;
		}
		CakeRaceMenu.CurrentSeasonIndex = seasonIndex;
		return this.HasWeeklyData();
	}

	private void OnCakeRaceWeekFetched(string week, string daysLeft)
	{
		if (!this.CanHandleServerResponse())
		{
			return;
		}
		this.fetchingWeeklyTrackData = false;

		int weekNumber;
		if (!int.TryParse(week, out weekNumber) || weekNumber <= 0)
		{
			// The cloud script failed even though network and login may be
			// fine. Play the saved or locally derived week with a generated
			// opponent instead of locking the menu.
			this.StartOfflineRaceMenu();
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
				GameProgress.SetBool(CakeRaceMenu.GAMEPROGRESS_SHOW_CUP_ANIMATION, true, GameProgress.Location.Local);
			}
		}
		// The records now belong to this local week even when the server week did
		// not change, so the offline path does not clear them on the same week.
		GameProgress.SetInt("cake_race_pb_week", CakeRaceMenu.LocalCakeRaceWeek(), GameProgress.Location.Local);
		this.SettleCompletedSeason(rewardCup);
		UnityEngine.Debug.LogWarning("[CakeRaceMenu] current cup is " + ((PlayFabLeaderboard.Leaderboard)currentCup).ToString());
		this.ShowNotice(OnlineNotice.LocaleKey);
		if (!this.ApplyWeek(weekNumber))
		{
			this.SetLockScreen(true, this.offlineErrorKey, false);
			this.SetInfoLabel("Error fetching tracks");
			return;
		}
		this.SetInfoLabel("Ready to go");
		this.UpdateDaysLeft();
		if (!this.isRewardingPlayer)
		{
			this.TryToUnlockCakeRaceLockScreen();
		}
	}

	private void TryToUnlockCakeRaceLockScreen()
	{
		bool locked = true;
		if (Singleton<GameConfigurationManager>.Instance.HasValue("cake_race", "version"))
		{
			string value = Singleton<GameConfigurationManager>.Instance.GetValue<string>("cake_race", "version");
			if (!string.IsNullOrEmpty(value) && value.Equals("1.0.0"))
			{
				locked = false;
			}
		}
		this.SetLockScreen(locked, this.cakeRaceVersionErrorKey, false);
	}

	public static int GetCupIndexFromPlayerLevel()
	{
		int num = (int)PlayFabLeaderboard.LowestCup();
		int level = Singleton<PlayerProgress>.Instance.Level;
		if (Singleton<PlayerProgress>.IsInstantiated())
		{
			for (int i = (int)PlayFabLeaderboard.HighestCup(); i >= (int)PlayFabLeaderboard.LowestCup(); i--)
			{
				string valueKey = i.ToString();
				if (Singleton<GameConfigurationManager>.Instance.HasValue("cake_race_cup_requirements", valueKey) && level >= Singleton<GameConfigurationManager>.Instance.GetValue<int>("cake_race_cup_requirements", valueKey))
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
		if (this.isRewardingPlayer || CakeRaceMenu.IsTutorial)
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
		if (GameProgress.GetInt(CakeRaceMenu.CAKE_RACE_REWARDED_WEEK_KEY, -1, GameProgress.Location.Local, null) == recordedWeek)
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
		this.rewardSeasonWeek = recordedWeek;
		if (!GameProgress.HasKey(CakeRaceMenu.GAMEPROGRESS_CAKE_RACE_CUP_KEY, GameProgress.Location.Local, null))
		{
			// A first season has no cup saved yet. Pin the default cup so the
			// reward tiers and the cup animation have one, then pay the week out
			// like any other.
			GameProgress.SetInt(CakeRaceMenu.GAMEPROGRESS_CAKE_RACE_CUP_KEY, (int)PlayFabLeaderboard.LowestCup(), GameProgress.Location.Local);
			GameProgress.SetBool(CakeRaceMenu.GAMEPROGRESS_SHOW_CUP_ANIMATION, true, GameProgress.Location.Local);
		}
		this.RewardCupPlayer(rewardCup);
	}

	private void RewardCupPlayer(PlayFabLeaderboard.Leaderboard currentLeaderboard)
	{
		this.rewardPendingCup = currentLeaderboard;
		this.isRewardingPlayer = true;
		this.RewardLocalSeasonWins();
	}

	private void RewardLocalSeasonWins()
	{
		if (!this.CanHandleServerResponse())
		{
			return;
		}
		if (this.lootCrateSlots.IsPopUpOpen())
		{
			base.StartCoroutine(this.WaitPopUpAndRewardLocalWins());
			return;
		}
		int wins = CakeRaceMenu.GetLocalSeasonWins(this.rewardSeasonWeek);
		int rank = CakeRaceMenu.GetLocalWinRank(wins);
		if (rank <= 0)
		{
			if (this.rewardSeasonWeek > 0)
			{
				GameProgress.SetInt(CakeRaceMenu.CAKE_RACE_REWARDED_WEEK_KEY, this.rewardSeasonWeek, GameProgress.Location.Local);
				GameProgress.DeleteKey("cake_race_reward_cup", GameProgress.Location.Local);
			}
			this.isRewardingPlayer = false;
			this.TryToShowCupEndAnimation(false);
			this.TryToUnlockCakeRaceLockScreen();
			return;
		}
		CakeRaceMenu.UpdateSeasonStats(rank);
		int currentCupIndex = (int)this.rewardPendingCup;
		int seasonSnoutCoinReward = CakeRaceMenu.GetSeasonSnoutCoinReward(currentCupIndex, rank);
		if (seasonSnoutCoinReward > 0)
		{
			GameProgress.AddSnoutCoins(seasonSnoutCoinReward);
			int int3 = GameProgress.GetInt("cake_race_coins_won", 0, GameProgress.Location.Local, null);
			GameProgress.SetInt("cake_race_coins_won", int3 + seasonSnoutCoinReward, GameProgress.Location.Local);
		}
		LootCrateType crateType = CakeRaceMenu.GetSeasonCrateReward(currentCupIndex, rank);
		if (crateType != LootCrateType.None)
		{
			// Grant the chest with the coins. It used to be created only in the
			// popup's close callback, so quitting on the dialog lost it while the
			// settled week was already stored. The opener below consumes it.
			GameProgress.AddLootcrate(crateType, 1);
		}
		if (this.rewardSeasonWeek > 0)
		{
			// Mark the season only once everything is granted, so a late duplicate
			// week response cannot reward it twice and a quit cannot lose it.
			GameProgress.SetInt(CakeRaceMenu.CAKE_RACE_REWARDED_WEEK_KEY, this.rewardSeasonWeek, GameProgress.Location.Local);
			GameProgress.DeleteKey("cake_race_reward_cup", GameProgress.Location.Local);
		}
		GameObject go = UnityEngine.Object.Instantiate<GameObject>(this.seasonEndDialogPopup, Vector3.zero, Quaternion.identity);
		go.transform.position += Vector3.back * 20f;
		this.seasonEndDialog = go.GetComponent<LeaderboardSeasonEndDialog>();
		this.seasonEndDialog.SetSeason(this.rewardSeasonWeek % 100);
		this.seasonEndDialog.onClose += delegate ()
		{
			UnityEngine.Object.Destroy(go);
		};
		if (crateType != LootCrateType.None)
		{
			this.seasonEndDialog.onClose += delegate ()
			{
				LootCrate.SpawnLootCrateOpeningDialog(crateType, 1, WPFMonoBehaviour.s_hudCamera, new Dialog.OnClose(this.OnDialogClosed), new LootCrate.AnalyticData(string.Format("{0}_reward", (PlayFabLeaderboard.Leaderboard)currentCupIndex), "0", LootCrate.AdWatched.NotApplicaple));
			};
		}
		else
		{
			this.seasonEndDialog.onClose += this.OnDialogClosed;
		}
		this.seasonEndDialog.SetCrateRankAndReward(crateType, rank, seasonSnoutCoinReward);
		this.isRewardingPlayer = false;
	}

	private IEnumerator WaitPopUpAndRewardLocalWins()
	{
		WaitForSeconds wfs = new WaitForSeconds(0.1f);
		while (this.lootCrateSlots.IsPopUpOpen())
		{
			yield return wfs;
		}
		this.RewardLocalSeasonWins();
		yield break;
	}

	private void TryToShowCupEndAnimation(bool forceShow = false)
	{
		if (forceShow || GameProgress.GetBool("cake_race_show_cup_animation", false, GameProgress.Location.Local, null))
		{
			GameProgress.SetBool("cake_race_show_cup_animation", false, GameProgress.Location.Local);
			this.OpenLeaderboardDialog();
			this.leaderboardDialog.ShowCupAnimation(GameProgress.GetInt("cake_race_current_cup", (int)PlayFabLeaderboard.LowestCup(), GameProgress.Location.Local, null));
		}
	}

	private void OnDialogClosed()
	{
		this.TryToShowCupEndAnimation(false);
		this.TryToUnlockCakeRaceLockScreen();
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
			int rewardedWeek = GameProgress.GetInt(CakeRaceMenu.CAKE_RACE_REWARDED_WEEK_KEY, -1, GameProgress.Location.Local, null);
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
		int num = 0;
		if (Singleton<GameConfigurationManager>.Instance.HasValue("cake_race_cup_reward_multipliers", cupIndex.ToString()))
		{
			num = Singleton<GameConfigurationManager>.Instance.GetValue<int>("cake_race_cup_reward_multipliers", cupIndex.ToString());
		}
		ConfigData config = Singleton<GameConfigurationManager>.Instance.GetConfig("cake_race_cup_snout_rewards");
		int num2 = 0;
		if (config != null && config.Keys != null && config.Keys.Length > 0)
		{
			int num3 = -1;
			int num4 = int.MaxValue;
			for (int i = 0; i < config.Keys.Length; i++)
			{
				int num5;
				if (int.TryParse(config.Keys[i], out num5) && num5 > 0 && num5 < num4 && rank <= num5)
				{
					num4 = num5;
					num3 = i;
				}
			}
			if (num3 >= 0 && num3 < config.Values.Length && int.TryParse(config.Values[num3], out num2))
			{
				num2 += Mathf.RoundToInt((float)num2 * (0.01f * (float)num));
			}
			else
			{
				num2 = 0;
			}
		}
		return num2;
	}

	public static LootCrateType GetSeasonCrateReward(int cupIndex, int rank)
	{
		LootCrateType result = LootCrateType.None;
		if (rank > 0 && rank <= 5 && Singleton<GameConfigurationManager>.Instance.HasValue("cake_race_cup_crate_rewards", cupIndex.ToString()))
		{
			result = (LootCrateType)Singleton<GameConfigurationManager>.Instance.GetValue<int>("cake_race_cup_crate_rewards", cupIndex.ToString());
		}
		return result;
	}

	private void OnDisable()
	{
		this.closed = true;
		HatchManager.onLoginSuccess -= this.OnLoginFinished;
		HatchManager.onLoginFailed -= this.OnLoginFinished;
		KeyListener.keyReleased -= this.HandleKeyListenerkeyReleased;
	}

	private void OnLoginFinished()
	{
		HatchManager.onLoginSuccess -= this.OnLoginFinished;
		HatchManager.onLoginFailed -= this.OnLoginFinished;
		if (!this.CanHandleServerResponse())
		{
			return;
		}
		if (HatchManager.IsLoggedIn)
		{
			OfflineCakeRace.LeaveOfflineMode();
			this.InitRaceMenu();
		}
		else
		{
			this.StartOfflineRaceMenu();
		}
	}

	private bool CanHandleServerResponse()
	{
		return !this.closed && CakeRaceMenu.IsCakeRaceMenuOpen;
	}

	private void HandleKeyListenerkeyReleased(KeyCode obj)
	{
		if (Singleton<GuiManager>.Instance.enabled && obj == KeyCode.Escape)
		{
			this.GoToMainMenu();
		}
	}

	private void Update()
	{
		if (this.cloudRenderer != null)
		{
			this.currentOffset += GameTime.RealTimeDelta * this.cloudSpeed;
			if (this.currentOffset > 1f)
			{
				this.currentOffset -= 1f;
			}
			else if (this.currentOffset < -1f)
			{
				this.currentOffset += 1f;
			}
			this.cloudRenderer.material.SetTextureOffset("_MainTex", Vector2.right * this.currentOffset);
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
		return this.currentWeeklyTrackIndex;
	}

	private int GenerateNewWeeklyTrackIndex()
	{
		if (CakeRaceMenu.WinCount >= 14)
		{
			this.currentWeeklyTrackIndex = UnityEngine.Random.Range(0, 7);
		}
		else
		{
			this.currentWeeklyTrackIndex = CakeRaceMenu.WinCount % 7;
		}
		return this.currentWeeklyTrackIndex;
	}

	public void StartRace()
	{
		if (CakeRaceMenu.WinCount < 0 || !this.HasWeeklyData())
		{
			this.SetInfoLabel("Error getting cake race data");
			this.UpdateWeeklyTracks();
			return;
		}
		CakeRaceMenu.FindNewPlayer = false;
		CakeRaceMenu.UseDefaultReplay = false;
		this.useLocalOpponent = false;
		DateTime serverTime = Singleton<TimeManager>.Instance.ServerTime;
		DateTime value = serverTime;
		if (!GameProgress.HasKey("cake_race_first_day", GameProgress.Location.Local, null))
		{
			GameProgress.SetString("cake_race_first_day", value.ToShortDateString(), GameProgress.Location.Local);
		}
		else
		{
			value = DateTime.Parse(GameProgress.GetString("cake_race_first_day", string.Empty, GameProgress.Location.Local, null));
		}
		TimeSpan timeSpan = serverTime.Subtract(value);
		DateTime value2 = serverTime;
		if (GameProgress.HasKey("cake_race_last_played", GameProgress.Location.Local, null))
		{
			value2 = DateTime.Parse(GameProgress.GetString("cake_race_last_played", DateTime.MinValue.ToShortDateString(), GameProgress.Location.Local, null));
		}
		GameProgress.SetString("cake_race_last_played", serverTime.ToShortDateString(), GameProgress.Location.Local);
		int num = GameProgress.GetInt("cake_race_days_played", 1, GameProgress.Location.Local, null);
		if (serverTime.Subtract(value2).TotalHours > 12.0)
		{
			GameProgress.SetInt("cake_race_days_played", ++num, GameProgress.Location.Local);
		}
		this.GenerateNewWeeklyTrackIndex();
		if (CakeRaceMenu.IsTutorial)
		{
			CakeRaceMenu.UseDefaultReplay = true;
			this.OnReplayFetched(null);
		}
		else
		{
			this.FindOpponent();
		}
	}

	private void FindOpponent()
	{
		if (this.HasWeeklyData())
		{
			Singleton<GuiManager>.Instance.enabled = false;
			this.SetInfoLabel("Searching for opponent");
			this.useLocalOpponent = OfflineCakeRace.Active;
			if (this.useLocalOpponent)
			{
				this.OnReplayFetched(null);
				return;
			}
			Singleton<PlayFabManager>.Instance.MatchMaking.FindOpponentReplay(this.GetWeeklyTrackIndex(), Singleton<PlayerProgress>.Instance.Level, this.GetSeasonHandicap(), new Action<string>(this.OnOpponentReplayFetched));
		}
		else
		{
			this.SetInfoLabel("Error fetching tracks");
			this.UpdateWeeklyTracks();
		}
	}

	private void OnOpponentReplayFetched(string replayJson)
	{
		if (string.IsNullOrEmpty(replayJson))
		{
			// fetchOpponentReplay failed or returned nothing. Keep the race
			// playable by building the opponent from the local baseline.
			this.useLocalOpponent = true;
		}
		this.OnReplayFetched(replayJson);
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
		if (!this.CanHandleServerResponse())
		{
			return;
		}
		if (CakeRaceMenu.UseDefaultReplay || string.IsNullOrEmpty(replayJson))
		{
			if (this.useLocalOpponent)
			{
				this.LoadOfflineReplay();
			}
			else
			{
				this.LoadDefaultReplay();
			}
		}
		else
		{
			UnityEngine.Debug.LogWarning("[OnReplayFetched]\n" + replayJson);
			Singleton<GuiManager>.Instance.enabled = true;
			CakeRaceReplay cakeRaceReplay = new CakeRaceReplay(replayJson);
			if (cakeRaceReplay.IsValid)
			{
				if (CakeRaceMenu.IsWeeklyTrack(this.currentWeeklyTrackIndex, cakeRaceReplay.UniqueIdentifier, false))
				{
					CakeRaceInfo? cakeRaceInfo;
					if (WPFMonoBehaviour.gameData.m_cakeRaceData.GetInfo(cakeRaceReplay.UniqueIdentifier, out cakeRaceInfo))
					{
						CakeRaceMode.OpponentReplay = cakeRaceReplay;
						this.SetInfoLabel("Opponent found");
						this.LoadCakeRaceLevel(cakeRaceInfo.Value);
					}
					else
					{
						this.SetInfoLabel("Opponent replay has unknown level");
						this.LoadDefaultReplay();
					}
				}
				else
				{
					this.SetInfoLabel("Opponent replay not from this week");
					this.LoadDefaultReplay();
				}
			}
			else
			{
				this.SetInfoLabel("Opponent replay is invalid");
				this.LoadDefaultReplay();
			}
		}
	}

	private void LoadOfflineReplay()
	{
		this.useLocalOpponent = false;
		CakeRaceMenu.UseDefaultReplay = false;
		bool handedOff = false;
		try
		{
			string[] tracks = CakeRaceMenu.WeeklyTrackIdentifiers;
			int trackIndex = this.GetWeeklyTrackIndex();
			if (tracks == null || trackIndex < 0 || trackIndex >= tracks.Length)
			{
				this.SetInfoLabel("Error fetching tracks");
				return;
			}
			CakeRaceInfo? info;
			if (!WPFMonoBehaviour.gameData.m_cakeRaceData.GetInfo(tracks[trackIndex], out info))
			{
				this.SetInfoLabel("Error 404 for track " + tracks[trackIndex]);
				return;
			}
			CakeRaceReplay replay = OfflineCakeRace.CreateReplay(info.Value, Singleton<PlayerProgress>.Instance.Level, this.GetSeasonHandicap());
			if (replay == null)
			{
				this.SetInfoLabel("Error generating offline opponent");
				// Restore input before handing off; a successful level load
				// turns the GUI off again for the race.
				Singleton<GuiManager>.Instance.enabled = true;
				handedOff = true;
				this.LoadDefaultReplay();
				return;
			}
			Singleton<GuiManager>.Instance.enabled = true;
			CakeRaceMode.OpponentReplay = replay;
			this.ShowNotice(OnlineNotice.OfflineLocaleKey);
			this.SetInfoLabel("Offline opponent found");
			handedOff = true;
			this.LoadCakeRaceLevel(info.Value);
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
		this.useLocalOpponent = false;
		CakeRaceMenu.UseDefaultReplay = false;
		CakeRaceInfo? cakeRaceInfo;
		if (WPFMonoBehaviour.gameData.m_cakeRaceData.GetInfo(CakeRaceMenu.WeeklyTrackIdentifiers[this.GetWeeklyTrackIndex()], out cakeRaceInfo))
		{
			CakeRaceMode.OpponentReplay = new CakeRaceReplay(cakeRaceInfo.Value.Replay);
			CakeRaceMode.OpponentReplay.SetPlayerLevel(Singleton<PlayerProgress>.Instance.Level);
			CakeRaceMode.OpponentReplay.SetPlayerName("Hogster");
			UnityEngine.Debug.LogWarning("[OnReplayFetched] DefaultOpponent\n" + cakeRaceInfo.Value.Replay);
			this.SetInfoLabel("Default Opponent found");
			this.LoadCakeRaceLevel(cakeRaceInfo.Value);
		}
		else
		{
			this.SetInfoLabel("Error 404 for track " + CakeRaceMenu.WeeklyTrackIdentifiers[this.GetWeeklyTrackIndex()]);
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
				this.SetInfoLabel("Replay not supported");
			}
		}
		else
		{
			this.SetInfoLabel("Level type not supported");
		}
	}

	private void UpdateWinCount()
	{
		if (CakeRaceMenu.WinCount >= 0)
		{
			this.SetWinCount(CakeRaceMenu.WinCount);
			return;
		}
		// Wins are counted locally now that nothing is uploaded. The server
		// statistic is only a fallback for a fresh install with no local wins
		// yet; it is never written back into GameProgress.
		int localWins = GameProgress.GetInt("cake_race_total_wins", -1, GameProgress.Location.Local, null);
		if (localWins >= 0)
		{
			this.SetWinCount(localWins);
		}
		else if (!OfflineCakeRace.Active && Singleton<PlayFabManager>.Instance.Initialized)
		{
			Singleton<PlayFabManager>.Instance.Leaderboard.GetScore(PlayFabLeaderboard.Leaderboard.CakeRaceWins, new Action<PlayFabRest.PlayerStatisticsResult>(this.OnWinCountSuccess), new Action<string>(this.OnWinCountError));
		}
		else
		{
			this.SetWinCount(0);
		}
	}

	private void OnWinCountSuccess(PlayFabRest.PlayerStatisticsResult result)
	{
		if (!this.CanHandleServerResponse())
		{
			return;
		}
		string value = PlayFabLeaderboard.Leaderboard.CakeRaceWins.ToString();
		foreach (PlayFabRest.StatisticValue statisticValue in result.Statistics)
		{
			if (statisticValue.StatisticName.Equals(value))
			{
				this.SetWinCount(statisticValue.Value);
				return;
			}
		}
		this.SetWinCount(0);
	}

	private void OnWinCountError(string error)
	{
		if (!this.CanHandleServerResponse())
		{
			return;
		}
		this.SetWinCount(0);
	}

	private void SetWinCount(int wins)
	{
		CakeRaceMenu.WinCount = wins;
		if (CakeRaceMenu.IsTutorial)
		{
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(this.winsLabelKey, null);
			TextMeshHelper.UpdateTextMeshes(this.winsLabel, string.Format(localeParameters.translation, CakeRaceMenu.WinCount), false);
			TextMeshHelper.Wrap(this.winsLabel, (!TextMeshHelper.UsesKanjiCharacters()) ? 1 : 6);
		}
		else
		{
			TextMeshHelper.UpdateTextMeshes(this.winsLabel, string.Empty, false);
		}
	}

	private void UpdateDaysLeft()
	{
		string arg = string.Format("{0}", this.SeasonDaysLeft());
		Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(this.daysLeftLabelKey, null);
		TextMeshHelper.UpdateTextMeshes(this.daysLeftLabel, string.Format(localeParameters.translation, arg), false);
		TextMeshHelper.Wrap(this.daysLeftLabel, 5);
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
		if (this.leaderboardDialogPrefab == null)
		{
			return;
		}
		if (this.leaderboardDialog == null)
		{
			GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(this.leaderboardDialogPrefab, 15f * Vector3.back + Vector3.down, Quaternion.identity);
			this.leaderboardDialog = gameObject.GetComponent<LeaderboardDialog>();
		}
		this.leaderboardDialog.Open();
		if (!GameProgress.GetBool("leaderboard_opened", false, GameProgress.Location.Local, null))
		{
			GameProgress.SetBool("leaderboard_opened", true, GameProgress.Location.Local);
			Transform transform = this.leaderboardButton.transform.Find("NewContentTag");
			transform.gameObject.SetActive(false);
		}
	}

	public static int GetTrackIndex(string uniqueIdentifier, bool ignoreTutorial = false)
	{
		string[] array = CakeRaceMenu.WeeklyTrackIdentifiers;
		if (ignoreTutorial)
		{
			if (CakeRaceMenu.AllSeasonTracks == null || !CakeRaceMenu.AllSeasonTracks.ContainsKey(CakeRaceMenu.CurrentSeasonIndex))
			{
				return -1;
			}
			array = CakeRaceMenu.AllSeasonTracks[CakeRaceMenu.CurrentSeasonIndex].ToArray();
		}
		if (array != null && array.Length > 0)
		{
			for (int i = 0; i < array.Length; i++)
			{
				if (array[i] != null && array[i].Equals(uniqueIdentifier))
				{
					return i;
				}
			}
		}
		return -1;
	}

	private void ShowNotice(string localeKey)
	{
		if (this.notice != null && this.noticeKey == localeKey)
		{
			return;
		}
		if (this.notice != null)
		{
			UnityEngine.Object.Destroy(this.notice.gameObject);
			this.notice = null;
		}
		if (this.daysLeftLabel == null || this.daysLeftLabel.Length == 0)
		{
			return;
		}
		// Centred above the StartRace button, not under the small days-left
		// banner at the left edge. The offline line is longer, so it uses a
		// slightly smaller scale than the read-only line.
		Vector3 position = new Vector3(0f, -2.1f, -10f);
		Transform startRace = base.transform.Find("StartRace");
		if (startRace != null)
		{
			position = startRace.localPosition + new Vector3(0f, 1.55f, 0f);
		}
		float scale = (localeKey == OnlineNotice.LocaleKey) ? 0.36f : 0.32f;
		this.notice = OnlineNotice.Add(this.daysLeftLabel[0], base.transform, position, new Vector3(scale, scale, 1f), localeKey);
		this.noticeKey = localeKey;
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
	private TextMesh[] infoLabel;

	[SerializeField]
	private TextMesh[] daysLeftLabel;

	[SerializeField]
	private string daysLeftLabelKey;

	[SerializeField]
	private TextMesh[] winsLabel;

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

	private TextMesh notice;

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

	private const string GAMEPROGRESS_SHOW_CUP_ANIMATION = "cake_race_show_cup_animation";

	public const string GAMEPROGRESS_GOLD_TROPHIES_WON = "cake_race_gold_trophies_won";

	public const string GAMEPROGRESS_SILVER_TROPHIES_WON = "cake_race_silver_trophies_won";

	public const string GAMEPROGRESS_BRONZE_TROPHIES_WON = "cake_race_bronze_trophies_won";

	public const string GAMEPROGRESS_CAKE_RACE_COINS_WON = "cake_race_coins_won";

	private const string CAKE_RACE_REWARDED_WEEK_KEY = "cake_race_rewarded_week";

	public const string GAMEPROGRESS_CAKE_RACE_HIGHEST_RANK = "cake_race_highest_rank";

	private const string WEEKLY_CAKE_RACE_TRACKS_KEY = "weekly_cake_race_tracks";

	private const string WEEKLY_CAKE_RACE_OFFSET_KEY = "week_offset";

	private const string CAKE_RACE_KEY = "cake_race";

	private const string CAKE_RACE_CUP_REQUIREMENTS = "cake_race_cup_requirements";

	private const string CAKE_RACE_CUP_SNOUT_REWARDS = "cake_race_cup_snout_rewards";

	private const string CAKE_RACE_CUP_REWARD_MULTIPLIERS = "cake_race_cup_reward_multipliers";

	private const string CAKE_RACE_CUP_CRATE_REWARDS = "cake_race_cup_crate_rewards";
}
