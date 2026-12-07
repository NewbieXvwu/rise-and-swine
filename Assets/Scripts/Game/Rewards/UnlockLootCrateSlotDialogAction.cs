using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Unlocks a loot crate slot or discards the crate that has no slot.</summary>
	public sealed class UnlockLootCrateSlotDialogAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			TryToUnlock = 1,
			DiscardCrate = 2,
		}

		[SerializeField]
		private UnlockLootCrateSlotDialog m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.TryToUnlock:
					m_target.TryToUnlock();
					break;
				case Kind.DiscardCrate:
					m_target.DiscardCrate();
					break;
				default:
					Debug.LogError(nameof(UnlockLootCrateSlotDialogAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
