using System;
using TMPro;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.CakeRace;
using UnityEngine;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using GridLayout = RiseAndSwine.Ui.GridLayout;

namespace RiseAndSwine.Online
{
	public class LeaderboardDialog : TextDialog
	{
		public bool ShowingCupAnimation
		{
			get
			{
				return showingCupAnimationPhase >= 0;
			}
		}

		protected override void OnEnable()
		{
			base.OnEnable();
			if (titleLabel == null)
			{
				Transform titleTransform = dialogRoot.transform.Find("Title/Label");
				if (titleTransform != null)
				{
					titleLabel = titleTransform.GetComponentsInChildren<TMP_Text>();
					WorldText.DisableRichText(titleLabel);
				}
			}
			Transform containerTransform = dialogRoot.transform.Find("ListContainer");
			leaderboardListScroller = containerTransform.GetComponent<VerticalScroller>();
			Transform singleRanksGridTransform = dialogRoot.transform.Find("ListContainer/SingleRankGrid");
			if (singleRanksGridTransform != null)
			{
				singleRanksGrid = singleRanksGridTransform.GetComponent<GridLayout>();
			}
			Transform gridTransform = dialogRoot.transform.Find("ListContainer/Top50Grid");
			if (gridTransform != null)
			{
				top50Grid = gridTransform.GetComponent<GridLayout>();
			}
			if (leaderboardEntries == null)
			{
				DecreaseLeaderboardScrollerHeight(top50Grid.VerticalGap);
				leaderboardEntries = new Dictionary<int, LeaderboardEntry>();
				if (singleRanks != null)
				{
					int singleRankCount = singleRanks.Length;
				}
				for (int entryIndex = 0; entryIndex < TotalEntryCount(); entryIndex++)
				{
					string entryName = string.Format("{0:0000}", entryIndex);
					GameObject entryObject = Instantiate<GameObject>((entryIndex < 50) ? entryPrefab : singleEntryPrefab);
					entryObject.transform.parent = ((entryIndex < 50) ? top50Grid.transform : singleRanksGrid.transform);
					entryObject.transform.SetAsLastSibling();
					entryObject.name = entryName;
					LeaderboardEntry entry = entryObject.transform.GetComponent<LeaderboardEntry>();
					entry.Init(this);
					entry.ParentGrid = ((entryIndex < 50) ? top50Grid : singleRanksGrid);
					leaderboardEntries.Add(entryIndex, entry);
					if (gridTransform != null)
					{
						VerticalScrollButton scrollButton = entryObject.transform.GetComponent<VerticalScrollButton>();
						scrollButton.SetScroller(leaderboardListScroller);
					}
				}
			}
			UpdateGridLayout();
			if (playerInfo == null)
			{
				containerTransform = dialogRoot.transform.Find("PlayerInfoContainer");
				VerticalScroller playerInfoScroller = containerTransform.GetComponent<VerticalScroller>();
				gridTransform = containerTransform.Find("ReplayGrid");
				if (gridTransform != null)
				{
					replayGrid = gridTransform.GetComponent<GridLayout>();
				}
				playerInfo = containerTransform.gameObject.AddComponent<LeaderboardPlayerInfo>();
				for (int replayIndex = 0; replayIndex < 7; replayIndex++)
				{
					string replayName = string.Format("{0:0000}", replayIndex);
					GameObject replayObject = Instantiate<GameObject>(cakeRaceReplayEntryPrefab);
					replayObject.transform.parent = replayGrid.transform;
					replayObject.transform.SetAsLastSibling();
					replayObject.name = replayName;
					CakeRaceReplayEntry replayEntry = replayObject.transform.GetComponent<CakeRaceReplayEntry>();
					replayEntry.SetDialog(this);
					playerInfo.AddCakeRaceReplayEntry(replayIndex, replayEntry);
					if (replayGrid != null && replayIndex > 0)
					{
						playerInfoScroller.AddHeight(replayGrid.VerticalGap);
					}
				}
			}
			replayGrid.UpdateLayout();
			if (cupInfo == null)
			{
				containerTransform = dialogRoot.transform.Find("CupInfoContainer");
				cupInfo = containerTransform.gameObject.AddComponent<LeaderboardCupInfo>();
				cupInfo.Init(this);
			}
			StartCoroutine(FetchLeaderboard());
			SetTitle(GetCupAndSeasonTitle());
			UpdateDaysLeft();
			if (readOnlyNotice == null && daysLeftTextMesh != null && daysLeftTextMesh.Length > 0)
			{
				// A centred line just under the title banner and its days-left
				// label, above the list container.
				TMP_Text anchor = daysLeftTextMesh[0];
				readOnlyNotice = OnlineNotice.Add(anchor, anchor.transform.parent, new Vector3(0f, -2.6f, -0.1f), anchor.transform.localScale);
			}
			EventManager.Connect(new EventManager.OnEvent<UIEvent>(OnReceivedUIEvent));
		}

		private IEnumerator FetchLeaderboard()
		{
			ChangeView(LeaderboardDialog.LeaderboardView.Loading, string.Empty);
			loadingView = LeaderboardDialog.LeaderboardView.List;
			currentLeaderboard = null;
			currentPlayerLeaderboard = null;
			leaderboardFailed = false;
			Singleton<PlayFabManager>.Instance.Leaderboard.GetLeaderboard(CakeRaceMenu.GetCurrentLeaderboardCup(), new Action<PlayFabRest.LeaderboardResult>(OnTopLeaderboardResult), new Action<string>(OnLeaderboardError), false, 0, topRanks);
			Singleton<PlayFabManager>.Instance.Leaderboard.GetLeaderboardAroundPlayer(CakeRaceMenu.GetCurrentLeaderboardCup(), new Action<PlayFabRest.LeaderboardResult>(OnPlayerLeaderboardResult), new Action<string>(OnLeaderboardError), false, 1);
			while (!leaderboardFailed && (currentLeaderboard == null || currentPlayerLeaderboard == null))
			{
				yield return null;
			}
			if (leaderboardFailed)
			{
				yield break;
			}
			if (currentView == LeaderboardDialog.LeaderboardView.Loading && loadingView == LeaderboardDialog.LeaderboardView.List)
			{
				UpdateLeaderboard(currentLeaderboard, currentPlayerLeaderboard);
			}
			yield break;
		}

		protected override void OnDisable()
		{
			base.OnDisable();
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(OnReceivedUIEvent));
		}

		public new void Close()
		{
			if (showingCupAnimationPhase == 0)
			{
				return;
			}
			if (showingCupAnimationPhase == 1 || currentView == LeaderboardDialog.LeaderboardView.List || loadingView == LeaderboardDialog.LeaderboardView.List || currentView == LeaderboardDialog.LeaderboardView.Error)
			{
				showingCupAnimationPhase = -1;
				base.Close();
			}
			else if (currentView == LeaderboardDialog.LeaderboardView.PlayerInfo || currentView == LeaderboardDialog.LeaderboardView.CupInfo)
			{
				ChangeView(LeaderboardDialog.LeaderboardView.List, GetCupAndSeasonTitle());
			}
			else
			{
				ChangeView(previousView, previousTitle);
			}
		}

		private void OnReceivedUIEvent(UIEvent data)
		{
			switch (data.type)
			{
				case UIEvent.Type.OpenedLootWheel:
				case UIEvent.Type.OpenedSnoutCoinShop:
					Hide();
					break;
				case UIEvent.Type.ClosedLootWheel:
					if (!Singleton<ShopManager>.Instance.IsShopPageOpened())
					{
						Show();
					}
					break;
				case UIEvent.Type.ClosedSnoutCoinShop:
					if (!LootWheelPopup.DialogOpen)
					{
						Show();
					}
					break;
			}
		}

		private void SetTitle(string title)
		{
			TextMeshHelper.UpdateTextMeshes(titleLabel, title, false);
		}

		private string GetCupAndSeasonTitle()
		{
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve("LEADERBOARDS_TITLE", null);
			Localizer.LocaleParameters cupNameParameters = Singleton<Localizer>.Instance.Resolve(string.Format("CUP_{0:00}_NAME", (int)CakeRaceMenu.GetCurrentLeaderboardCup()), null);
			return string.Format(localeParameters.translation, cupNameParameters.translation, CakeRaceMenu.CurrentCakeRaceWeek());
		}

		private int TotalEntryCount()
		{
			int singleRankCount = 0;
			if (singleRanks != null)
			{
				singleRankCount = singleRanks.Length;
			}
			return topRanks + singleRankCount + 1;
		}

		private int HighestRankEntry()
		{
			if (singleRanks != null && singleRanks.Length > 0)
			{
				return singleRanks[singleRanks.Length - 1];
			}
			return topRanks;
		}

		private void ChangeView(LeaderboardView newView, string newTitle = "")
		{
			UnityEngine.Debug.LogWarning("[LeaderboardDialog] ChangeView(" + newView.ToString() + ")");
			loadingView = LeaderboardDialog.LeaderboardView.Loading;
			previousTitle = currentTitle;
			previousView = currentView;
			if (!string.IsNullOrEmpty(newTitle))
			{
				currentTitle = newTitle;
			}
			currentView = newView;
			if (viewContainers == null)
			{
				return;
			}
			int viewIndex = (int)currentView;
			for (int containerIndex = 0; containerIndex < viewContainers.Length; containerIndex++)
			{
				if (viewContainers[containerIndex] != null)
				{
					viewContainers[containerIndex].SetActive(viewIndex == containerIndex);
				}
			}
			if (!string.IsNullOrEmpty(newTitle))
			{
				SetTitle(newTitle);
			}
			cupButton.SetActive(currentView != LeaderboardDialog.LeaderboardView.CupInfo && currentView != LeaderboardDialog.LeaderboardView.Loading);
		}

		private int GetKeyFromIndex(int index)
		{
			if (index < 0)
			{
				return TotalEntryCount() - 1;
			}
			if (index < topRanks)
			{
				return index;
			}
			int singleRankIndex = index - topRanks;
			if (singleRanks != null && singleRankIndex >= 0 && singleRankIndex < singleRanks.Length)
			{
				return singleRanks[singleRankIndex];
			}
			return -1;
		}

		private int GetIndexFromRank(int rank)
		{
			if (rank <= topRanks)
			{
				return rank - 1;
			}
			if (singleRanks != null && singleRanks.Length > 0)
			{
				for (int singleRankIndex = 0; singleRankIndex < singleRanks.Length; singleRankIndex++)
				{
					if (rank == singleRanks[singleRankIndex])
					{
						return topRanks + singleRankIndex;
					}
				}
			}
			return -1;
		}

		public void IncreaseLeaderboardScrollerHeight(float value)
		{
			leaderboardListScroller.AddHeight(value);
		}

		public void DecreaseLeaderboardScrollerHeight(float value)
		{
			leaderboardListScroller.AddHeight(-value);
		}

		private void UpdateLeaderboard(List<PlayFabRest.LeaderboardEntry> leaderboard, List<PlayFabRest.LeaderboardEntry> player)
		{
			if ((entryPrefab == null || top50Grid == null || singleRanks == null) && !ShowingCupAnimation)
			{
				ChangeView(LeaderboardDialog.LeaderboardView.Error, string.Empty);
			}
			localPlayerRank = ((player.Count <= 0) ? -1 : ((player[0].StatValue <= 0) ? -1 : player[0].Position));
			LeaderboardEntry playerEntry = null;
			for (int rankIndex = 0; rankIndex < topRanks; rankIndex++)
			{
				int entryKey = GetKeyFromIndex(rankIndex);
				if (leaderboardEntries.ContainsKey(entryKey))
				{
					if (rankIndex < leaderboard.Count)
					{
						if (HatchManager.CurrentPlayer.PlayFabID.Equals(leaderboard[rankIndex].PlayFabId))
						{
							playerEntry = leaderboardEntries[entryKey];
						}
						leaderboardEntries[entryKey].SetInfo(leaderboard[rankIndex].PlayFabId, GetEntryDisplayName(leaderboard[rankIndex]), leaderboard[rankIndex].StatValue, leaderboard[rankIndex].Position);
					}
					else
					{
						leaderboardEntries[entryKey].SetInfo(string.Empty, "- empty -", 0, rankIndex);
					}
					leaderboardEntries[entryKey].SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), rankIndex + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), rankIndex + 1));
				}
			}
			for (int singleRankPosition = 0; singleRankPosition < singleRanks.Length; singleRankPosition++)
			{
				int singleRankKey = GetIndexFromRank(singleRanks[singleRankPosition]);
				if (leaderboardEntries.ContainsKey(singleRankKey))
				{
					leaderboardEntries[singleRankKey].SetInfo(string.Empty, "- empty -", 0, singleRanks[singleRankPosition]);
				}
			}
			for (int singleRankPosition = 0; singleRankPosition < singleRanks.Length; singleRankPosition++)
			{
				if (localPlayerRank <= topRanks && localPlayerRank >= 0)
				{
					break;
				}
				int singleRankKey = GetIndexFromRank(singleRanks[singleRankPosition]);
				int rank = singleRanks[singleRankPosition] - 1;
				if (leaderboardEntries.ContainsKey(singleRankKey))
				{
					if (localPlayerRank <= rank && localPlayerRank >= 0)
					{
						playerEntry = leaderboardEntries[singleRankKey];
						playerEntry.SetInfo(player[0].PlayFabId, GetEntryDisplayName(player[0]), player[0].StatValue, localPlayerRank);
						playerEntry.SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), localPlayerRank + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), localPlayerRank + 1));
						break;
					}
					if (rank < leaderboard.Count)
					{
						leaderboardEntries[singleRankKey].SetInfo(leaderboard[rank].PlayFabId, GetEntryDisplayName(leaderboard[rank]), leaderboard[rank].StatValue, rank);
						leaderboardEntries[singleRankKey].SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), rank + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), rank + 1));
					}
				}
			}
			if (localPlayerRank < 0)
			{
				int lastEntryKey = GetKeyFromIndex((leaderboard.Count > 0) ? -1 : 0);
				playerEntry = leaderboardEntries[lastEntryKey];
				playerEntry.SetInfo(HatchManager.CurrentPlayer.PlayFabID, HatchManager.CurrentPlayer.PlayFabDisplayName, 0, -1);
				playerEntry.SetRewards(LootCrateType.None, 0);
			}
			else if (localPlayerRank >= HighestRankEntry())
			{
				int playerEntryKey = GetKeyFromIndex(-1);
				playerEntry = leaderboardEntries[playerEntryKey];
				playerEntry.SetInfo(player[0].PlayFabId, GetEntryDisplayName(player[0]), player[0].StatValue, localPlayerRank);
				playerEntry.SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), localPlayerRank + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), localPlayerRank + 1));
			}
			else
			{
				int emptyEntryKey = GetKeyFromIndex(-1);
				leaderboardEntries[emptyEntryKey].SetInfo(string.Empty, "- empty -", 0, -1);
			}
			if (!ShowingCupAnimation)
			{
				ChangeView(LeaderboardDialog.LeaderboardView.List, string.Empty);
			}
			UpdateGridLayout();
			PositionLeaderboard(playerEntry);
		}

		private string GetEntryDisplayName(PlayFabRest.LeaderboardEntry entry)
		{
			if (!string.IsNullOrEmpty(entry.DisplayName))
			{
				return entry.DisplayName;
			}
			// This fork never sets a server display name, so its own leaderboard
			// entries come back without one. Show the locally generated name.
			if (entry.PlayFabId == HatchManager.CurrentPlayer.PlayFabID)
			{
				return HatchManager.CurrentPlayer.PlayFabDisplayName;
			}
			return string.Empty;
		}

		private void UpdateGridLayout()
		{
			top50Grid.UpdateLayout();
			singleRanksGrid.UpdateLayout();
			Transform lastActiveChild = null;
			for (int childIndex = 0; childIndex < top50Grid.transform.childCount; childIndex++)
			{
				Transform child = top50Grid.transform.GetChild(childIndex);
				if (child.gameObject.activeSelf)
				{
					lastActiveChild = child;
				}
			}
			if (lastActiveChild != null)
			{
				singleRanksGrid.transform.position = lastActiveChild.transform.position + Vector3.down * singleRanksGrid.VerticalGap;
			}
		}

		private void PositionLeaderboard(LeaderboardEntry target)
		{
			if (target == null)
			{
				return;
			}
			Transform lastActiveChild = null;
			for (int childIndex = 0; childIndex < top50Grid.transform.childCount; childIndex++)
			{
				Transform child = top50Grid.transform.GetChild(childIndex);
				if (child.gameObject.activeSelf)
				{
					lastActiveChild = child;
				}
			}
			if (lastActiveChild == null)
			{
				return;
			}
			float verticalPosition = leaderboardListScroller.UpperBound;
			Transform targetTransform = target.transform;
			verticalPosition -= targetTransform.localPosition.y;
			verticalPosition -= (Mathf.Abs(leaderboardListScroller.UpperBound) + Mathf.Abs(leaderboardListScroller.LowerBound)) / 2f;
			singleRanksGrid.transform.position = lastActiveChild.transform.position + Vector3.down * singleRanksGrid.VerticalGap;
			if (targetTransform.parent == singleRanksGrid.transform)
			{
				verticalPosition -= lastActiveChild.transform.localPosition.y + singleRanksGrid.VerticalGap;
			}
			verticalPosition = Mathf.Clamp(verticalPosition, leaderboardListScroller.UpperBound, leaderboardListScroller.LowerBound + leaderboardListScroller.TotalHeight);
			top50Grid.transform.localPosition = new Vector3(0f, verticalPosition);
			singleRanksGrid.transform.position = lastActiveChild.transform.position + Vector3.down * singleRanksGrid.VerticalGap;
		}

		private void OnTopLeaderboardResult(PlayFabRest.LeaderboardResult result)
		{
			currentLeaderboard = result.Leaderboard;
		}

		private void OnPlayerLeaderboardResult(PlayFabRest.LeaderboardResult result)
		{
			currentPlayerLeaderboard = result.Leaderboard;
		}

		private void OnLeaderboardError(string error)
		{
			leaderboardFailed = true;
			if (currentView == LeaderboardDialog.LeaderboardView.Loading && loadingView == LeaderboardDialog.LeaderboardView.List)
			{
				ChangeView(LeaderboardDialog.LeaderboardView.Error, string.Empty);
			}
		}

		public void ShowPlayerInfo(string playerName, int playerScore, int playerRank, string playfabID)
		{
			string[] nameParts = playerName.Split(new char[]
			{
				'|'
			});
			ChangeView(LeaderboardDialog.LeaderboardView.Loading, nameParts[0]);
			loadingView = LeaderboardDialog.LeaderboardView.PlayerInfo;
			playerInfo.SetRankScoreInfo(playerRank + 1, playerScore, playfabID.Equals(HatchManager.CurrentPlayer.PlayFabID));
			playerInfo.SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), playerRank + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), playerRank + 1));
			if (playfabID.Equals(HatchManager.CurrentPlayer.PlayFabID))
			{
				// This fork does not upload replays, so the server copy of our own
				// tracks is stale or absent. Show the local personal bests instead.
				UpdatePlayerInfo(GetLocalReplays());
				return;
			}
			Singleton<PlayFabManager>.Instance.Users.GetUserReplays(playfabID, new Action<Dictionary<string, string>>(OnPlayerInfoResult), new Action<string>(OnPlayerInfoError));
		}

		private Dictionary<string, string> GetLocalReplays()
		{
			Dictionary<string, string> replays = new Dictionary<string, string>();
			for (int trackIndex = 0; trackIndex < 7; trackIndex++)
			{
				string progressKey = string.Format("cake_race_track_{0}_pb_replay", trackIndex);
				if (GameProgress.HasKey(progressKey, GameProgress.Location.Local, null))
				{
					replays[string.Format("replay_track_{0}", trackIndex)] = GameProgress.GetString(progressKey, string.Empty, GameProgress.Location.Local, null);
				}
			}
			return replays;
		}

		private void UpdatePlayerInfo(Dictionary<string, string> replayData)
		{
			if (replayData == null)
			{
				ChangeView(LeaderboardDialog.LeaderboardView.List, string.Empty);
				return;
			}
			for (int trackIndex = 0; trackIndex < playerInfo.CakeRaceReplayCount; trackIndex++)
			{
				string replayKey = string.Format("replay_track_{0}", trackIndex);
				if (replayData.ContainsKey(replayKey))
				{
					CakeRaceReplay replay = new CakeRaceReplay(replayData[replayKey]);
					UnityEngine.Debug.LogWarning(string.Concat(new string[]
					{
						"[UpdatePlayerInfo] replay [",
						replayKey,
						"][",
						replayData[replayKey],
						"]"
					}));
					playerInfo.UpdateReplayEntry(trackIndex, (!CakeRaceMenu.IsWeeklyTrack(trackIndex, replay.UniqueIdentifier, true)) ? null : replay);
				}
				else
				{
					playerInfo.UpdateReplayEntry(trackIndex, null);
				}
			}
			ChangeView(LeaderboardDialog.LeaderboardView.PlayerInfo, string.Empty);
		}

		private void OnPlayerInfoResult(Dictionary<string, string> result)
		{
			if (currentView == LeaderboardDialog.LeaderboardView.Loading && loadingView == LeaderboardDialog.LeaderboardView.PlayerInfo)
			{
				UpdatePlayerInfo(result);
			}
		}

		private void OnPlayerInfoError(string error)
		{
			if (currentView == LeaderboardDialog.LeaderboardView.Loading && loadingView == LeaderboardDialog.LeaderboardView.PlayerInfo)
			{
				UpdatePlayerInfo(null);
			}
		}

		private void UpdateDaysLeft()
		{
			string daysLeft = string.Format("{0}", SeasonDaysLeft());
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(daysLeftKey, null);
			TextMeshHelper.UpdateTextMeshes(daysLeftTextMesh, string.Format(localeParameters.translation, daysLeft), false);
		}

		private int SeasonDaysLeft()
		{
			return (0 - Singleton<TimeManager>.Instance.ServerTime.DayOfWeek + 7) % 7;
		}

		public void OpenCupView()
		{
			ChangeView(LeaderboardDialog.LeaderboardView.CupInfo, GetCakeRaceCupsTitle());
		}

		public void ShowCupAnimation(int cupIndex)
		{
			showingCupAnimationPhase = 0;
			OpenCupView();
			cupInfo.ShowCupAnimation(cupIndex, delegate
			{
				showingCupAnimationPhase = 1;
			});
		}

		private string GetCakeRaceCupsTitle()
		{
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve("CR_CUP_TITLE", null);
			return localeParameters.translation;
		}

		[SerializeField]
		private GameObject entryPrefab;

		[SerializeField]
		private GameObject singleEntryPrefab;

		[SerializeField]
		private GameObject cakeRaceReplayEntryPrefab;

		[SerializeField]
		private GameObject[] viewContainers;

		[SerializeField]
		private GameObject cupButton;

		[SerializeField]
		private TMP_Text[] daysLeftTextMesh;

		private TMP_Text readOnlyNotice;

		[SerializeField]
		private string daysLeftKey;

		[SerializeField]
		private int topRanks = 50;

		[SerializeField]
		private int[] singleRanks;

		private GridLayout top50Grid;

		private GridLayout singleRanksGrid;

		private GridLayout replayGrid;

		private string previousTitle = string.Empty;

		private string currentTitle = string.Empty;

		private LeaderboardView previousView = LeaderboardDialog.LeaderboardView.List;

		private LeaderboardView currentView = LeaderboardDialog.LeaderboardView.List;

		private LeaderboardView loadingView = LeaderboardDialog.LeaderboardView.List;

		private Dictionary<int, LeaderboardEntry> leaderboardEntries;

		private Dictionary<int, CakeRaceReplayEntry> cakeRaceReplayEntries;

		private LeaderboardPlayerInfo playerInfo;

		private LeaderboardCupInfo cupInfo;

		private int fetchingSingleLeaderboardEntryPosition = -1;

		private TMP_Text[] titleLabel;

		private int showingCupAnimationPhase = -1;

		private int localPlayerRank = -1;

		private VerticalScroller leaderboardListScroller;

		private List<PlayFabRest.LeaderboardEntry> currentLeaderboard;

		private List<PlayFabRest.LeaderboardEntry> currentPlayerLeaderboard;

		private bool leaderboardFailed;

		private bool snoutCoinShopChangedToCupView;

		private enum LeaderboardView
		{
			Error,
			Loading,
			List,
			PlayerInfo,
			CupInfo
		}
	}
}
