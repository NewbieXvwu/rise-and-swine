using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Store
{
	/// <summary>
	/// Closes the shop, changes its page or asks to confirm a purchase. The
	/// purchase arguments of a shop item's button are written at run time by
	/// the item's PurchaseInfo (SetPurchase), as it wrote the parameters of
	/// the button's MethodCaller before.
	/// </summary>
	public sealed class ShopAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			Close = 1,
			ChangeShopPage = 2,
			ConfirmPurchase = 3,
			ConfirmLootCratePurchase = 4,
		}

		[SerializeField]
		private Shop m_target;

		[SerializeField]
		private Kind m_kind;

		[SerializeField]
		private string m_pageName;

		[SerializeField]
		private bool m_immediately;

		// The ShopProduct name, as a string because that is what Shop takes.
		[SerializeField]
		private string m_productName;

		[SerializeField]
		private string m_spriteId;

		[SerializeField]
		private string m_effectId;

		[SerializeField]
		private int m_count;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.Close:
					m_target.Close();
					break;
				case Kind.ChangeShopPage:
					m_target.ChangeShopPage(m_pageName, m_immediately);
					break;
				case Kind.ConfirmPurchase:
					m_target.ConfirmPurchase(m_productName, m_spriteId, m_effectId, m_count);
					break;
				case Kind.ConfirmLootCratePurchase:
					m_target.ConfirmLootCratePurchase(m_productName);
					break;
				default:
					Debug.LogError(nameof(ShopAction) + " on " + name + " has no kind", this);
					break;
			}
		}

		/// <summary>
		/// The product a shop item's button buys. ConfirmLootCratePurchase
		/// passes only the product name, so for it the other values are stored
		/// and never read, as they were never passed before.
		/// </summary>
		public void SetPurchase(string productName, string spriteId, string effectId, int count)
		{
			m_productName = productName;
			m_spriteId = spriteId;
			m_effectId = effectId;
			m_count = count;
		}
	}
}
