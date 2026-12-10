using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Online
{
	/// <summary>Closes the cake race season end dialog. It hides TextDialog.Close with new.</summary>
	public sealed class LeaderboardSeasonEndDialogAction : PressAction
	{
		[SerializeField]
		private LeaderboardSeasonEndDialog m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Close();
		}
	}
}
