using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Opens, unlocks or collects the loot crate in a slot, as its state says.</summary>
	public sealed class LootCrateSlotAction : PressAction
	{
		[SerializeField]
		private LootCrateSlot m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.OnSlotPressed();
		}
	}
}
