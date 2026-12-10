using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Claims a doubled reward.</summary>
	public sealed class DoubleRewardButtonAction : PressAction
	{
		[SerializeField]
		private DoubleRewardButton m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.ClaimDoubleReward();
		}
	}
}
