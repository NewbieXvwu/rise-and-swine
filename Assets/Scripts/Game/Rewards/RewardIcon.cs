using UnityEngine;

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
						disabledSprite.SetActive(true);
						claimNowSprite.SetActive(false);
					}
				}
				else
				{
					disabledSprite.SetActive(false);
					claimNowSprite.SetActive(true);
				}
			}
			else
			{
				disabledSprite.SetActive(true);
				claimNowSprite.SetActive(false);
			}
		}

		[SerializeField]
		public GameObject disabledSprite;

		[SerializeField]
		public GameObject claimNowSprite;

		private State m_buttonState;

		public enum State
		{
			NotAvailable,
			ClaimNow,
			Claimed
		}
	}
}
