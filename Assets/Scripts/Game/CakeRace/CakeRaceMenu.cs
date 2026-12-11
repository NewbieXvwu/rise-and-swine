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
		// The tutorial ends after this many total wins.
		private const int TutorialWinCount = 3;

		// Kanji needs a wider wrap than Latin text in the wins label.
		private const int KanjiWrapLength = 6;

		// The leaderboard dialog opens this far back, and the notice sits above
		// the StartRace button (or at this default spot when there is none).
		private const float DialogDepth = 15f;
		private const float DefaultNoticeY = -2.1f;
		private const float DefaultNoticeZ = -10f;
		private const float NoticeButtonOffsetY = 1.55f;

		// The offline notice is longer than the read-only one, so it is scaled
		// down less.
		private const float OnlineNoticeScale = 0.36f;
		private const float DefaultNoticeScale = 0.32f;

		// Serialized default for the sky's cloud speed.
		private const float DefaultCloudSpeed = 0.1f;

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
				return GameProgress.GetInt(ProgressKeys.CakeRaceTotalWins, 0, GameProgress.Location.Local, null) < TutorialWinCount;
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
				TextMeshHelper.Wrap(winsLabel, (!TextMeshHelper.UsesKanjiCharacters()) ? 1 : KanjiWrapLength);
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
				GameObject dialogObject = Instantiate<GameObject>(leaderboardDialogPrefab, DialogDepth * Vector3.back + Vector3.down, Quaternion.identity);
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
			Vector3 position = new Vector3(0f, DefaultNoticeY, DefaultNoticeZ);
			Transform startRaceButton = transform.Find("StartRace");
			if (startRaceButton != null)
			{
				position = startRaceButton.localPosition + new Vector3(0f, NoticeButtonOffsetY, 0f);
			}
			float noticeScale = (localeKey == OnlineNotice.LocaleKey) ? OnlineNoticeScale : DefaultNoticeScale;
			notice = OnlineNotice.Add(daysLeftLabel[0], transform, position, new Vector3(noticeScale, noticeScale, 1f), localeKey);
			noticeKey = localeKey;
		}

		[SerializeField]
		private Color skyColor;

		[SerializeField]
		private MeshRenderer cloudRenderer;

		[SerializeField]
		private float cloudSpeed = DefaultCloudSpeed;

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
