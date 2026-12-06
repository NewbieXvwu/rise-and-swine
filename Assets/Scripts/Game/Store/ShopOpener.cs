using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Store
{
	public class ShopOpener : MonoBehaviour
	{
		public void OpenShop()
		{
			if (Loader.isLoadingLevel || Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				return;
			}
			toggledGameObject.SetActive(false);
			Singleton<ShopManager>.Instance.OpenShopPage(delegate
			{
				toggledGameObject.SetActive(true);
			}, null);
		}

		[SerializeField]
		private GameObject toggledGameObject;
	}
}
