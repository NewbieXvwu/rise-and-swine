using UnityEngine;

namespace RiseAndSwine.Ui
{
	/// <summary>
	/// Shows the tooltip of a TooltipInfo. A TooltipInfo that uses its
	/// button, and the sandbox level buttons of an Odyssey build, give the
	/// button one at run time (Set), where they called
	/// MethodCaller.SetMethod before.
	/// </summary>
	public sealed class TooltipInfoAction : PressAction
	{
		[SerializeField]
		private TooltipInfo m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Show();
		}

		/// <summary>What MethodCaller.SetMethod(target, method) did; for Button.SetAction.</summary>
		public TooltipInfoAction Set(TooltipInfo target)
		{
			RequireTarget(target);
			m_target = target;
			return this;
		}
	}
}
