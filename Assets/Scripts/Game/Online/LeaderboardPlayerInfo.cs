using System.Collections.Generic;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Localization;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Online
{
	public class LeaderboardPlayerInfo : MonoBehaviour
	{
		public int CakeRaceReplayCount
		{
			get
			{
				return (m_replayEntries != null) ? m_replayEntries.Count : 0;
			}
		}

		private void Init()
		{
			if (m_initialized)
			{
				return;
			}
			Transform transform = base.transform.Find("RankScore/RankLabel");
			if (transform != null)
			{
				m_rankLabel = transform.GetComponentsInChildren<TMP_Text>();
			}
			else
			{
				Debug.LogError("LeaderboardPlayerInfo: no RankScore/RankLabel child", this);
			}
			string[] array = new string[]
			{
				"1",
				"2",
				"3",
				"x"
			};
			m_rankBackgrounds = new MeshRenderer[4];
			for (int i = 0; i < m_rankBackgrounds.Length; i++)
			{
				transform = base.transform.Find("RankScore/RankIcons/" + array[i]);
				if (transform != null)
				{
					m_rankBackgrounds[i] = transform.GetComponent<MeshRenderer>();
				}
				else
				{
					Debug.LogError("LeaderboardPlayerInfo: no RankScore/RankIcons/" + array[i] + " child", this);
				}
			}
			transform = base.transform.Find("RankScore/ScorePanel/ScoreLabel");
			if (transform != null)
			{
				m_scoreLabel = transform.GetComponentsInChildren<TMP_Text>();
			}
			else
			{
				Debug.LogError("LeaderboardPlayerInfo: no RankScore/ScorePanel/ScoreLabel child", this);
			}
			transform = base.transform.Find("RankScore/Reward/CoinPrize/Amount");
			if (transform != null)
			{
				m_coinRewardLabel = transform.GetComponentsInChildren<TMP_Text>();
			}
			else
			{
				Debug.LogError("LeaderboardPlayerInfo: no RankScore/Reward/CoinPrize/Amount child", this);
			}
			m_rewardCrateContainer = base.transform.Find("RankScore/Reward/CratePrize");
			m_trophies = base.transform.Find("Trophies");
			if (m_trophies != null)
			{
				transform = m_trophies.Find("CoinsWonPanel/CoinsLabel");
				if (transform != null)
				{
					m_totalCoinsWonLabel = transform.GetComponentsInChildren<TextMeshPro>();
				}
				else
				{
					Debug.LogError("LeaderboardPlayerInfo: no Trophies/CoinsWonPanel/CoinsLabel child", this);
				}
				transform = m_trophies.Find("RankPanel/RankLabel");
				if (transform != null)
				{
					m_highestRankLabel = transform.GetComponentsInChildren<TMP_Text>();
				}
				else
				{
					Debug.LogError("LeaderboardPlayerInfo: no Trophies/RankPanel/RankLabel child", this);
				}
				m_trophyIcons = new Transform[3];
				m_trophyAmountLabels = new List<TMP_Text[]>();
				for (int j = 1; j <= 3; j++)
				{
					transform = m_trophies.Find(string.Format("Trophies/{0}", j));
					if (transform != null)
					{
						m_trophyIcons[j - 1] = transform;
					}
					else
					{
						Debug.LogError("LeaderboardPlayerInfo: no Trophies/" + j + " child", this);
					}
					transform = m_trophies.Find(string.Format("Trophies/{0}Amount", j));
					if (transform != null)
					{
						m_trophyAmountLabels.Add(transform.GetComponentsInChildren<TMP_Text>());
					}
					else
					{
						Debug.LogError("LeaderboardPlayerInfo: no Trophies/" + j + "Amount child", this);
					}
				}
			}
			m_scroller = GetComponent<VerticalScroller>();
			m_initialized = true;
		}

		public void SetRankScoreInfo(int rank, int score, bool isLocalPlayer = false)
		{
			Init();
			m_trophies.gameObject.SetActive(isLocalPlayer);
			m_scroller.SetLowerPadding((!isLocalPlayer) ? -5.5f : 2f);
			TextMeshHelper.UpdateTextMeshes(m_rankLabel, (rank > 0) ? rank.ToString() : "-", false);
			TextMeshHelper.UpdateTextMeshes(m_scoreLabel, (score > 0) ? string.Format("{0:n0}", score) : "-", false);
			for (int i = 0; i < m_rankBackgrounds.Length; i++)
			{
				if (m_rankBackgrounds[i] != null)
				{
					m_rankBackgrounds[i].enabled = (i + 1 == rank || (i == 3 && (rank > 3 || rank == 0)));
				}
			}
			if (isLocalPlayer)
			{
				UpdatePlayerStats();
			}
		}

		private void UpdatePlayerStats()
		{
			for (int i = 0; i < 3; i++)
			{
				int trophies = 0;
				if (i != 0)
				{
					if (i != 1)
					{
						if (i == 2)
						{
							trophies = GameProgress.GetInt(ProgressKeys.CakeRaceBronzeTrophiesWon, 0, GameProgress.Location.Local, null);
						}
					}
					else
					{
						trophies = GameProgress.GetInt(ProgressKeys.CakeRaceSilverTrophiesWon, 0, GameProgress.Location.Local, null);
					}
				}
				else
				{
					trophies = GameProgress.GetInt(ProgressKeys.CakeRaceGoldTrophiesWon, 0, GameProgress.Location.Local, null);
				}
				m_trophyIcons[i].gameObject.SetActive(trophies > 0);
				TextMeshHelper.UpdateTextMeshes(m_trophyAmountLabels[i], (trophies <= 0) ? string.Empty : trophies.ToString(), false);
			}
			int coinsWon = GameProgress.GetInt(ProgressKeys.CakeRaceCoinsWon, 0, GameProgress.Location.Local, null);
			TextMeshHelper.UpdateTextMeshes(m_totalCoinsWonLabel, string.Format("[snout] {0}", coinsWon), false);
			TextMeshSpriteIcons.EnsureSpriteIcon(m_totalCoinsWonLabel);
			int highestRank = GameProgress.GetInt(ProgressKeys.CakeRaceHighestRank, 0, GameProgress.Location.Local, null);
			TextMeshHelper.UpdateTextMeshes(m_highestRankLabel, (highestRank <= 0) ? "-" : highestRank.ToString(), false);
		}

		public void SetRewards(LootCrateType crateType, int snoutCoins)
		{
			TextMeshHelper.UpdateTextMeshes(m_coinRewardLabel, snoutCoins.ToString(), false);
			for (int i = 0; i < m_rewardCrateContainer.childCount; i++)
			{
				Transform child = m_rewardCrateContainer.GetChild(i);
				child.gameObject.SetActive(child.name.Equals(crateType.ToString()));
			}
		}

		public void AddCakeRaceReplayEntry(int index, CakeRaceReplayEntry entry)
		{
			if (m_replayEntries == null)
			{
				m_replayEntries = new Dictionary<int, CakeRaceReplayEntry>();
			}
			if (!m_replayEntries.ContainsKey(index))
			{
				m_replayEntries.Add(index, entry);
			}
		}

		public void UpdateReplayEntry(int index, CakeRaceReplay replay)
		{
			if (m_replayEntries != null && m_replayEntries.ContainsKey(index) && m_replayEntries[index] != null)
			{
				if (replay == null || !replay.IsValid)
				{
					m_replayEntries[index].SetInfo(index, 0, 0, false);
				}
				else
				{
					m_replayEntries[index].SetInfo(index, replay);
				}
			}
		}

		private TMP_Text[] m_rankLabel;

		private TMP_Text[] m_scoreLabel;

		private TMP_Text[] m_coinRewardLabel;

		private TextMeshPro[] m_totalCoinsWonLabel;

		private TMP_Text[] m_highestRankLabel;

		private Transform m_trophies;

		private Transform[] m_trophyIcons;

		private MeshRenderer[] m_rankBackgrounds;

		private List<TMP_Text[]> m_trophyAmountLabels;

		private Transform m_rewardCrateContainer;

		private Dictionary<int, CakeRaceReplayEntry> m_replayEntries;

		private VerticalScroller m_scroller;

		private bool m_initialized;
	}
}
