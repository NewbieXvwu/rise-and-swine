using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Closes the loot crate opening dialog.</summary>
	public sealed class LootCrateOpenDialogAction : PressAction
	{
		[SerializeField]
		private LootCrateOpenDialog m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Close();
		}
	}
}
