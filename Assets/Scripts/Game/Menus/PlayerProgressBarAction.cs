using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>Levels the player up from the progress bar.</summary>
	public sealed class PlayerProgressBarAction : PressAction
	{
		[SerializeField]
		private PlayerProgressBar m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.LevelUp();
		}
	}
}
