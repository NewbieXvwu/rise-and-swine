using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Spins the loot wheel.</summary>
	public sealed class LootWheelAction : PressAction
	{
		[SerializeField]
		private LootWheel m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Spin();
		}
	}
}
