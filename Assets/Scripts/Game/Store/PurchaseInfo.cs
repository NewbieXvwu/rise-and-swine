using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Ui;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;

namespace RiseAndSwine.Store
{
	public class PurchaseInfo : MonoBehaviour
	{
		private void Start()
		{
			Sprite sprite = null;
			Sprite sprite2 = null;
			Transform transform = base.transform.Find("Icon");
			Transform transform2 = base.transform.Find("Deco");
			if (transform != null)
			{
				sprite = transform.GetComponent<Sprite>();
			}
			if (transform2 != null)
			{
				sprite2 = transform2.GetComponent<Sprite>();
			}
			if (sprite != null)
			{
				currentSpriteID = sprite.Id;
			}
			if (sprite2 != null)
			{
				currentEffectID = sprite2.Id;
			}
			countTf = base.transform.Find("Count");
			GetComponent<Collider>().enabled = false;
			SetCount(0, countTf);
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
			if (offerTimeLocalizer != null)
			{
				offerTimeLocalizer.Dispose();
			}
		}

		private void UpdateParameters()
		{
			Button component = GetComponent<Button>();
			if (component)
			{
				string text = purchaseItem.ToString();
				List<MethodCaller.Parameter> parametersForInspector = component.MethodToCall.GetParametersForInspector();
				int count = parametersForInspector.Count;
				if (count == 4 && parametersForInspector[3].type != null)
				{
					component.MethodToCall.SetParameters(new object[]
					{
						text,
						currentSpriteID,
						currentEffectID,
						currentCount
					});
				}
				else if (count >= 3 && parametersForInspector[2].type != null)
				{
					component.MethodToCall.SetParameters(new object[]
					{
						text,
						currentSpriteID,
						currentCount
					});
				}
				else if (count >= 2 && parametersForInspector[1].type != null)
				{
					component.MethodToCall.SetParameters(new string[]
					{
						text,
						currentSpriteID
					});
				}
				else if (count >= 1 && parametersForInspector[0].type != null)
				{
					component.MethodToCall.SetParameter(text);
				}
			}
		}

		private void UpdatePurchaseCount()
		{
			if (IsCoinLootCrate(purchaseItem))
			{
				SetCount(1, countTf);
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
							currentCount = int.Parse(pair.Value);
							SetCount(currentCount, countTf);
							break;
						}
						if (pair.Key.Equals("WoodenCrate"))
						{
							SetCount(1, countTf);
							break;
						}
					}
				}
				else
				{
					SetCount(0, countTf);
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
				GetComponent<Collider>().enabled = colliderEnabled;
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
			colliderEnabled = enable;
		}

		public void Show(bool show)
		{
			gameObject.SetActive(show);
			if (transform.parent != null)
			{
				transform.parent.position += Vector3.right * ((!show) ? xOffsetOnDisable : (-xOffsetOnDisable));
			}
		}

		public void Purchase()
		{
			EventManager.Send(new ShopManager.PurchaseEvent(purchaseItem));
		}

		public void CheckOnSale()
		{
			isSaleItem = false;
		}

		public ShopProduct purchaseItem;

		public ShopProduct saleItem;

		public CurrencyType currencyType = CurrencyType.SnoutCoin;

		public bool doUpdatePrice = true;

		public bool isSaleItem;

		public float xOffsetOnDisable;

		private int currentCount;

		private string currentSpriteID = string.Empty;

		private string currentEffectID = string.Empty;

		private Transform countTf;

		private bool colliderEnabled = true;

		private RefreshLocalizer offerTimeLocalizer;

		private string currentSaleKey = string.Empty;
	}
}
