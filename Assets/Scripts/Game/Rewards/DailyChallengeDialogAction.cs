using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>
	/// Closes the daily challenge, opens one of its levels or its loot crate
	/// shop, or runs one of its cheats.
	/// </summary>
	public sealed class DailyChallengeDialogAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			Close = 1,
			OpenChallengeLevel = 2,
			ChangeDays = 3,
			ChangeLootCrate = 4,
			OpenLootCrateShop = 5,
		}

		[SerializeField]
		private DailyChallengeDialog m_target;

		[SerializeField]
		private Kind m_kind;

		// The challenge's index, 0 to 2.
		[SerializeField]
		private int m_challengeIndex;

		public override Component Target => m_target;

		/// <summary>Which method a press calls.</summary>
		public Kind CurrentKind => m_kind;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.Close:
					m_target.Close();
					break;
				case Kind.OpenChallengeLevel:
					m_target.OpenChallengeLevel(m_challengeIndex);
					break;
				case Kind.ChangeDays:
					m_target.ChangeDays();
					break;
				case Kind.ChangeLootCrate:
					m_target.ChangeLootCrate();
					break;
				case Kind.OpenLootCrateShop:
					m_target.OpenLootCrateShop();
					break;
				default:
					Debug.LogError(nameof(DailyChallengeDialogAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
