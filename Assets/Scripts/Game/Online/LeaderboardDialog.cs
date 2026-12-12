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
using UnityEngine.Serialization;

namespace RiseAndSwine.Online
{
	public class LeaderboardDialog : TextDialog
	{
		public bool ShowingCupAnimation
		{
			get
			{
				return m_showingCupAnimationPhase >= 0;
			}
		}

		protected override void OnEnable()
		{
			base.OnEnable();
			if (m_titleLabel == null)
			{
				Transform titleTransform = dialogRoot.transform.Find("Title/Label");
				if (titleTransform != null)
				{
					m_titleLabel = titleTransform.GetComponentsInChildren<TMP_Text>();
					WorldText.DisableRichText(m_titleLabel);
				}
				else
				{
					Debug.LogError("LeaderboardDialog: no Title/Label child", this);
				}
			}
			Transform containerTransform = dialogRoot.transform.Find("ListContainer");
			m_leaderboardListScroller = containerTransform.GetComponent<VerticalScroller>();
			Transform singleRanksGridTransform = dialogRoot.transform.Find("ListContainer/SingleRankGrid");
			if (singleRanksGridTransform != null)
			{
				m_singleRanksGrid = singleRanksGridTransform.GetComponent<GridLayout>();
			}
			else
			{
				Debug.LogError("LeaderboardDialog: no ListContainer/SingleRankGrid child", this);
			}
			Transform gridTransform = dialogRoot.transform.Find("ListContainer/Top50Grid");
			if (gridTransform != null)
			{
				m_top50Grid = gridTransform.GetComponent<GridLayout>();
			}
			else
			{
				Debug.LogError("LeaderboardDialog: no ListContainer/Top50Grid child", this);
			}
			if (m_leaderboardEntries == null)
			{
				DecreaseLeaderboardScrollerHeight(m_top50Grid.VerticalGap);
				m_leaderboardEntries = new Dictionary<int, LeaderboardEntry>();
				if (m_singleRanks != null)
				{
					int singleRankCount = m_singleRanks.Length;
				}
				for (int entryIndex = 0; entryIndex < TotalEntryCount(); entryIndex++)
				{
					string entryName = string.Format("{0:0000}", entryIndex);
					GameObject entryObject = Instantiate<GameObject>((entryIndex < 50) ? m_entryPrefab : m_singleEntryPrefab);
					entryObject.transform.parent = ((entryIndex < 50) ? m_top50Grid.transform : m_singleRanksGrid.transform);
					entryObject.transform.SetAsLastSibling();
					entryObject.name = entryName;
					LeaderboardEntry entry = entryObject.transform.GetComponent<LeaderboardEntry>();
					entry.Init(this);
					entry.ParentGrid = ((entryIndex < 50) ? m_top50Grid : m_singleRanksGrid);
					m_leaderboardEntries.Add(entryIndex, entry);
					if (gridTransform != null)
					{
						VerticalScrollButton scrollButton = entryObject.transform.GetComponent<VerticalScrollButton>();
						scrollButton.SetScroller(m_leaderboardListScroller);
					}
				}
			}
			UpdateGridLayout();
			if (m_playerInfo == null)
			{
				containerTransform = dialogRoot.transform.Find("PlayerInfoContainer");
				VerticalScroller playerInfoScroller = containerTransform.GetComponent<VerticalScroller>();
				gridTransform = containerTransform.Find("ReplayGrid");
				if (gridTransform != null)
				{
					m_replayGrid = gridTransform.GetComponent<GridLayout>();
				}
				else
				{
					Debug.LogError("LeaderboardDialog: no PlayerInfoContainer/ReplayGrid child", this);
				}
				m_playerInfo = containerTransform.gameObject.AddComponent<LeaderboardPlayerInfo>();
				for (int replayIndex = 0; replayIndex < 7; replayIndex++)
				{
					string replayName = string.Format("{0:0000}", replayIndex);
					GameObject replayObject = Instantiate<GameObject>(m_cakeRaceReplayEntryPrefab);
					replayObject.transform.parent = m_replayGrid.transform;
					replayObject.transform.SetAsLastSibling();
					replayObject.name = replayName;
					CakeRaceReplayEntry replayEntry = replayObject.transform.GetComponent<CakeRaceReplayEntry>();
					replayEntry.SetDialog(this);
					m_playerInfo.AddCakeRaceReplayEntry(replayIndex, replayEntry);
					if (m_replayGrid != null && replayIndex > 0)
					{
						playerInfoScroller.AddHeight(m_replayGrid.VerticalGap);
					}
				}
			}
			m_replayGrid.UpdateLayout();
			if (m_cupInfo == null)
			{
				containerTransform = dialogRoot.transform.Find("CupInfoContainer");
				m_cupInfo = containerTransform.gameObject.AddComponent<LeaderboardCupInfo>();
				m_cupInfo.Init(this);
			}
			StartCoroutine(FetchLeaderboard());
			SetTitle(GetCupAndSeasonTitle());
			UpdateDaysLeft();
			if (m_readOnlyNotice == null && m_daysLeftTextMesh != null && m_daysLeftTextMesh.Length > 0)
			{
				// A centred line just under the title banner and its days-left
				// label, above the list container.
				TMP_Text anchor = m_daysLeftTextMesh[0];
				m_readOnlyNotice = OnlineNotice.Add(anchor, anchor.transform.parent, new Vector3(0f, -2.6f, -0.1f), anchor.transform.localScale);
			}
			EventManager.Connect(this, new EventManager.OnEvent<UIEvent>(OnReceivedUIEvent));
		}

		private IEnumerator FetchLeaderboard()
		{
			ChangeView(LeaderboardDialog.LeaderboardView.Loading, string.Empty);
			m_loadingView = LeaderboardDialog.LeaderboardView.List;
			m_currentLeaderboard = null;
			m_currentPlayerLeaderboard = null;
			m_leaderboardFailed = false;
			Singleton<PlayFabManager>.Instance.Leaderboard.GetLeaderboard(CakeRaceMenu.CurrentLeaderboardCup, new Action<PlayFabRest.LeaderboardResult>(OnTopLeaderboardResult), new Action<string>(OnLeaderboardError), false, 0, m_topRanks);
			Singleton<PlayFabManager>.Instance.Leaderboard.GetLeaderboardAroundPlayer(CakeRaceMenu.CurrentLeaderboardCup, new Action<PlayFabRest.LeaderboardResult>(OnPlayerLeaderboardResult), new Action<string>(OnLeaderboardError), false, 1);
			while (!m_leaderboardFailed && (m_currentLeaderboard == null || m_currentPlayerLeaderboard == null))
			{
				yield return null;
			}
			if (m_leaderboardFailed)
			{
				yield break;
			}
			if (m_currentView == LeaderboardDialog.LeaderboardView.Loading && m_loadingView == LeaderboardDialog.LeaderboardView.List)
			{
				UpdateLeaderboard(m_currentLeaderboard, m_currentPlayerLeaderboard);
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
			if (m_showingCupAnimationPhase == 0)
			{
				return;
			}
			if (m_showingCupAnimationPhase == 1 || m_currentView == LeaderboardDialog.LeaderboardView.List || m_loadingView == LeaderboardDialog.LeaderboardView.List || m_currentView == LeaderboardDialog.LeaderboardView.Error)
			{
				m_showingCupAnimationPhase = -1;
				base.Close();
			}
			else if (m_currentView == LeaderboardDialog.LeaderboardView.PlayerInfo || m_currentView == LeaderboardDialog.LeaderboardView.CupInfo)
			{
				ChangeView(LeaderboardDialog.LeaderboardView.List, GetCupAndSeasonTitle());
			}
			else
			{
				ChangeView(m_previousView, m_previousTitle);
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
			TextMeshHelper.UpdateTextMeshes(m_titleLabel, title, false);
		}

		private string GetCupAndSeasonTitle()
		{
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve("LEADERBOARDS_TITLE", null);
			Localizer.LocaleParameters cupNameParameters = Singleton<Localizer>.Instance.Resolve(string.Format("CUP_{0:00}_NAME", (int)CakeRaceMenu.CurrentLeaderboardCup), null);
			return string.Format(localeParameters.translation, cupNameParameters.translation, CakeRaceMenu.CurrentCakeRaceWeek());
		}

		private int TotalEntryCount()
		{
			int singleRankCount = 0;
			if (m_singleRanks != null)
			{
				singleRankCount = m_singleRanks.Length;
			}
			return m_topRanks + singleRankCount + 1;
		}

		private int HighestRankEntry()
		{
			if (m_singleRanks != null && m_singleRanks.Length > 0)
			{
				return m_singleRanks[m_singleRanks.Length - 1];
			}
			return m_topRanks;
		}

		private void ChangeView(LeaderboardView newView, string newTitle = "")
		{
			UnityEngine.Debug.LogWarning("[LeaderboardDialog] ChangeView(" + newView.ToString() + ")");
			m_loadingView = LeaderboardDialog.LeaderboardView.Loading;
			m_previousTitle = m_currentTitle;
			m_previousView = m_currentView;
			if (!string.IsNullOrEmpty(newTitle))
			{
				m_currentTitle = newTitle;
			}
			m_currentView = newView;
			if (m_viewContainers == null)
			{
				return;
			}
			int viewIndex = (int)m_currentView;
			for (int containerIndex = 0; containerIndex < m_viewContainers.Length; containerIndex++)
			{
				if (m_viewContainers[containerIndex] != null)
				{
					m_viewContainers[containerIndex].SetActive(viewIndex == containerIndex);
				}
			}
			if (!string.IsNullOrEmpty(newTitle))
			{
				SetTitle(newTitle);
			}
			m_cupButton.SetActive(m_currentView != LeaderboardDialog.LeaderboardView.CupInfo && m_currentView != LeaderboardDialog.LeaderboardView.Loading);
		}

		private int GetKeyFromIndex(int index)
		{
			if (index < 0)
			{
				return TotalEntryCount() - 1;
			}
			if (index < m_topRanks)
			{
				return index;
			}
			int singleRankIndex = index - m_topRanks;
			if (m_singleRanks != null && singleRankIndex >= 0 && singleRankIndex < m_singleRanks.Length)
			{
				return m_singleRanks[singleRankIndex];
			}
			return -1;
		}

		private int GetIndexFromRank(int rank)
		{
			if (rank <= m_topRanks)
			{
				return rank - 1;
			}
			if (m_singleRanks != null && m_singleRanks.Length > 0)
			{
				for (int singleRankIndex = 0; singleRankIndex < m_singleRanks.Length; singleRankIndex++)
				{
					if (rank == m_singleRanks[singleRankIndex])
					{
						return m_topRanks + singleRankIndex;
					}
				}
			}
			return -1;
		}

		public void IncreaseLeaderboardScrollerHeight(float value)
		{
			m_leaderboardListScroller.AddHeight(value);
		}

		public void DecreaseLeaderboardScrollerHeight(float value)
		{
			m_leaderboardListScroller.AddHeight(-value);
		}

		private void UpdateLeaderboard(List<PlayFabRest.LeaderboardEntry> leaderboard, List<PlayFabRest.LeaderboardEntry> player)
		{
			if ((m_entryPrefab == null || m_top50Grid == null || m_singleRanks == null) && !ShowingCupAnimation)
			{
				ChangeView(LeaderboardDialog.LeaderboardView.Error, string.Empty);
			}
			m_localPlayerRank = ((player.Count <= 0) ? -1 : ((player[0].StatValue <= 0) ? -1 : player[0].Position));
			LeaderboardEntry playerEntry = null;
			for (int rankIndex = 0; rankIndex < m_topRanks; rankIndex++)
			{
				int entryKey = GetKeyFromIndex(rankIndex);
				if (m_leaderboardEntries.ContainsKey(entryKey))
				{
					if (rankIndex < leaderboard.Count)
					{
						if (HatchManager.CurrentPlayer.PlayFabID.Equals(leaderboard[rankIndex].PlayFabId))
						{
							playerEntry = m_leaderboardEntries[entryKey];
						}
						m_leaderboardEntries[entryKey].SetInfo(leaderboard[rankIndex].PlayFabId, GetEntryDisplayName(leaderboard[rankIndex]), leaderboard[rankIndex].StatValue, leaderboard[rankIndex].Position);
					}
					else
					{
						m_leaderboardEntries[entryKey].SetInfo(string.Empty, "- empty -", 0, rankIndex);
					}
					m_leaderboardEntries[entryKey].SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.CurrentLeaderboardCup, rankIndex + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.CurrentLeaderboardCup, rankIndex + 1));
				}
			}
			for (int singleRankPosition = 0; singleRankPosition < m_singleRanks.Length; singleRankPosition++)
			{
				int singleRankKey = GetIndexFromRank(m_singleRanks[singleRankPosition]);
				if (m_leaderboardEntries.ContainsKey(singleRankKey))
				{
					m_leaderboardEntries[singleRankKey].SetInfo(string.Empty, "- empty -", 0, m_singleRanks[singleRankPosition]);
				}
			}
			for (int singleRankPosition = 0; singleRankPosition < m_singleRanks.Length; singleRankPosition++)
			{
				if (m_localPlayerRank <= m_topRanks && m_localPlayerRank >= 0)
				{
					break;
				}
				int singleRankKey = GetIndexFromRank(m_singleRanks[singleRankPosition]);
				int rank = m_singleRanks[singleRankPosition] - 1;
				if (m_leaderboardEntries.ContainsKey(singleRankKey))
				{
					if (m_localPlayerRank <= rank && m_localPlayerRank >= 0)
					{
						playerEntry = m_leaderboardEntries[singleRankKey];
						playerEntry.SetInfo(player[0].PlayFabId, GetEntryDisplayName(player[0]), player[0].StatValue, m_localPlayerRank);
						playerEntry.SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.CurrentLeaderboardCup, m_localPlayerRank + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.CurrentLeaderboardCup, m_localPlayerRank + 1));
						break;
					}
					if (rank < leaderboard.Count)
					{
						m_leaderboardEntries[singleRankKey].SetInfo(leaderboard[rank].PlayFabId, GetEntryDisplayName(leaderboard[rank]), leaderboard[rank].StatValue, rank);
						m_leaderboardEntries[singleRankKey].SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.CurrentLeaderboardCup, rank + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.CurrentLeaderboardCup, rank + 1));
					}
				}
			}
			if (m_localPlayerRank < 0)
			{
				int lastEntryKey = GetKeyFromIndex((leaderboard.Count > 0) ? -1 : 0);
				playerEntry = m_leaderboardEntries[lastEntryKey];
				playerEntry.SetInfo(HatchManager.CurrentPlayer.PlayFabID, HatchManager.CurrentPlayer.PlayFabDisplayName, 0, -1);
				playerEntry.SetRewards(LootCrateType.None, 0);
			}
			else if (m_localPlayerRank >= HighestRankEntry())
			{
				int playerEntryKey = GetKeyFromIndex(-1);
				playerEntry = m_leaderboardEntries[playerEntryKey];
				playerEntry.SetInfo(player[0].PlayFabId, GetEntryDisplayName(player[0]), player[0].StatValue, m_localPlayerRank);
				playerEntry.SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.CurrentLeaderboardCup, m_localPlayerRank + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.CurrentLeaderboardCup, m_localPlayerRank + 1));
			}
			else
			{
				int emptyEntryKey = GetKeyFromIndex(-1);
				m_leaderboardEntries[emptyEntryKey].SetInfo(string.Empty, "- empty -", 0, -1);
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
			m_top50Grid.UpdateLayout();
			m_singleRanksGrid.UpdateLayout();
			Transform lastActiveChild = null;
			for (int childIndex = 0; childIndex < m_top50Grid.transform.childCount; childIndex++)
			{
				Transform child = m_top50Grid.transform.GetChild(childIndex);
				if (child.gameObject.activeSelf)
				{
					lastActiveChild = child;
				}
			}
			if (lastActiveChild != null)
			{
				m_singleRanksGrid.transform.position = lastActiveChild.transform.position + Vector3.down * m_singleRanksGrid.VerticalGap;
			}
		}

		private void PositionLeaderboard(LeaderboardEntry target)
		{
			if (target == null)
			{
				return;
			}
			Transform lastActiveChild = null;
			for (int childIndex = 0; childIndex < m_top50Grid.transform.childCount; childIndex++)
			{
				Transform child = m_top50Grid.transform.GetChild(childIndex);
				if (child.gameObject.activeSelf)
				{
					lastActiveChild = child;
				}
			}
			if (lastActiveChild == null)
			{
				return;
			}
			float verticalPosition = m_leaderboardListScroller.UpperBound;
			Transform targetTransform = target.transform;
			verticalPosition -= targetTransform.localPosition.y;
			verticalPosition -= (Mathf.Abs(m_leaderboardListScroller.UpperBound) + Mathf.Abs(m_leaderboardListScroller.LowerBound)) / 2f;
			m_singleRanksGrid.transform.position = lastActiveChild.transform.position + Vector3.down * m_singleRanksGrid.VerticalGap;
			if (targetTransform.parent == m_singleRanksGrid.transform)
			{
				verticalPosition -= lastActiveChild.transform.localPosition.y + m_singleRanksGrid.VerticalGap;
			}
			verticalPosition = Mathf.Clamp(verticalPosition, m_leaderboardListScroller.UpperBound, m_leaderboardListScroller.LowerBound + m_leaderboardListScroller.TotalHeight);
			m_top50Grid.transform.localPosition = new Vector3(0f, verticalPosition);
			m_singleRanksGrid.transform.position = lastActiveChild.transform.position + Vector3.down * m_singleRanksGrid.VerticalGap;
		}

		private void OnTopLeaderboardResult(PlayFabRest.LeaderboardResult result)
		{
			m_currentLeaderboard = result.Leaderboard;
		}

		private void OnPlayerLeaderboardResult(PlayFabRest.LeaderboardResult result)
		{
			m_currentPlayerLeaderboard = result.Leaderboard;
		}

		private void OnLeaderboardError(string error)
		{
			m_leaderboardFailed = true;
			if (m_currentView == LeaderboardDialog.LeaderboardView.Loading && m_loadingView == LeaderboardDialog.LeaderboardView.List)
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
			m_loadingView = LeaderboardDialog.LeaderboardView.PlayerInfo;
			m_playerInfo.SetRankScoreInfo(playerRank + 1, playerScore, playfabID.Equals(HatchManager.CurrentPlayer.PlayFabID));
			m_playerInfo.SetRewards(CakeRaceMenu.GetSeasonCrateReward((int)CakeRaceMenu.CurrentLeaderboardCup, playerRank + 1), CakeRaceMenu.GetSeasonSnoutCoinReward((int)CakeRaceMenu.CurrentLeaderboardCup, playerRank + 1));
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
				string progressKey = ProgressKeys.CakeRacePersonalBestReplay(trackIndex);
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
			for (int trackIndex = 0; trackIndex < m_playerInfo.CakeRaceReplayCount; trackIndex++)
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
					m_playerInfo.UpdateReplayEntry(trackIndex, (!CakeRaceMenu.IsWeeklyTrack(trackIndex, replay.UniqueIdentifier, true)) ? null : replay);
				}
				else
				{
					m_playerInfo.UpdateReplayEntry(trackIndex, null);
				}
			}
			ChangeView(LeaderboardDialog.LeaderboardView.PlayerInfo, string.Empty);
		}

		private void OnPlayerInfoResult(Dictionary<string, string> result)
		{
			if (m_currentView == LeaderboardDialog.LeaderboardView.Loading && m_loadingView == LeaderboardDialog.LeaderboardView.PlayerInfo)
			{
				UpdatePlayerInfo(result);
			}
		}

		private void OnPlayerInfoError(string error)
		{
			if (m_currentView == LeaderboardDialog.LeaderboardView.Loading && m_loadingView == LeaderboardDialog.LeaderboardView.PlayerInfo)
			{
				UpdatePlayerInfo(null);
			}
		}

		private void UpdateDaysLeft()
		{
			string daysLeft = string.Format("{0}", SeasonDaysLeft());
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(m_daysLeftKey, null);
			TextMeshHelper.UpdateTextMeshes(m_daysLeftTextMesh, string.Format(localeParameters.translation, daysLeft), false);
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
			m_showingCupAnimationPhase = 0;
			OpenCupView();
			m_cupInfo.ShowCupAnimation(cupIndex, delegate
			{
				m_showingCupAnimationPhase = 1;
			});
		}

		private string GetCakeRaceCupsTitle()
		{
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve("CR_CUP_TITLE", null);
			return localeParameters.translation;
		}

		[FormerlySerializedAs("entryPrefab")]
		[SerializeField]
		private GameObject m_entryPrefab;

		[FormerlySerializedAs("singleEntryPrefab")]
		[SerializeField]
		private GameObject m_singleEntryPrefab;

		[FormerlySerializedAs("cakeRaceReplayEntryPrefab")]
		[SerializeField]
		private GameObject m_cakeRaceReplayEntryPrefab;

		[FormerlySerializedAs("viewContainers")]
		[SerializeField]
		private GameObject[] m_viewContainers;

		[FormerlySerializedAs("cupButton")]
		[SerializeField]
		private GameObject m_cupButton;

		[FormerlySerializedAs("daysLeftTextMesh")]
		[SerializeField]
		private TMP_Text[] m_daysLeftTextMesh;

		private TMP_Text m_readOnlyNotice;

		[FormerlySerializedAs("daysLeftKey")]
		[SerializeField]
		private string m_daysLeftKey;

		[FormerlySerializedAs("topRanks")]
		[SerializeField]
		private int m_topRanks = 50;

		[FormerlySerializedAs("singleRanks")]
		[SerializeField]
		private int[] m_singleRanks;

		private GridLayout m_top50Grid;

		private GridLayout m_singleRanksGrid;

		private GridLayout m_replayGrid;

		private string m_previousTitle = string.Empty;

		private string m_currentTitle = string.Empty;

		private LeaderboardView m_previousView = LeaderboardDialog.LeaderboardView.List;

		private LeaderboardView m_currentView = LeaderboardDialog.LeaderboardView.List;

		private LeaderboardView m_loadingView = LeaderboardDialog.LeaderboardView.List;

		private Dictionary<int, LeaderboardEntry> m_leaderboardEntries;

		private Dictionary<int, CakeRaceReplayEntry> m_cakeRaceReplayEntries;

		private LeaderboardPlayerInfo m_playerInfo;

		private LeaderboardCupInfo m_cupInfo;

		private int m_fetchingSingleLeaderboardEntryPosition = -1;

		private TMP_Text[] m_titleLabel;

		private int m_showingCupAnimationPhase = -1;

		private int m_localPlayerRank = -1;

		private VerticalScroller m_leaderboardListScroller;

		private List<PlayFabRest.LeaderboardEntry> m_currentLeaderboard;

		private List<PlayFabRest.LeaderboardEntry> m_currentPlayerLeaderboard;

		private bool m_leaderboardFailed;

		private bool m_snoutCoinShopChangedToCupView;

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
