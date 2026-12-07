using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Gives the free loot crate of the shop.</summary>
	public sealed class FreeLootCrateAction : PressAction
	{
		[SerializeField]
		private FreeLootCrate m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.GiveReward();
		}
	}
}
