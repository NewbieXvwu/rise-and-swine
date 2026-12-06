using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using UnityEngine;

namespace RiseAndSwine.Store
{
	public class OnPurchaseSucceeded : WPFMonoBehaviour
	{
		private void Awake()
		{
			GameObject gameObject = Instantiate<GameObject>(particlesPrefab);
			particles = gameObject.GetComponent<ParticleSystem>();
			particles.Stop();
			ShopManager.onPurchaseSucceeded += OnPurchase;
		}

		private void OnDestroy()
		{
			ShopManager.onPurchaseSucceeded -= OnPurchase;
		}

		private void OnPurchase(ShopProduct item)
		{
			for (int i = 0; i < items.Length; i++)
			{
				if (items[i] == item)
				{
					particles.transform.position = transform.position;
					particles.Play();
					Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinPurchase);
					if (buildMenu != null)
					{
						buildMenu.RefreshPowerUpCounts();
					}
					break;
				}
			}
		}

		public InGameBuildMenu buildMenu;

		[SerializeField]
		private ShopProduct[] items;

		[SerializeField]
		private GameObject particlesPrefab;

		private ParticleSystem particles;
	}
}
