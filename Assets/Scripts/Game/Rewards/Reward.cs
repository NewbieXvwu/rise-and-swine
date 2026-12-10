using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class Reward : MonoBehaviour
	{
		public RewardIcon RewardIcon
		{
			get
			{
				return m_rewardIcon;
			}
		}

		public TextMeshPro RewardCount
		{
			get
			{
				return m_countText;
			}
		}

		private void Awake()
		{
			m_countText = m_rewardCount.GetComponent<TextMeshPro>();
			UpdateBackground(false);
		}

		private void UpdateBackground(bool lit = false)
		{
			m_rewardBackground.SetActive(!lit);
			m_rewardBackgroundLit.SetActive(lit);
		}

		public void SetRewards(List<DailyReward> rewards)
		{
			if (m_rewardIcon != null)
			{
				Destroy(m_rewardIcon.gameObject);
			}
			if (rewards.Count > 1)
			{
				m_rewardIcon = ((GameObject)Instantiate(Resources.Load("UI/Amazon/RewardBundle"))).GetComponent<RewardIcon>();
				SetRewardCount(0, "x");
			}
			else
			{
				if (rewards.Count <= 0)
				{
					return;
				}
				m_rewardIcon = Instantiate<GameObject>(GetRewardPrefab(rewards[0].Prize)).GetComponent<RewardIcon>();
				SetRewardCount(rewards[0].PrizeCount, "x");
			}
			m_rewardIcon.transform.parent = transform;
			m_rewardIcon.transform.localPosition = m_rewardPosition.localPosition;
			m_rewardIcon.SetButtonState(RewardIcon.State.NotAvailable);
		}

		public GameObject GetRewardPrefab(PrizeType prizeType)
		{
			if (m_rewardPrefabs == null)
			{
				m_rewardPrefabs = new Dictionary<PrizeType, GameObject>();
			}
			if (m_rewardPrefabs.ContainsKey(prizeType))
			{
				return m_rewardPrefabs[prizeType];
			}
			GameObject gameObject = null;
			switch (prizeType)
			{
				case PrizeType.SuperGlue:
					gameObject = (Resources.Load("UI/Amazon/RewardSuperGlue") as GameObject);
					break;
				case PrizeType.SuperMagnet:
					gameObject = (Resources.Load("UI/Amazon/RewardSuperMagnet") as GameObject);
					break;
				case PrizeType.TurboCharge:
					gameObject = (Resources.Load("UI/Amazon/RewardTurboCharger") as GameObject);
					break;
				case PrizeType.SuperMechanic:
					gameObject = (Resources.Load("UI/Amazon/RewardSuperMechanic") as GameObject);
					break;
				case PrizeType.NightVision:
					gameObject = (Resources.Load("UI/Amazon/RewardNightVision") as GameObject);
					break;
			}
			m_rewardPrefabs.Add(prizeType, gameObject);
			return gameObject;
		}

		public void SetState(RewardIcon.State newState)
		{
			if (m_rewardIcon == null)
			{
				return;
			}
			m_rewardIcon.SetButtonState(newState);
			m_claimedIcon.SetActive(newState == RewardIcon.State.Claimed);
			m_countText.gameObject.SetActive(newState != RewardIcon.State.Claimed);
			UpdateBackground(newState == RewardIcon.State.ClaimNow);
		}

		public void SetDayText(string textKey, int day)
		{
		}

		public void SetRewardCount(int count, string prefix = "x")
		{
			if (m_countText == null)
			{
				return;
			}
			if (count > 0)
			{
				m_countText.GetComponent<Renderer>().enabled = true;
				m_countText.text = string.Format("{0}{1}", prefix, count);
			}
			else
			{
				m_countText.text = string.Empty;
				m_countText.GetComponent<Renderer>().enabled = false;
			}
		}

		[FormerlySerializedAs("rewardPosition")]
		[SerializeField]
		private Transform m_rewardPosition;

		[FormerlySerializedAs("rewardCount")]
		[SerializeField]
		private GameObject m_rewardCount;

		[FormerlySerializedAs("claimedIcon")]
		[SerializeField]
		private GameObject m_claimedIcon;

		[FormerlySerializedAs("rewardBG")]
		[SerializeField]
		private GameObject m_rewardBackground;

		[FormerlySerializedAs("rewardBGLit")]
		[SerializeField]
		private GameObject m_rewardBackgroundLit;

		private TextMeshPro m_countText;

		private RewardIcon m_rewardIcon;

		private Dictionary<PrizeType, GameObject> m_rewardPrefabs;
	}
}
