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
				return (replayEntries != null) ? replayEntries.Count : 0;
			}
		}

		private void Init()
		{
			if (isInit)
			{
				return;
			}
			Transform transform = base.transform.Find("RankScore/RankLabel");
			if (transform != null)
			{
				rankLabel = transform.GetComponentsInChildren<TMP_Text>();
			}
			string[] array = new string[]
			{
				"1",
				"2",
				"3",
				"x"
			};
			rankBackgrounds = new MeshRenderer[4];
			for (int i = 0; i < rankBackgrounds.Length; i++)
			{
				transform = base.transform.Find("RankScore/RankIcons/" + array[i]);
				if (transform != null)
				{
					rankBackgrounds[i] = transform.GetComponent<MeshRenderer>();
				}
			}
			transform = base.transform.Find("RankScore/ScorePanel/ScoreLabel");
			if (transform != null)
			{
				scoreLabel = transform.GetComponentsInChildren<TMP_Text>();
			}
			transform = base.transform.Find("RankScore/Reward/CoinPrize/Amount");
			if (transform != null)
			{
				coinRewardLabel = transform.GetComponentsInChildren<TMP_Text>();
			}
			rewardCrateContainer = base.transform.Find("RankScore/Reward/CratePrize");
			trophies = base.transform.Find("Trophies");
			if (trophies != null)
			{
				transform = trophies.Find("CoinsWonPanel/CoinsLabel");
				if (transform != null)
				{
					totalCoinsWonLabel = transform.GetComponentsInChildren<TextMeshPro>();
				}
				transform = trophies.Find("RankPanel/RankLabel");
				if (transform != null)
				{
					highestRankLabel = transform.GetComponentsInChildren<TMP_Text>();
				}
				trophyIcons = new Transform[3];
				trophyAmountLabels = new List<TMP_Text[]>();
				for (int j = 1; j <= 3; j++)
				{
					transform = trophies.Find(string.Format("Trophies/{0}", j));
					if (transform != null)
					{
						trophyIcons[j - 1] = transform;
					}
					transform = trophies.Find(string.Format("Trophies/{0}Amount", j));
					if (transform != null)
					{
						trophyAmountLabels.Add(transform.GetComponentsInChildren<TMP_Text>());
					}
				}
			}
			scroller = GetComponent<VerticalScroller>();
			isInit = true;
		}

		public void SetRankScoreInfo(int rank, int score, bool isLocalPlayer = false)
		{
			Init();
			trophies.gameObject.SetActive(isLocalPlayer);
			scroller.SetLowerPadding((!isLocalPlayer) ? -5.5f : 2f);
			TextMeshHelper.UpdateTextMeshes(rankLabel, (rank > 0) ? rank.ToString() : "-", false);
			TextMeshHelper.UpdateTextMeshes(scoreLabel, (score > 0) ? string.Format("{0:n0}", score) : "-", false);
			for (int i = 0; i < rankBackgrounds.Length; i++)
			{
				if (rankBackgrounds[i] != null)
				{
					rankBackgrounds[i].enabled = (i + 1 == rank || (i == 3 && (rank > 3 || rank == 0)));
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
				int num = 0;
				if (i != 0)
				{
					if (i != 1)
					{
						if (i == 2)
						{
							num = GameProgress.GetInt(ProgressKeys.CakeRaceBronzeTrophiesWon, 0, GameProgress.Location.Local, null);
						}
					}
					else
					{
						num = GameProgress.GetInt(ProgressKeys.CakeRaceSilverTrophiesWon, 0, GameProgress.Location.Local, null);
					}
				}
				else
				{
					num = GameProgress.GetInt(ProgressKeys.CakeRaceGoldTrophiesWon, 0, GameProgress.Location.Local, null);
				}
				trophyIcons[i].gameObject.SetActive(num > 0);
				TextMeshHelper.UpdateTextMeshes(trophyAmountLabels[i], (num <= 0) ? string.Empty : num.ToString(), false);
			}
			int @int = GameProgress.GetInt(ProgressKeys.CakeRaceCoinsWon, 0, GameProgress.Location.Local, null);
			TextMeshHelper.UpdateTextMeshes(totalCoinsWonLabel, string.Format("[snout] {0}", @int), false);
			TextMeshSpriteIcons.EnsureSpriteIcon(totalCoinsWonLabel);
			int int2 = GameProgress.GetInt(ProgressKeys.CakeRaceHighestRank, 0, GameProgress.Location.Local, null);
			TextMeshHelper.UpdateTextMeshes(highestRankLabel, (int2 <= 0) ? "-" : int2.ToString(), false);
		}

		public void SetRewards(LootCrateType crateType, int snoutCoins)
		{
			TextMeshHelper.UpdateTextMeshes(coinRewardLabel, snoutCoins.ToString(), false);
			for (int i = 0; i < rewardCrateContainer.childCount; i++)
			{
				Transform child = rewardCrateContainer.GetChild(i);
				child.gameObject.SetActive(child.name.Equals(crateType.ToString()));
			}
		}

		public void AddCakeRaceReplayEntry(int index, CakeRaceReplayEntry entry)
		{
			if (replayEntries == null)
			{
				replayEntries = new Dictionary<int, CakeRaceReplayEntry>();
			}
			if (!replayEntries.ContainsKey(index))
			{
				replayEntries.Add(index, entry);
			}
		}

		public void UpdateReplayEntry(int index, CakeRaceReplay replay)
		{
			if (replayEntries != null && replayEntries.ContainsKey(index) && replayEntries[index] != null)
			{
				if (replay == null || !replay.IsValid)
				{
					replayEntries[index].SetInfo(index, 0, 0, false);
				}
				else
				{
					replayEntries[index].SetInfo(index, replay);
				}
			}
		}

		private TMP_Text[] rankLabel;

		private TMP_Text[] scoreLabel;

		private TMP_Text[] coinRewardLabel;

		private TextMeshPro[] totalCoinsWonLabel;

		private TMP_Text[] highestRankLabel;

		private Transform trophies;

		private Transform[] trophyIcons;

		private MeshRenderer[] rankBackgrounds;

		private List<TMP_Text[]> trophyAmountLabels;

		private Transform rewardCrateContainer;

		private Dictionary<int, CakeRaceReplayEntry> replayEntries;

		private VerticalScroller scroller;

		private bool isInit;
	}
}
