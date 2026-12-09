using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Messages;
using RiseAndSwine.Rewards;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using GridLayout = RiseAndSwine.Ui.GridLayout;

namespace RiseAndSwine.Online
{
	public class LeaderboardEntry : MonoBehaviour, IVerticalScrollButtonReceiver
	{
		public GridLayout ParentGrid { get; set; }

		private void Awake()
		{
			Transform transform = base.transform.Find("PlayerLabel");
			if (transform != null)
			{
				nameLabel = transform.GetComponentsInChildren<TMP_Text>();
				WorldText.DisableRichText(nameLabel);
			}
			transform = base.transform.Find("ScoreLabel");
			if (transform != null)
			{
				scoreLabel = transform.GetComponentsInChildren<TMP_Text>();
			}
			transform = base.transform.Find("RankLabel");
			if (transform != null)
			{
				rankLabel = transform.GetComponentsInChildren<TextMeshPro>();
			}
			transform = base.transform.Find("Background");
			if (transform != null)
			{
				otherPlayerBackground = transform.GetComponent<MeshRenderer>();
			}
			transform = base.transform.Find("BackgroundYou");
			if (transform != null)
			{
				currentPlayerBackground = transform.GetComponent<MeshRenderer>();
			}
			transform = base.transform.Find("BackgroundYou/InfoButton");
			if (transform != null)
			{
				currentPlayerInfoButton = transform.GetComponent<MeshRenderer>();
			}
			coinPrizeContainer = base.transform.Find("CoinPrize");
			transform = coinPrizeContainer.Find("Amount");
			if (transform != null)
			{
				coinPrizeLabel = transform.GetComponentsInChildren<TMP_Text>();
			}
			coinPrizeContainer.gameObject.SetActive(false);
		}

		public void Init(LeaderboardDialog parentDialog)
		{
			dialog = parentDialog;
			gameObject.SetActive(false);
			heightAdded = false;
		}

		public void Show(bool show = true)
		{
			gameObject.SetActive(show);
			if (show && !heightAdded)
			{
				dialog.IncreaseLeaderboardScrollerHeight(ParentGrid.VerticalGap);
				heightAdded = true;
			}
			else if (!show && heightAdded)
			{
				dialog.DecreaseLeaderboardScrollerHeight(ParentGrid.VerticalGap);
				heightAdded = false;
			}
		}

		public void SetInfo(string playFabId, string name, int score, int rank)
		{
			this.playFabId = playFabId;
			playerName = name;
			playerScore = score;
			playerRank = rank;
			if (string.IsNullOrEmpty(playFabId))
			{
				Show(false);
				return;
			}
			Show(true);
			bool isCurrentPlayer = playFabId.Equals(HatchManager.CurrentPlayer.PlayFabID);
			string format = (!isCurrentPlayer) ? "{0}" : string.Format("{0} ({1})", GetLocalizedPlayerName(), "{0}");
			if (name == null)
			{
				name = string.Empty;
			}
			string[] array = name.Split(new char[]
			{
				'|'
			});
			if (array != null && array.Length > 0)
			{
				playerName = string.Format(format, array[0]);
			}
			else
			{
				playerName = string.Format(format, name);
			}
			TextMeshHelper.UpdateTextMeshes(nameLabel, playerName, false);
			TextMeshHelper.UpdateTextMeshes(scoreLabel, string.Format("{0:n0}", score), false);
			if (rank >= 0)
			{
				SetRank(rank + 1);
			}
			else
			{
				SetRank(rank);
			}
			if (otherPlayerBackground != null)
			{
				otherPlayerBackground.enabled = !isCurrentPlayer;
			}
			if (currentPlayerBackground != null)
			{
				currentPlayerBackground.enabled = isCurrentPlayer;
			}
			if (currentPlayerInfoButton != null)
			{
				currentPlayerInfoButton.enabled = isCurrentPlayer;
			}
		}

		public void SetRewards(LootCrateType crateType, int coinAmount)
		{
			for (int i = 0; i < crateIcons.Length; i++)
			{
				if (crateIcons[i] != null)
				{
					crateIcons[i].SetActive(crateType != LootCrateType.None && i == Mathf.Clamp((int)crateType, 0, 6));
				}
			}
			if (coinPrizeContainer != null)
			{
				TextMeshHelper.UpdateTextMeshes(coinPrizeLabel, coinAmount.ToString(), false);
				coinPrizeContainer.gameObject.SetActive(coinAmount > 0);
			}
		}

		private void SetRank(int rank)
		{
			TextMeshHelper.ForceWrapText(rankLabel, (rank >= 0) ? rank.ToString() : "-", 3);
			rankLabel[0].transform.localScale = ((rank < 100) ? new Vector3(0.12f, 0.12f) : new Vector3(0.09f, 0.09f));
			if (rankIcons != null && trophyIcons != null)
			{
				if (rank < 0)
				{
					rank = 4;
				}
				for (int i = 0; i < rankIcons.Length; i++)
				{
					if (rankIcons[i] != null)
					{
						rankIcons[i].enabled = (i + 1 == Mathf.Clamp(rank, 1, 4));
					}
					if (i < trophyIcons.Length && trophyIcons[i] != null)
					{
						trophyIcons[i].enabled = (i + 1 == Mathf.Clamp(rank, 1, 4));
					}
				}
			}
		}

		private string GetLocalizedPlayerName()
		{
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve("YOUR_NAME_LEADERBOARDS", null);
			return localeParameters.translation;
		}

		public void VerticalScrollButtonActivate()
		{
			if (dialog != null && !string.IsNullOrEmpty(playFabId))
			{
				dialog.ShowPlayerInfo(playerName, playerScore, playerRank, playFabId);
			}
		}

		[SerializeField]
		private MeshRenderer[] rankIcons;

		[SerializeField]
		private MeshRenderer[] trophyIcons;

		[SerializeField]
		private GameObject[] crateIcons;

		private string playFabId = string.Empty;

		private string playerName = string.Empty;

		private int playerRank = int.MaxValue;

		private int playerScore;

		private TMP_Text[] nameLabel;

		private TMP_Text[] scoreLabel;

		private TextMeshPro[] rankLabel;

		private TMP_Text[] coinPrizeLabel;

		private MeshRenderer otherPlayerBackground;

		private MeshRenderer currentPlayerBackground;

		private MeshRenderer currentPlayerInfoButton;

		private Transform coinPrizeContainer;

		private LeaderboardDialog dialog;

		private bool heightAdded;
	}
}
