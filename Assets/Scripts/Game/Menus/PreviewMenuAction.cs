using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>Opens the tutorial page of one of the level preview's objectives.</summary>
	public sealed class PreviewMenuAction : PressAction
	{
		[SerializeField]
		private PreviewMenu m_target;

		// The objective's slot, "1" to "3".
		[SerializeField]
		private string m_slot;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.OpenObjectiveTutorial(m_slot);
		}
	}
}
