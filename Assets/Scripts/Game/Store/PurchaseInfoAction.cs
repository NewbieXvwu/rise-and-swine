using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Store
{
	/// <summary>Buys the product of a shop item.</summary>
	public sealed class PurchaseInfoAction : PressAction
	{
		[SerializeField]
		private PurchaseInfo m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Purchase();
		}
	}
}
