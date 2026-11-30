using System;
using UnityEngine;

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
		NetworkManager instance = Singleton<NetworkManager>.Instance;
		instance.OnNetworkChange = (NetworkManager.OnNetworkChangedDelegate)Delegate.Combine(instance.OnNetworkChange, new NetworkManager.OnNetworkChangedDelegate(OnNetworkChange));
	}

	private void OnEnable()
	{
		if (string.IsNullOrEmpty(crateID))
		{
			UnityEngine.Object.Destroy(base.gameObject);
			return;
		}
		Initialize(isEnabled);
	}

	private void OnDestroy()
	{
		if (Singleton<NetworkManager>.IsInstantiated())
		{
			NetworkManager instance = Singleton<NetworkManager>.Instance;
			instance.OnNetworkChange = (NetworkManager.OnNetworkChangedDelegate)Delegate.Remove(instance.OnNetworkChange, new NetworkManager.OnNetworkChangedDelegate(OnNetworkChange));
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
		base.gameObject.SetActive(isEnabled);
	}

	public void GiveReward()
	{
		int @int = GameProgress.GetInt(crateID + crateType.ToString(), 0, GameProgress.Location.Local, null);
		if (@int <= 0)
		{
			GameProgress.SetInt(crateID + crateType.ToString(), @int + 1, GameProgress.Location.Local);
			WorkshopMenu.AnyLootCrateCollected = true;
			if (FreeLootCrate.OnFreeLootCrateCollected != null)
			{
				FreeLootCrate.OnFreeLootCrateCollected();
			}
			Camera hudCamera = Singleton<GuiManager>.Instance.FindCamera();
			LootCrate.SpawnLootCrateOpeningDialog(crateType, 1, hudCamera, null, new LootCrate.AnalyticData(crateID, "free", LootCrate.AdWatched.NotApplicaple));
		}
		base.gameObject.SetActive(false);
	}

	public static Action OnFreeLootCrateCollected;

	[SerializeField]
	private LootCrateType crateType;

	[SerializeField]
	private string crateID = string.Empty;

	private bool isEnabled;
}
