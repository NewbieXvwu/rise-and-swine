using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	/// <summary>Opens the king's favorite part dialog from the cake race menu's bubble.</summary>
	public sealed class KingsFavoriteBubbleAction : PressAction
	{
		[SerializeField]
		private KingsFavoriteBubble m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.OpenDialog();
		}
	}
}
