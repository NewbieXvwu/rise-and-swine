using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	/// <summary>
	/// Closes the king's favorite part dialog. It hides TextDialog.Close with
	/// new, which the MethodCaller reached, so a TextDialogAction would not.
	/// </summary>
	public sealed class KingsFavoriteDialogAction : PressAction
	{
		[SerializeField]
		private KingsFavoriteDialog m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Close();
		}
	}
}
