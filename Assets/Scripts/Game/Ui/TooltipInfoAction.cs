using UnityEngine;

namespace RiseAndSwine.Ui
{
	/// <summary>Shows the tooltip of a TooltipInfo.</summary>
	public sealed class TooltipInfoAction : PressAction
	{
		[SerializeField]
		private TooltipInfo m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Show();
		}
	}
}
