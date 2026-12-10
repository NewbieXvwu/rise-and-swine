using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	/// <summary>
	/// Closes the cake race locked dialog. It hides TextDialog.Close with new,
	/// which the MethodCaller reached, so a TextDialogAction would not.
	/// </summary>
	public sealed class CakeRaceLockedDialogAction : PressAction
	{
		[SerializeField]
		private CakeRaceLockedDialog m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Close();
		}
	}
}
