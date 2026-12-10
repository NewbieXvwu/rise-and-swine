using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Offers the level complete screen's extra coins for a video.</summary>
	public sealed class ExtraCoinsRewardButtonAction : PressAction
	{
		[SerializeField]
		private ExtraCoinsRewardButton m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.OnPress();
		}
	}
}
