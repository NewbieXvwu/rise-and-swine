using System;
using System.Collections.Generic;
using UnityEngine;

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
			this.currentSpriteID = sprite.Id;
		}
		if (sprite2 != null)
		{
			this.currentEffectID = sprite2.Id;
		}
		this.countTf = base.transform.Find("Count");
		base.GetComponent<Collider>().enabled = false;
		this.SetCount(0, this.countTf);
		this.UpdateParameters();
		if (Singleton<VirtualCatalogManager>.IsInstantiated() && Singleton<VirtualCatalogManager>.Instance.HasCatalog)
		{
			this.UpdatePurchaseCount();
		}
		else
		{
			VirtualCatalogManager.onVirtualProductListParsed += this.UpdatePurchaseCount;
		}
	}

	private void OnDestroy()
	{
		VirtualCatalogManager.onVirtualProductListParsed -= this.UpdatePurchaseCount;
		if (this.offerTimeLocalizer != null)
		{
			this.offerTimeLocalizer.Dispose();
		}
	}

	private void UpdateParameters()
	{
		Button component = base.GetComponent<Button>();
		if (component)
		{
			string text = this.purchaseItem.ToString();
			List<MethodCaller.Parameter> parametersForInspector = component.MethodToCall.GetParametersForInspector();
			int count = parametersForInspector.Count;
			if (count == 4 && parametersForInspector[3].type != null)
			{
				component.MethodToCall.SetParameters(new object[]
				{
					text,
					this.currentSpriteID,
					this.currentEffectID,
					this.currentCount
				});
			}
			else if (count >= 3 && parametersForInspector[2].type != null)
			{
				component.MethodToCall.SetParameters(new object[]
				{
					text,
					this.currentSpriteID,
					this.currentCount
				});
			}
			else if (count >= 2 && parametersForInspector[1].type != null)
			{
				component.MethodToCall.SetParameters(new string[]
				{
					text,
					this.currentSpriteID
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
		if (this.IsCoinLootCrate(this.purchaseItem))
		{
			this.SetCount(1, this.countTf);
		}
		else
		{
			Dictionary<string, string> productRewards = Singleton<VirtualCatalogManager>.Instance.GetProductRewards(this.purchaseItem);
			if (productRewards != null)
			{
				foreach (KeyValuePair<string, string> pair in productRewards)
				{
					if (Enum.IsDefined(typeof(ShopBundleItem.BundleItemType), pair.Key))
					{
						this.currentCount = int.Parse(pair.Value);
						this.SetCount(this.currentCount, this.countTf);
						break;
					}
					if (pair.Key.Equals("WoodenCrate"))
					{
						this.SetCount(1, this.countTf);
						break;
					}
				}
			}
			else
			{
				this.SetCount(0, this.countTf);
			}
		}
		this.UpdateParameters();
	}

	private bool IsCoinLootCrate(ShopProduct type)
	{
		return type == ShopProduct.WoodenLootCrate || type == ShopProduct.MetalLootCrate || type == ShopProduct.GoldenLootCrate;
	}

	private void SetCount(int count, Transform countTrans)
	{
		if (count > 0 || this.currencyType != CurrencyType.SnoutCoin || this.purchaseItem != ShopProduct.Undefined)
		{
			base.GetComponent<Collider>().enabled = this.colliderEnabled;
			if (countTrans)
			{
				countTrans.GetComponent<SpriteText>().Text = ((count != 0) ? ("x" + count.ToString()) : string.Empty);
			}
		}
		else
		{
			base.GetComponent<Collider>().enabled = false;
			if (countTrans)
			{
				countTrans.GetComponent<SpriteText>().Text = string.Empty;
			}
		}
	}

	public void EnableCollider(bool enable = true)
	{
		this.colliderEnabled = enable;
	}

	public void Show(bool show)
	{
		base.gameObject.SetActive(show);
		if (base.transform.parent != null)
		{
			base.transform.parent.position += Vector3.right * ((!show) ? this.xOffsetOnDisable : (-this.xOffsetOnDisable));
		}
	}

	public void Purchase()
	{
		EventManager.Send(new ShopManager.PurchaseEvent(this.purchaseItem));
	}

	public void CheckOnSale()
	{
		this.isSaleItem = false;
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
