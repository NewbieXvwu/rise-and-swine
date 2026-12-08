using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Closes the loot wheel's reward screen.</summary>
	public sealed class LootWheelRewardingRoutineAction : PressAction
	{
		[SerializeField]
		private LootWheelRewardingRoutine m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.OnPressed();
		}
	}
}
