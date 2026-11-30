using UnityEngine;

public class ShopTabIndicator : MonoBehaviour
{
	private void OnEnable()
	{
		this.UpdateInidicator(ShopProduct.Undefined);
		ShopManager.onPurchaseSucceeded += this.UpdateInidicator;
	}

	private void OnDisable()
	{
		ShopManager.onPurchaseSucceeded -= this.UpdateInidicator;
	}

	private void UpdateInidicator(ShopProduct type)
	{
		if (Singleton<ShopManager>.IsInstantiated())
		{
			base.GetComponent<Renderer>().enabled = Singleton<ShopManager>.Instance.IsItemPurchased(this.m_purchaseItem);
		}
	}

	public ShopProduct m_purchaseItem;
}
