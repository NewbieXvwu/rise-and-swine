using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Claims the main menu's free crate.</summary>
	public sealed class FreeCrateAdRewardAction : PressAction
	{
		[SerializeField]
		private FreeCrateAdReward m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.ClaimFreeCrate();
		}
	}
}
