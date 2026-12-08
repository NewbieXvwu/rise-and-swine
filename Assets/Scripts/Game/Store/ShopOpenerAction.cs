using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Store
{
	/// <summary>Opens the shop from a menu's shop button.</summary>
	public sealed class ShopOpenerAction : PressAction
	{
		[SerializeField]
		private ShopOpener m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.OpenShop();
		}
	}
}
