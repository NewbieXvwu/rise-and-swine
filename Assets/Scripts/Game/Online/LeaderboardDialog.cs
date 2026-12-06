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
				Transform transform = dialogRoot.transform.Find("Title/Label");
				if (transform != null)
				{
					titleLabel = transform.GetComponentsInChildren<TMP_Text>();
					WorldText.DisableRichText(titleLabel);
				}
			}
			Transform transform2 = dialogRoot.transform.Find("ListContainer");
			leaderboardListScroller = transform2.GetComponent<VerticalScroller>();
			Transform transform3 = dialogRoot.transform.Find("ListContainer/SingleRankGrid");
			if (transform3 != null)
			{
				singleRanksGrid = transform3.GetComponent<GridLayout>();
			}
			Transform transform4 = dialogRoot.transform.Find("ListContainer/Top50Grid");
			if (transform4 != null)
			{
				top50Grid = transform4.GetComponent<GridLayout>();
			}
			if (leaderboardEntries == null)
			{
				DecreaseLeaderboardScrollerHeight(top50Grid.VerticalGap);
				leaderboardEntries = new Dictionary<int, LeaderboardEntry>();
				if (singleRanks != null)
				{
					int num = singleRanks.Length;
				}
				for (int i = 0; i < TotalEntryCount(); i++)
				{
					string name = string.Format("{0:0000}", i);
					GameObject gameObject = Instantiate<GameObject>((i < 50) ? entryPrefab : singleEntryPrefab);
					gameObject.transform.parent = ((i < 50) ? top50Grid.transform : singleRanksGrid.transform);
					gameObject.transform.SetAsLastSibling();
					gameObject.name = name;
					LeaderboardEntry component = gameObject.transform.GetComponent<LeaderboardEntry>();
					component.Init(this);
					component.ParentGrid = ((i < 50) ? top50Grid : singleRanksGrid);
					leaderboardEntries.Add(i, component);
					if (transform4 != null)
					{
						VerticalScrollButton component2 = gameObject.transform.GetComponent<VerticalScrollButton>();
						component2.SetScroller(leaderboardListScroller);
					}
				}
			}
			UpdateGridLayout();
			if (playerInfo == null)
			{
				transform2 = dialogRoot.transform.Find("PlayerInfoContainer");
				VerticalScroller component3 = transform2.GetComponent<VerticalScroller>();
				transform4 = transform2.Find("ReplayGrid");
				if (transform4 != null)
				{
					replayGrid = transform4.GetComponent<GridLayout>();
				}
				playerInfo = transform2.gameObject.AddComponent<LeaderboardPlayerInfo>();
				for (int j = 0; j < 7; j++)
				{
					string name2 = string.Format("{0:0000}", j);
					GameObject gameObject2 = Instantiate<GameObject>(cakeRaceReplayEntryPrefab);
					gameObject2.transform.parent = replayGrid.transform;
					gameObject2.transform.SetAsLastSibling();
					gameObject2.name = name2;
					CakeRaceReplayEntry component4 = gameObject2.transform.GetComponent<CakeRaceReplayEntry>();
					component4.SetDialog(this);
					playerInfo.AddCakeRaceReplayEntry(j, component4);
					if (replayGrid != null && j > 0)
					{
						component3.AddHeight(replayGrid.VerticalGap);
					}
				}
			}
			replayGrid.UpdateLayout();
			if (cupInfo == null)
			{
				transform2 = dialogRoot.transform.Find("CupInfoContainer");
				cupInfo = transform2.gameObject.AddComponent<LeaderboardCupInfo>();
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
			Localizer.LocaleParameters localeParameters2 = Singleton<Localizer>.Instance.Resolve(string.Format("CUP_{0:00}_NAME", (int)CakeRaceMenu.GetCurrentLeaderboardCup()), null);
			return string.Format(localeParameters.translation, localeParameters2.translation, CakeRaceMenu.CurrentCakeRaceWeek());
		}

		private int TotalEntryCount()
		{
			int num = 0;
			if (singleRanks != null)
			{
				num = singleRanks.Length;
			}
			return topRanks + num + 1;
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
			int num = (int)currentView;
			for (int i = 0; i < viewContainers.Length; i++)
			{
				if (viewContainers[i] != null)
				{
					viewContainers[i].SetActive(num == i);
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
			int num = index - topRanks;
			if (singleRanks != null && num >= 0 && num < singleRanks.Length)
			{
				return singleRanks[num];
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
				for (int i = 0; i < singleRanks.Length; i++)
				{
					if (rank == singleRanks[i])
					{
						return topRanks + i;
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
			LeaderboardEntry leaderboardEntry = null;
			for (int i = 0; i < topRanks; i++)
			{
				int keyFromIndex = GetKeyFromIndex(i);
				if (leaderboardEntries.ContainsKey(keyFromIndex))
				{
					if (i < leaderboard.Count)
					{
						if (HatchManager.CurrentPlayer.PlayFabID.Equals(leaderboard[i].PlayFabId))
						{
							leaderboardEntry = leaderboardEntries[keyFromIndex];
						}
						leaderboardEntries[keyFromIndex].SetInfo(leaderboard[i].PlayFabId, GetEntryDisplayName(leaderboard[i]), leaderboard[i].StatValue, leaderboard[i].Position);
					}
					else
					{
						leaderboardEntries[keyFromIndex].SetInfo(string.Empty, "- empty -", 0, i);
					}
					leaderboardEntries[keyFromIndex].SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), i + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), i + 1));
				}
			}
			for (int j = 0; j < singleRanks.Length; j++)
			{
				int indexFromRank = GetIndexFromRank(singleRanks[j]);
				if (leaderboardEntries.ContainsKey(indexFromRank))
				{
					leaderboardEntries[indexFromRank].SetInfo(string.Empty, "- empty -", 0, singleRanks[j]);
				}
			}
			for (int k = 0; k < singleRanks.Length; k++)
			{
				if (localPlayerRank <= topRanks && localPlayerRank >= 0)
				{
					break;
				}
				int indexFromRank2 = GetIndexFromRank(singleRanks[k]);
				int num = singleRanks[k] - 1;
				if (leaderboardEntries.ContainsKey(indexFromRank2))
				{
					if (localPlayerRank <= num && localPlayerRank >= 0)
					{
						leaderboardEntry = leaderboardEntries[indexFromRank2];
						leaderboardEntry.SetInfo(player[0].PlayFabId, GetEntryDisplayName(player[0]), player[0].StatValue, localPlayerRank);
						leaderboardEntry.SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), localPlayerRank + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), localPlayerRank + 1));
						break;
					}
					if (num < leaderboard.Count)
					{
						leaderboardEntries[indexFromRank2].SetInfo(leaderboard[num].PlayFabId, GetEntryDisplayName(leaderboard[num]), leaderboard[num].StatValue, num);
						leaderboardEntries[indexFromRank2].SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), num + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), num + 1));
					}
				}
			}
			if (localPlayerRank < 0)
			{
				int keyFromIndex2 = GetKeyFromIndex((leaderboard.Count > 0) ? -1 : 0);
				leaderboardEntry = leaderboardEntries[keyFromIndex2];
				leaderboardEntry.SetInfo(HatchManager.CurrentPlayer.PlayFabID, HatchManager.CurrentPlayer.PlayFabDisplayName, 0, -1);
				leaderboardEntry.SetRewards(LootCrateType.None, 0);
			}
			else if (localPlayerRank >= HighestRankEntry())
			{
				int keyFromIndex3 = GetKeyFromIndex(-1);
				leaderboardEntry = leaderboardEntries[keyFromIndex3];
				leaderboardEntry.SetInfo(player[0].PlayFabId, GetEntryDisplayName(player[0]), player[0].StatValue, localPlayerRank);
				leaderboardEntry.SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), localPlayerRank + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.GetCurrentLeaderboardCup(), localPlayerRank + 1));
			}
			else
			{
				int keyFromIndex4 = GetKeyFromIndex(-1);
				leaderboardEntries[keyFromIndex4].SetInfo(string.Empty, "- empty -", 0, -1);
			}
			if (!ShowingCupAnimation)
			{
				ChangeView(LeaderboardDialog.LeaderboardView.List, string.Empty);
			}
			UpdateGridLayout();
			PositionLeaderboard(leaderboardEntry);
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
			Transform transform = null;
			for (int i = 0; i < top50Grid.transform.childCount; i++)
			{
				Transform child = top50Grid.transform.GetChild(i);
				if (child.gameObject.activeSelf)
				{
					transform = child;
				}
			}
			if (transform != null)
			{
				singleRanksGrid.transform.position = transform.transform.position + Vector3.down * singleRanksGrid.VerticalGap;
			}
		}

		private void PositionLeaderboard(LeaderboardEntry target)
		{
			if (target == null)
			{
				return;
			}
			Transform transform = null;
			for (int i = 0; i < top50Grid.transform.childCount; i++)
			{
				Transform child = top50Grid.transform.GetChild(i);
				if (child.gameObject.activeSelf)
				{
					transform = child;
				}
			}
			if (transform == null)
			{
				return;
			}
			float num = leaderboardListScroller.UpperBound;
			Transform transform2 = target.transform;
			num -= transform2.localPosition.y;
			num -= (Mathf.Abs(leaderboardListScroller.UpperBound) + Mathf.Abs(leaderboardListScroller.LowerBound)) / 2f;
			singleRanksGrid.transform.position = transform.transform.position + Vector3.down * singleRanksGrid.VerticalGap;
			if (transform2.parent == singleRanksGrid.transform)
			{
				num -= transform.transform.localPosition.y + singleRanksGrid.VerticalGap;
			}
			num = Mathf.Clamp(num, leaderboardListScroller.UpperBound, leaderboardListScroller.LowerBound + leaderboardListScroller.TotalHeight);
			top50Grid.transform.localPosition = new Vector3(0f, num);
			singleRanksGrid.transform.position = transform.transform.position + Vector3.down * singleRanksGrid.VerticalGap;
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
			string[] array = playerName.Split(new char[]
			{
				'|'
			});
			ChangeView(LeaderboardDialog.LeaderboardView.Loading, array[0]);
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
			Dictionary<string, string> result = new Dictionary<string, string>();
			for (int i = 0; i < 7; i++)
			{
				string localKey = string.Format("cake_race_track_{0}_pb_replay", i);
				if (GameProgress.HasKey(localKey, GameProgress.Location.Local, null))
				{
					result[string.Format("replay_track_{0}", i)] = GameProgress.GetString(localKey, string.Empty, GameProgress.Location.Local, null);
				}
			}
			return result;
		}

		private void UpdatePlayerInfo(Dictionary<string, string> replayData)
		{
			if (replayData == null)
			{
				ChangeView(LeaderboardDialog.LeaderboardView.List, string.Empty);
				return;
			}
			for (int i = 0; i < playerInfo.CakeRaceReplayCount; i++)
			{
				string text = string.Format("replay_track_{0}", i);
				if (replayData.ContainsKey(text))
				{
					CakeRaceReplay cakeRaceReplay = new CakeRaceReplay(replayData[text]);
					UnityEngine.Debug.LogWarning(string.Concat(new string[]
					{
						"[UpdatePlayerInfo] replay [",
						text,
						"][",
						replayData[text],
						"]"
					}));
					playerInfo.UpdateReplayEntry(i, (!CakeRaceMenu.IsWeeklyTrack(i, cakeRaceReplay.UniqueIdentifier, true)) ? null : cakeRaceReplay);
				}
				else
				{
					playerInfo.UpdateReplayEntry(i, null);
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
			string arg = string.Format("{0}", SeasonDaysLeft());
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(daysLeftKey, null);
			TextMeshHelper.UpdateTextMeshes(daysLeftTextMesh, string.Format(localeParameters.translation, arg), false);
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
