using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Unlocks a loot crate slot, starts unlocking it, discards the crate that has no slot, or closes the dialog.</summary>
	public sealed class UnlockLootCrateSlotDialogAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			TryToUnlock = 1,
			DiscardCrate = 2,
			Close = 3,
			StartUnlockingNow = 4,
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
				case Kind.Close:
					m_target.Close();
					break;
				case Kind.StartUnlockingNow:
					m_target.StartUnlockingNow();
					break;
				default:
					Debug.LogError(nameof(UnlockLootCrateSlotDialogAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
