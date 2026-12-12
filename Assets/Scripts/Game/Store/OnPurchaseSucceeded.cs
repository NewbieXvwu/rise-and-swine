using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Store
{
	public class OnPurchaseSucceeded : WPFMonoBehaviour
	{
		private void Awake()
		{
			GameObject gameObject = Instantiate<GameObject>(m_particlesPrefab);
			m_particles = gameObject.GetComponent<ParticleSystem>();
			m_particles.Stop();
			ShopManager.onPurchaseSucceeded += OnPurchase;
		}

		private void OnDestroy()
		{
			ShopManager.onPurchaseSucceeded -= OnPurchase;
		}

		private void OnPurchase(ShopProduct item)
		{
			for (int i = 0; i < m_items.Length; i++)
			{
				if (m_items[i] == item)
				{
					m_particles.transform.position = transform.position;
					m_particles.Play();
					Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinPurchase);
					if (m_buildMenu != null)
					{
						m_buildMenu.RefreshPowerUpCounts();
					}
					break;
				}
			}
		}

		[FormerlySerializedAs("buildMenu")]
		[SerializeField]
		private InGameBuildMenu m_buildMenu;
		public InGameBuildMenu BuildMenu { get => m_buildMenu; set => m_buildMenu = value; }

		[FormerlySerializedAs("items")]
		[SerializeField]
		private ShopProduct[] m_items;

		[FormerlySerializedAs("particlesPrefab")]
		[SerializeField]
		private GameObject m_particlesPrefab;

		private ParticleSystem m_particles;
	}
}
