using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Claims the reward of the pig rescue popup.</summary>
	public sealed class RewardPigRescuePopupAction : PressAction
	{
		[SerializeField]
		private RewardPigRescuePopup m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.ClaimReward();
		}
	}
}
