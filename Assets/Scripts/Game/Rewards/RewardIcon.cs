using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class RewardIcon : MonoBehaviour
	{
		public State ButtonState
		{
			get
			{
				return m_buttonState;
			}
		}

		public void Awake()
		{
			RefreshButtonImage();
		}

		public RewardIcon SetButtonState(State state)
		{
			m_buttonState = state;
			RefreshButtonImage();
			return this;
		}

		private void RefreshButtonImage()
		{
			State buttonState = m_buttonState;
			if (buttonState != RewardIcon.State.NotAvailable)
			{
				if (buttonState != RewardIcon.State.ClaimNow)
				{
					if (buttonState == RewardIcon.State.Claimed)
					{
						m_disabledSprite.SetActive(true);
						m_claimNowSprite.SetActive(false);
					}
				}
				else
				{
					m_disabledSprite.SetActive(false);
					m_claimNowSprite.SetActive(true);
				}
			}
			else
			{
				m_disabledSprite.SetActive(true);
				m_claimNowSprite.SetActive(false);
			}
		}

		public GameObject DisabledSprite => m_disabledSprite;

		public GameObject ClaimNowSprite => m_claimNowSprite;

		[FormerlySerializedAs("disabledSprite")]
		[SerializeField]
		private GameObject m_disabledSprite;

		[FormerlySerializedAs("claimNowSprite")]
		[SerializeField]
		private GameObject m_claimNowSprite;

		private State m_buttonState;

		public enum State
		{
			NotAvailable,
			ClaimNow,
			Claimed
		}
	}
}
