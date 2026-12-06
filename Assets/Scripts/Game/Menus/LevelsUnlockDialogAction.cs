using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public sealed class LevelsUnlockDialogAction : PressAction
	{
		[SerializeField]
		private LevelsUnlockDialog m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.DismissDialog();
		}
	}
}
