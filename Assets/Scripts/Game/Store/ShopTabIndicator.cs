using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Store
{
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
				GetComponent<Renderer>().enabled = Singleton<ShopManager>.Instance.IsItemPurchased(m_purchaseItem);
			}
		}

		[SerializeField]
		private ShopProduct m_purchaseItem;
	}
}
