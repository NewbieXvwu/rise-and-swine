using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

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
			m_toggledGameObject.SetActive(false);
			Singleton<ShopManager>.Instance.OpenShopPage(delegate
			{
				m_toggledGameObject.SetActive(true);
			}, null);
		}

		[FormerlySerializedAs("toggledGameObject")]
		[SerializeField]
		private GameObject m_toggledGameObject;
	}
}
