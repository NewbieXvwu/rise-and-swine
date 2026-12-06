using System;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Online;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class FreeLootCrate : MonoBehaviour
	{
		public static bool FreeShopLootCrateCollected
		{
			get
			{
				return GameProgress.GetInt("FreeShopCrateWood", 0, GameProgress.Location.Local, null) > 0;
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
			if (string.IsNullOrEmpty(crateID))
			{
				Destroy(gameObject);
				return;
			}
			Initialize(isEnabled);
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
			isEnabled = (GameProgress.GetInt(crateID + crateType.ToString(), 0, GameProgress.Location.Local, null) == 0 && enable);
			gameObject.SetActive(isEnabled);
		}

		public void GiveReward()
		{
			int collectedCount = GameProgress.GetInt(crateID + crateType.ToString(), 0, GameProgress.Location.Local, null);
			if (collectedCount <= 0)
			{
				GameProgress.SetInt(crateID + crateType.ToString(), collectedCount + 1, GameProgress.Location.Local);
				WorkshopMenu.AnyLootCrateCollected = true;
				if (FreeLootCrate.OnFreeLootCrateCollected != null)
				{
					FreeLootCrate.OnFreeLootCrateCollected();
				}
				Camera rewardCamera = Singleton<GuiManager>.Instance.FindCamera();
				LootCrate.SpawnLootCrateOpeningDialog(crateType, 1, rewardCamera, null, new LootCrate.AnalyticData(crateID, "free", LootCrate.AdWatched.NotApplicaple));
			}
			gameObject.SetActive(false);
		}

		public static Action OnFreeLootCrateCollected;

		[SerializeField]
		private LootCrateType crateType;

		[SerializeField]
		private string crateID = string.Empty;

		private bool isEnabled;
	}
}
