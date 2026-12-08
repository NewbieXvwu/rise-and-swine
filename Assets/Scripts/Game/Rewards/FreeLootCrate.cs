using System;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Online;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class FreeLootCrate : MonoBehaviour
	{
		public static bool FreeShopLootCrateCollected
		{
			get
			{
				return GameProgress.GetInt(ProgressKeys.FreeShopCrateWood, 0, GameProgress.Location.Local, null) > 0;
			}
		}

		private void Awake()
		{
			Singleton<NetworkManager>.Instance.CheckAccess(new NetworkManager.OnCheckResponseDelegate(OnCheckNetworkResponse));
			NetworkManager networkManager = Singleton<NetworkManager>.Instance;
			networkManager.OnNetworkChange += new NetworkManager.OnNetworkChangedDelegate(OnNetworkChange);
		}

		private void OnEnable()
		{
			if (string.IsNullOrEmpty(m_crateId))
			{
				Destroy(gameObject);
				return;
			}
			Initialize(m_isEnabled);
		}

		private void OnDestroy()
		{
			if (Singleton<NetworkManager>.IsInstantiated())
			{
				NetworkManager networkManager = Singleton<NetworkManager>.Instance;
				networkManager.OnNetworkChange -= new NetworkManager.OnNetworkChangedDelegate(OnNetworkChange);
				Singleton<NetworkManager>.Instance.UnsubscribeFromResponse(new NetworkManager.OnCheckResponseDelegate(OnCheckNetworkResponse));
			}
		}

		private void OnCheckNetworkResponse(bool hasNetwork)
		{
			Singleton<NetworkManager>.Instance.UnsubscribeFromResponse(new NetworkManager.OnCheckResponseDelegate(OnCheckNetworkResponse));
			Initialize(hasNetwork);
		}

		private void OnNetworkChange(bool hasNetwork)
		{
			Initialize(hasNetwork);
		}

		private void Initialize(bool enable)
		{
			m_isEnabled = (GameProgress.GetInt(ProgressKeys.FreeCrateCollected(m_crateId, LootCrateSaveNames.Of(m_crateType)), 0, GameProgress.Location.Local, null) == 0 && enable);
			gameObject.SetActive(m_isEnabled);
		}

		public void GiveReward()
		{
			int collectedCount = GameProgress.GetInt(ProgressKeys.FreeCrateCollected(m_crateId, LootCrateSaveNames.Of(m_crateType)), 0, GameProgress.Location.Local, null);
			if (collectedCount <= 0)
			{
				GameProgress.SetInt(ProgressKeys.FreeCrateCollected(m_crateId, LootCrateSaveNames.Of(m_crateType)), collectedCount + 1, GameProgress.Location.Local);
				WorkshopMenu.AnyLootCrateCollected = true;
				if (FreeLootCrate.OnFreeLootCrateCollected != null)
				{
					FreeLootCrate.OnFreeLootCrateCollected();
				}
				Camera rewardCamera = Singleton<GuiManager>.Instance.FindCamera();
				LootCrate.SpawnLootCrateOpeningDialog(m_crateType, 1, rewardCamera, null, new LootCrate.AnalyticData(m_crateId, "free", LootCrate.AdWatched.NotApplicaple));
			}
			gameObject.SetActive(false);
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			FreeLootCrate.OnFreeLootCrateCollected = null;
		}

		public static event Action OnFreeLootCrateCollected;

		[FormerlySerializedAs("crateType")]
		[SerializeField]
		private LootCrateType m_crateType;

		[FormerlySerializedAs("crateID")]
		[SerializeField]
		private string m_crateId = string.Empty;

		private bool m_isEnabled;
	}
}
