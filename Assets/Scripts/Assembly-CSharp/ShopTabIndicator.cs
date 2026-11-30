using UnityEngine;

public class ShopTabIndicator : MonoBehaviour
{
	private void OnEnable()
	{
		UpdateInidicator(ShopProduct.Undefined);
		ShopManager.onPurchaseSucceeded += UpdateInidicator;
	}

	private void OnDisable()
	{
		ShopManager.onPurchaseSucceeded -= UpdateInidicator;
	}

	private void UpdateInidicator(ShopProduct type)
	{
		if (Singleton<ShopManager>.IsInstantiated())
		{
			base.GetComponent<Renderer>().enabled = Singleton<ShopManager>.Instance.IsItemPurchased(m_purchaseItem);
		}
	}

	public ShopProduct m_purchaseItem;
}
