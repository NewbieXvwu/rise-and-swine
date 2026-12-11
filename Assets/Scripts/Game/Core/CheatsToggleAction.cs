using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>Shows or hides a dialog's cheat buttons.</summary>
	public sealed class CheatsToggleAction : PressAction
	{
		[SerializeField]
		private CheatsToggle m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Toggle();
		}
	}
}
