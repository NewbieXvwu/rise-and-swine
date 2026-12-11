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
	public partial class CakeRaceMenu : WPFMonoBehaviour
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
				return GameProgress.GetInt(ProgressKeys.CakeRaceTotalWins, 0, GameProgress.Location.Local, null) < 3;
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
			EventManager.Connect(this, new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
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
			if (!GameProgress.GetBool(ProgressKeys.CakeRaceUnlockShown, false, GameProgress.Location.Local, null))
			{
				GameProgress.SetBool(ProgressKeys.CakeRaceUnlockShown, true, GameProgress.Location.Local);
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
				bool leaderboardOpened = GameProgress.GetBool(ProgressKeys.LeaderboardOpened, false, GameProgress.Location.Local, null);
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

		private void OnDialogClosed()
		{
			TryToShowCupEndAnimation(false);
			TryToUnlockCakeRaceLockScreen();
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
			if (!GameProgress.HasKey(ProgressKeys.CakeRaceFirstDay, GameProgress.Location.Local, null))
			{
				GameProgress.SetString(ProgressKeys.CakeRaceFirstDay, firstPlayedDay.ToShortDateString(), GameProgress.Location.Local);
			}
			else
			{
				firstPlayedDay = DateTime.Parse(GameProgress.GetString(ProgressKeys.CakeRaceFirstDay, string.Empty, GameProgress.Location.Local, null));
			}
			TimeSpan daysSinceFirstPlay = serverTime.Subtract(firstPlayedDay);
			DateTime lastPlayedDay = serverTime;
			if (GameProgress.HasKey(ProgressKeys.CakeRaceLastPlayed, GameProgress.Location.Local, null))
			{
				lastPlayedDay = DateTime.Parse(GameProgress.GetString(ProgressKeys.CakeRaceLastPlayed, DateTime.MinValue.ToShortDateString(), GameProgress.Location.Local, null));
			}
			GameProgress.SetString(ProgressKeys.CakeRaceLastPlayed, serverTime.ToShortDateString(), GameProgress.Location.Local);
			int daysPlayed = GameProgress.GetInt(ProgressKeys.CakeRaceDaysPlayed, 1, GameProgress.Location.Local, null);
			if (serverTime.Subtract(lastPlayedDay).TotalHours > 12.0)
			{
				GameProgress.SetInt(ProgressKeys.CakeRaceDaysPlayed, ++daysPlayed, GameProgress.Location.Local);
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
			int wins = GameProgress.GetInt(ProgressKeys.CakeRaceSeasonWins(currentSeasonID), 0, GameProgress.Location.Local, null);
			int losses = GameProgress.GetInt(ProgressKeys.CakeRaceSeasonLosses(currentSeasonID), 0, GameProgress.Location.Local, null);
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
			int localWins = GameProgress.GetInt(ProgressKeys.CakeRaceTotalWins, -1, GameProgress.Location.Local, null);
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
			if (!GameProgress.GetBool(ProgressKeys.LeaderboardOpened, false, GameProgress.Location.Local, null))
			{
				GameProgress.SetBool(ProgressKeys.LeaderboardOpened, true, GameProgress.Location.Local);
				Transform transform = leaderboardButton.transform.Find("NewContentTag");
				transform.gameObject.SetActive(false);
			}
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

	}
}
