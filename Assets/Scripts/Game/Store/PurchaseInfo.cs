using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Ui;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;
using UnityEngine.Serialization;

namespace RiseAndSwine.Store
{
	public class PurchaseInfo : MonoBehaviour
	{
		private void Start()
		{
			Sprite sprite = null;
			Sprite sprite2 = null;
			Transform transform = base.transform.Find("Icon");
			Transform decoTransform = base.transform.Find("Deco");
			// The Buy buttons have no Icon or Deco child, and BuyWooden and BuyMetal no Deco.
			if (transform != null)
			{
				sprite = transform.GetComponent<Sprite>();
			}
			// See Icon above.
			if (decoTransform != null)
			{
				sprite2 = decoTransform.GetComponent<Sprite>();
			}
			if (sprite != null)
			{
				m_currentSpriteID = sprite.Id;
			}
			if (sprite2 != null)
			{
				m_currentEffectID = sprite2.Id;
			}
			m_countTransform = base.transform.Find("Count");
			GetComponent<Collider>().enabled = false;
			SetCount(0, m_countTransform);
			UpdateParameters();
			if (Singleton<VirtualCatalogManager>.IsInstantiated() && Singleton<VirtualCatalogManager>.Instance.HasCatalog)
			{
				UpdatePurchaseCount();
			}
			else
			{
				VirtualCatalogManager.onVirtualProductListParsed += UpdatePurchaseCount;
			}
		}

		private void OnDestroy()
		{
			VirtualCatalogManager.onVirtualProductListParsed -= UpdatePurchaseCount;
			if (m_offerTimeLocalizer != null)
			{
				m_offerTimeLocalizer.Dispose();
			}
		}

		// Writes the product to the item's button. Before the button had a
		// ShopAction this set its MethodCaller's parameters, branching on how
		// many the method took: four for ConfirmPurchase, one (the product
		// name) for ConfirmLootCratePurchase, none for a PurchaseInfoAction's
		// Purchase. The two- and three-parameter branches matched no button.
		private void UpdateParameters()
		{
			Button component = GetComponent<Button>();
			if (component && component.Action is ShopAction action)
			{
				action.SetPurchase(purchaseItem.ToString(), m_currentSpriteID, m_currentEffectID, m_currentCount);
			}
		}

		private void UpdatePurchaseCount()
		{
			if (IsCoinLootCrate(purchaseItem))
			{
				SetCount(1, m_countTransform);
			}
			else
			{
				Dictionary<string, string> productRewards = Singleton<VirtualCatalogManager>.Instance.GetProductRewards(purchaseItem);
				if (productRewards != null)
				{
					foreach (KeyValuePair<string, string> pair in productRewards)
					{
						if (Enum.IsDefined(typeof(ShopBundleItem.BundleItemType), pair.Key))
						{
							m_currentCount = int.Parse(pair.Value);
							SetCount(m_currentCount, m_countTransform);
							break;
						}
						if (pair.Key.Equals("WoodenCrate"))
						{
							SetCount(1, m_countTransform);
							break;
						}
					}
				}
				else
				{
					SetCount(0, m_countTransform);
				}
			}
			UpdateParameters();
		}

		private bool IsCoinLootCrate(ShopProduct type)
		{
			return type == ShopProduct.WoodenLootCrate || type == ShopProduct.MetalLootCrate || type == ShopProduct.GoldenLootCrate;
		}

		private void SetCount(int count, Transform countTrans)
		{
			if (count > 0 || currencyType != CurrencyType.SnoutCoin || purchaseItem != ShopProduct.Undefined)
			{
				GetComponent<Collider>().enabled = m_colliderEnabled;
				if (countTrans)
				{
					countTrans.GetComponent<SpriteText>().Text = ((count != 0) ? ("x" + count.ToString()) : string.Empty);
				}
			}
			else
			{
				GetComponent<Collider>().enabled = false;
				if (countTrans)
				{
					countTrans.GetComponent<SpriteText>().Text = string.Empty;
				}
			}
		}

		public void EnableCollider(bool enable = true)
		{
			m_colliderEnabled = enable;
		}

		public void Show(bool show)
		{
			gameObject.SetActive(show);
			if (transform.parent != null)
			{
				transform.parent.position += Vector3.right * ((!show) ? m_xOffsetOnDisable : (-m_xOffsetOnDisable));
			}
		}

		public void Purchase()
		{
			EventManager.Send(new ShopManager.PurchaseEvent(purchaseItem));
		}

		public void CheckOnSale()
		{
			m_isSaleItem = false;
		}

		public ShopProduct purchaseItem;

		[FormerlySerializedAs("saleItem")]
		[SerializeField]
		private ShopProduct m_saleItem;

		public CurrencyType currencyType = CurrencyType.SnoutCoin;

		public bool doUpdatePrice = true;

		[FormerlySerializedAs("isSaleItem")]
		[SerializeField]
		private bool m_isSaleItem;

		[FormerlySerializedAs("xOffsetOnDisable")]
		[SerializeField]
		private float m_xOffsetOnDisable;

		private int m_currentCount;

		private string m_currentSpriteID = string.Empty;

		private string m_currentEffectID = string.Empty;

		private Transform m_countTransform;

		private bool m_colliderEnabled = true;

		private RefreshLocalizer m_offerTimeLocalizer;

		private string m_currentSaleKey = string.Empty;
	}
}
