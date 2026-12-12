using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Messages;
using RiseAndSwine.Rewards;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using GridLayout = RiseAndSwine.Ui.GridLayout;
using UnityEngine.Serialization;

namespace RiseAndSwine.Online
{
	public class LeaderboardEntry : MonoBehaviour, IVerticalScrollButtonReceiver
	{
		// A rank row has four tier icons. Two digits fit at the larger scale,
		// three at the smaller one, and a rank is wrapped after this many
		// characters.
		private const int RankIconCount = 4;
		private const int RankCharactersPerLine = 3;
		private const int ThreeDigitRankThreshold = 100;
		private const float TwoDigitRankScale = 0.12f;
		private const float ThreeDigitRankScale = 0.09f;

		public GridLayout ParentGrid { get; set; }

		private void Awake()
		{
			Transform transform = base.transform.Find("PlayerLabel");
			if (transform != null)
			{
				m_nameLabel = transform.GetComponentsInChildren<TMP_Text>();
				WorldText.DisableRichText(m_nameLabel);
			}
			else
			{
				Debug.LogError("LeaderboardEntry: no PlayerLabel child", this);
			}
			transform = base.transform.Find("ScoreLabel");
			if (transform != null)
			{
				m_scoreLabel = transform.GetComponentsInChildren<TMP_Text>();
			}
			else
			{
				Debug.LogError("LeaderboardEntry: no ScoreLabel child", this);
			}
			transform = base.transform.Find("RankLabel");
			if (transform != null)
			{
				m_rankLabel = transform.GetComponentsInChildren<TextMeshPro>();
			}
			else
			{
				Debug.LogError("LeaderboardEntry: no RankLabel child", this);
			}
			transform = base.transform.Find("Background");
			if (transform != null)
			{
				m_otherPlayerBackground = transform.GetComponent<MeshRenderer>();
			}
			else
			{
				Debug.LogError("LeaderboardEntry: no Background child", this);
			}
			transform = base.transform.Find("BackgroundYou");
			if (transform != null)
			{
				m_currentPlayerBackground = transform.GetComponent<MeshRenderer>();
			}
			else
			{
				Debug.LogError("LeaderboardEntry: no BackgroundYou child", this);
			}
			transform = base.transform.Find("BackgroundYou/InfoButton");
			if (transform != null)
			{
				m_currentPlayerInfoButton = transform.GetComponent<MeshRenderer>();
			}
			else
			{
				Debug.LogError("LeaderboardEntry: no BackgroundYou/InfoButton child", this);
			}
			m_coinPrizeContainer = base.transform.Find("CoinPrize");
			transform = m_coinPrizeContainer.Find("Amount");
			if (transform != null)
			{
				m_coinPrizeLabel = transform.GetComponentsInChildren<TMP_Text>();
			}
			else
			{
				Debug.LogError("LeaderboardEntry: no CoinPrize/Amount child", this);
			}
			m_coinPrizeContainer.gameObject.SetActive(false);
		}

		public void Init(LeaderboardDialog parentDialog)
		{
			m_dialog = parentDialog;
			gameObject.SetActive(false);
			m_heightAdded = false;
		}

		public void Show(bool show = true)
		{
			gameObject.SetActive(show);
			if (show && !m_heightAdded)
			{
				m_dialog.IncreaseLeaderboardScrollerHeight(ParentGrid.VerticalGap);
				m_heightAdded = true;
			}
			else if (!show && m_heightAdded)
			{
				m_dialog.DecreaseLeaderboardScrollerHeight(ParentGrid.VerticalGap);
				m_heightAdded = false;
			}
		}

		public void SetInfo(string playFabId, string name, int score, int rank)
		{
			m_playFabId = playFabId;
			m_playerName = name;
			m_playerScore = score;
			m_playerRank = rank;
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
				m_playerName = string.Format(format, array[0]);
			}
			else
			{
				m_playerName = string.Format(format, name);
			}
			TextMeshHelper.UpdateTextMeshes(m_nameLabel, m_playerName, false);
			TextMeshHelper.UpdateTextMeshes(m_scoreLabel, string.Format("{0:n0}", score), false);
			if (rank >= 0)
			{
				SetRank(rank + 1);
			}
			else
			{
				SetRank(rank);
			}
			if (m_otherPlayerBackground != null)
			{
				m_otherPlayerBackground.enabled = !isCurrentPlayer;
			}
			if (m_currentPlayerBackground != null)
			{
				m_currentPlayerBackground.enabled = isCurrentPlayer;
			}
			if (m_currentPlayerInfoButton != null)
			{
				m_currentPlayerInfoButton.enabled = isCurrentPlayer;
			}
		}

		public void SetRewards(LootCrateType crateType, int coinAmount)
		{
			for (int i = 0; i < m_crateIcons.Length; i++)
			{
				if (m_crateIcons[i] != null)
				{
					m_crateIcons[i].SetActive(crateType != LootCrateType.None && i == Mathf.Clamp((int)crateType, 0, (int)LootCrateType.Marble));
				}
			}
			if (m_coinPrizeContainer != null)
			{
				TextMeshHelper.UpdateTextMeshes(m_coinPrizeLabel, coinAmount.ToString(), false);
				m_coinPrizeContainer.gameObject.SetActive(coinAmount > 0);
			}
		}

		private void SetRank(int rank)
		{
			TextMeshHelper.ForceWrapText(m_rankLabel, (rank >= 0) ? rank.ToString() : "-", RankCharactersPerLine);
			m_rankLabel[0].transform.localScale = ((rank < ThreeDigitRankThreshold) ? new Vector3(TwoDigitRankScale, TwoDigitRankScale) : new Vector3(ThreeDigitRankScale, ThreeDigitRankScale));
			if (m_rankIcons != null && m_trophyIcons != null)
			{
				if (rank < 0)
				{
					// An unranked entry lights the last icon.
					rank = RankIconCount;
				}
				for (int i = 0; i < m_rankIcons.Length; i++)
				{
					if (m_rankIcons[i] != null)
					{
						m_rankIcons[i].enabled = (i + 1 == Mathf.Clamp(rank, 1, RankIconCount));
					}
					if (i < m_trophyIcons.Length && m_trophyIcons[i] != null)
					{
						m_trophyIcons[i].enabled = (i + 1 == Mathf.Clamp(rank, 1, RankIconCount));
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
			if (m_dialog != null && !string.IsNullOrEmpty(m_playFabId))
			{
				m_dialog.ShowPlayerInfo(m_playerName, m_playerScore, m_playerRank, m_playFabId);
			}
		}

		[FormerlySerializedAs("rankIcons")]
		[SerializeField]
		private MeshRenderer[] m_rankIcons;

		[FormerlySerializedAs("trophyIcons")]
		[SerializeField]
		private MeshRenderer[] m_trophyIcons;

		[FormerlySerializedAs("crateIcons")]
		[SerializeField]
		private GameObject[] m_crateIcons;

		private string m_playFabId = string.Empty;

		private string m_playerName = string.Empty;

		private int m_playerRank = int.MaxValue;

		private int m_playerScore;

		private TMP_Text[] m_nameLabel;

		private TMP_Text[] m_scoreLabel;

		private TextMeshPro[] m_rankLabel;

		private TMP_Text[] m_coinPrizeLabel;

		private MeshRenderer m_otherPlayerBackground;

		private MeshRenderer m_currentPlayerBackground;

		private MeshRenderer m_currentPlayerInfoButton;

		private Transform m_coinPrizeContainer;

		private LeaderboardDialog m_dialog;

		private bool m_heightAdded;
	}
}
