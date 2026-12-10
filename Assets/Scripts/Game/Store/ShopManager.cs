using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Store
{
	// The shop only spends snout coins now. This replaces the old IAP manager:
	// it keeps the shop page alive and hands out the catalog item after a coin
	// purchase, with no store, product list or restore path.
	public class ShopManager : Singleton<ShopManager>
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			ShopManager.onPurchaseSucceeded = null;
			ShopManager.onPurchaseFailed = null;
		}

		public static event PurchaseSucceeded onPurchaseSucceeded;

		public static event PurchaseFailed onPurchaseFailed;

		private void Awake()
		{
			SetAsPersistant();
			EventManager.Connect(this, new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
			EventManager.Connect(this, new EventManager.OnEvent<LevelLoadedEvent>(OnLevelLoadedEvent));
		}

		private void Start()
		{
			CreatePages();
		}

		private void OnPlayerChanged(PlayerChangedEvent data)
		{
			CreatePages();
		}

		private void CreatePages()
		{
			if (m_shopPageInstance != null)
			{
				m_shop = null;
				Destroy(m_shopPageInstance);
			}
			m_shopPageInstance = Instantiate<GameObject>(m_shopPage);
			m_shopPageInstance.transform.parent = transform;
			m_shopPageInstance.transform.localPosition = Vector3.zero;
			m_shopPageInstance.SetActive(false);
			m_shop = GetShop();
		}

		private void OnLevelLoadedEvent(LevelLoadedEvent data)
		{
			if (data.currentGameState != GameManager.GameState.MainMenu)
			{
				return;
			}
			// Crates earned in a previous session are opened once on the main menu.
			string[] names = Enum.GetNames(typeof(LootCrateType));
			for (int i = 0; i < names.Length - 1; i++)
			{
				int lootcrateAmount = GameProgress.GetLootcrateAmount((LootCrateType)i);
				if (lootcrateAmount > 0)
				{
					WorkshopMenu.AnyLootCrateCollected = true;
					Camera hudCamera = Singleton<GuiManager>.Instance.FindCamera();
					LootCrate.SpawnLootCrateOpeningDialog((LootCrateType)i, lootcrateAmount, hudCamera, null, new LootCrate.AnalyticData("restored", "0", LootCrate.AdWatched.NotApplicaple));
				}
			}
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
			EventManager.Disconnect(new EventManager.OnEvent<LevelLoadedEvent>(OnLevelLoadedEvent));
		}

		public void UpdatePosition()
		{
			const float shopDepthFromGuiCamera = 10f;
			transform.position = Singleton<GuiManager>.Instance.FindCamera().transform.position + Vector3.forward * shopDepthFromGuiCamera;
		}

		public bool SnoutCoinPurchasable(ShopProduct type)
		{
			return !string.IsNullOrEmpty(ShopManager.GetCatalogId(type));
		}

		public int SnoutCoinPrice(ShopProduct type)
		{
			int price = Singleton<VirtualCatalogManager>.Instance.GetProductPrice(type);
			return (price < 0) ? int.MaxValue : price;
		}

		public void PurchaseItem(ShopProduct type)
		{
			if (!SnoutCoinPurchasable(type))
			{
				UnityEngine.Debug.LogError("[ShopManager] No catalog entry for " + type);
				ShopManager.NotifyPurchaseFailed(type);
				return;
			}
			int price = Singleton<VirtualCatalogManager>.Instance.GetProductPrice(type);
			if (price <= 0)
			{
				UnityEngine.Debug.LogError("[ShopManager] Invalid snout coin price for " + type);
				ShopManager.NotifyPurchaseFailed(type);
				return;
			}
			// A one-off unlock must never charge twice: the shop row stays clickable
			// until its price refresh lands, and the delivery below would fail.
			if (IsItemPurchased(type))
			{
				ShopManager.NotifyPurchaseFailed(type);
				return;
			}
			if (!GameProgress.UseSnoutCoins(price))
			{
				ShopManager.NotifyPurchaseFailed(type);
				return;
			}
			if (!DeliverItem(type))
			{
				ShopManager.NotifyPurchaseFailed(type);
				return;
			}
			Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse);
			if (ShopManager.onPurchaseSucceeded != null)
			{
				ShopManager.onPurchaseSucceeded(type);
			}
		}

		private static void NotifyPurchaseFailed(ShopProduct type)
		{
			if (ShopManager.onPurchaseFailed != null)
			{
				ShopManager.onPurchaseFailed(type);
			}
		}

		private bool DeliverItem(ShopProduct product)
		{
			int purchaseItemTypeCount = GetPurchaseItemTypeCount(product);
			switch (product)
			{
				case ShopProduct.Undefined:
					return false;
				case ShopProduct.UnlockFullVersion:
					if (GameProgress.GetFullVersionUnlocked())
					{
						return false;
					}
					GameProgress.SetFullVersionUnlocked(true);
					break;
				case ShopProduct.UnlockSpecialSandbox:
					TryGiveFreeCrate(ProgressKeys.SpecialSandboxGoldenCrate, "fod");
					if (GameProgress.GetSandboxUnlocked("S-F"))
					{
						return false;
					}
					GameProgress.SetSandboxUnlocked("S-F", true);
					GameProgress.UnlockButton("EpisodeButtonSandbox");
					break;
				case ShopProduct.BlueprintSmall:
				case ShopProduct.BlueprintMedium:
				case ShopProduct.BlueprintLarge:
				case ShopProduct.BlueprintHuge:
				case ShopProduct.BlueprintSingle:
					GameProgress.AddBluePrints(purchaseItemTypeCount);
					break;
				case ShopProduct.SuperGlueSmall:
				case ShopProduct.SuperGlueMedium:
				case ShopProduct.SuperGlueLarge:
				case ShopProduct.SuperGlueHuge:
				case ShopProduct.SuperGlueSingle:
					GameProgress.AddSuperGlue(purchaseItemTypeCount);
					break;
				case ShopProduct.SuperMagnetSmall:
				case ShopProduct.SuperMagnetMedium:
				case ShopProduct.SuperMagnetLarge:
				case ShopProduct.SuperMagnetHuge:
				case ShopProduct.SuperMagnetSingle:
					GameProgress.AddSuperMagnet(purchaseItemTypeCount);
					break;
				case ShopProduct.TurboChargeSmall:
				case ShopProduct.TurboChargeMedium:
				case ShopProduct.TurboChargeLarge:
				case ShopProduct.TurboChargeHuge:
				case ShopProduct.TurboChargeSingle:
					GameProgress.AddTurboCharge(purchaseItemTypeCount);
					break;
				case ShopProduct.PermanentBlueprint:
					if (GameProgress.GetPermanentBlueprint())
					{
						return false;
					}
					GameProgress.SetPermanentBlueprint(true);
					break;
				case ShopProduct.NightVisionSmall:
				case ShopProduct.NightVisionMedium:
				case ShopProduct.NightVisionLarge:
				case ShopProduct.NightVisionHuge:
				case ShopProduct.NightVisionSingle:
					GameProgress.AddNightVision(purchaseItemTypeCount);
					break;
				case ShopProduct.BundleStarterPack:
				case ShopProduct.BundleMediumPack:
				case ShopProduct.BundleBigPack:
				case ShopProduct.BundleHugePack:
					{
						ShopBundleItem[] rewards = Singleton<VirtualCatalogManager>.Instance.GetProductRewardsAsBundleItems(product);
						for (int i = 0; i < rewards.Length; i++)
						{
							AddBundleItem(rewards[i]);
						}
						break;
					}
				case ShopProduct.WoodenLootCrate:
				case ShopProduct.MetalLootCrate:
				case ShopProduct.GoldenLootCrate:
				case ShopProduct.WoodenLootCrateSale:
					{
						LootCrateType crateType = LootCrateType.Wood;
						if (product == ShopProduct.MetalLootCrate)
						{
							crateType = LootCrateType.Metal;
						}
						else if (product == ShopProduct.GoldenLootCrate)
						{
							crateType = LootCrateType.Gold;
						}
						string price = Singleton<VirtualCatalogManager>.Instance.GetProductPrice(product).ToString();
						GiveLootCrate(crateType, 1, price, "shop");
						break;
					}
				default:
					UnityEngine.Debug.LogError("[ShopManager] Cannot deliver " + product);
					return false;
			}
			return true;
		}

		private void AddBundleItem(ShopBundleItem item)
		{
			switch (item.type)
			{
				case ShopBundleItem.BundleItemType.Blueprint:
					GameProgress.AddBluePrints(item.count);
					break;
				case ShopBundleItem.BundleItemType.SuperGlue:
					GameProgress.AddSuperGlue(item.count);
					break;
				case ShopBundleItem.BundleItemType.SuperMagnet:
					GameProgress.AddSuperMagnet(item.count);
					break;
				case ShopBundleItem.BundleItemType.TurboCharge:
					GameProgress.AddTurboCharge(item.count);
					break;
				case ShopBundleItem.BundleItemType.NightVision:
					GameProgress.AddNightVision(item.count);
					break;
			}
		}

		private void TryGiveFreeCrate([SaveKey] string key, string analyticName)
		{
			if (!GameProgress.GetBool(key, false, GameProgress.Location.Local, null))
			{
				GiveLootCrate(LootCrateType.Gold, 1, "free", analyticName);
				GameProgress.SetBool(key, true, GameProgress.Location.Local);
			}
		}

		private void GiveLootCrate(LootCrateType crateType, int amount, string price, string gainType)
		{
			GameProgress.AddLootcrate(crateType, amount);
			WorkshopMenu.AnyLootCrateCollected = true;
			Camera hudCamera = Singleton<GuiManager>.Instance.FindCamera();
			LootCrate.SpawnLootCrateOpeningDialog(crateType, amount, hudCamera, null, new LootCrate.AnalyticData(gainType, price, LootCrate.AdWatched.NotApplicaple));
		}

		public int GetPurchaseItemTypeCount(ShopProduct type)
		{
			if (SnoutCoinPurchasable(type))
			{
				Dictionary<string, string> productRewards = Singleton<VirtualCatalogManager>.Instance.GetProductRewards(type);
				if (productRewards != null)
				{
					foreach (KeyValuePair<string, string> pair in productRewards)
					{
						if (Enum.IsDefined(typeof(ShopBundleItem.BundleItemType), pair.Key))
						{
							return int.Parse(pair.Value);
						}
					}
					return 0;
				}
				return 0;
			}
			if (IsBundleProduct(type))
			{
				return 1;
			}
			return 0;
		}

		public bool IsBundleProduct(ShopProduct type)
		{
			return type == ShopProduct.BundleStarterPack || type == ShopProduct.BundleMediumPack || type == ShopProduct.BundleBigPack || type == ShopProduct.BundleHugePack;
		}

		public bool IsItemPurchased(ShopProduct type)
		{
			if (type == ShopProduct.UnlockFullVersion)
			{
				return GameProgress.GetFullVersionUnlocked();
			}
			if (type == ShopProduct.UnlockSpecialSandbox)
			{
				return GameProgress.GetSandboxUnlocked("S-F");
			}
			if (type == ShopProduct.PermanentBlueprint)
			{
				return GameProgress.GetPermanentBlueprint();
			}
			return false;
		}

		public bool IsShopPageOpened()
		{
			return m_shopPageInstance != null && m_shopPageInstance.activeInHierarchy;
		}

		public void OpenShopPage(Action onClose, string pageName = null)
		{
			m_shopPageInstance.GetComponent<Shop>().Open(onClose, pageName);
		}

		public Shop GetShop()
		{
			if (m_shop == null && m_shopPageInstance != null)
			{
				m_shop = m_shopPageInstance.GetComponent<Shop>();
			}
			return m_shop;
		}

		public static string GetCatalogId(ShopProduct type)
		{
			switch (type)
			{
				case ShopProduct.BlueprintSingle:
					return "supermechanic_single";
				case ShopProduct.BlueprintSmall:
					return "supermechanic_small";
				case ShopProduct.BlueprintMedium:
					return "supermechanic_medium";
				case ShopProduct.BlueprintLarge:
					return "supermechanic_large";
				case ShopProduct.BlueprintHuge:
					return "supermechanic_huge";
				case ShopProduct.SuperGlueSingle:
					return "superglue_single";
				case ShopProduct.SuperGlueSmall:
					return "superglue_small";
				case ShopProduct.SuperGlueMedium:
					return "superglue_medium";
				case ShopProduct.SuperGlueLarge:
					return "superglue_large";
				case ShopProduct.SuperGlueHuge:
					return "superglue_huge";
				case ShopProduct.SuperMagnetSingle:
					return "supermagnet_single";
				case ShopProduct.SuperMagnetSmall:
					return "supermagnet_small";
				case ShopProduct.SuperMagnetMedium:
					return "supermagnet_medium";
				case ShopProduct.SuperMagnetLarge:
					return "supermagnet_large";
				case ShopProduct.SuperMagnetHuge:
					return "supermagnet_huge";
				case ShopProduct.TurboChargeSingle:
					return "turbocharge_single";
				case ShopProduct.TurboChargeSmall:
					return "turbocharge_small";
				case ShopProduct.TurboChargeMedium:
					return "turbocharge_medium";
				case ShopProduct.TurboChargeLarge:
					return "turbocharge_large";
				case ShopProduct.TurboChargeHuge:
					return "turbocharge_huge";
				case ShopProduct.NightVisionSingle:
					return "nightvision_single";
				case ShopProduct.NightVisionSmall:
					return "nightvision_small";
				case ShopProduct.NightVisionMedium:
					return "nightvision_medium";
				case ShopProduct.NightVisionLarge:
					return "nightvision_large";
				case ShopProduct.NightVisionHuge:
					return "nightvision_huge";
				case ShopProduct.BundleStarterPack:
					return "bundle_small";
				case ShopProduct.BundleMediumPack:
					return "bundle_medium";
				case ShopProduct.BundleBigPack:
					return "bundle_big";
				case ShopProduct.BundleHugePack:
					return "bundle_huge";
				case ShopProduct.UnlockSpecialSandbox:
					return "special_sandbox";
				case ShopProduct.PermanentBlueprint:
					return "mechanic";
				case ShopProduct.WoodenLootCrate:
					return "lootcrate_wooden";
				case ShopProduct.MetalLootCrate:
					return "lootcrate_metal";
				case ShopProduct.GoldenLootCrate:
					return "lootcrate_golden";
				case ShopProduct.WoodenLootCrateSale:
					return "lootcrate_wooden_sale";
				case ShopProduct.Undefined:
					return string.Empty;
			}
			UnityEngine.Debug.LogError("[ShopManager] No catalog id for " + type);
			return string.Empty;
		}

		public delegate void PurchaseSucceeded(ShopProduct type);

		public delegate void PurchaseFailed(ShopProduct type);

		public class PurchaseEvent : EventManager.Event
		{
			public PurchaseEvent(ShopProduct itemType)
			{
				this.itemType = itemType;
			}

			public ShopProduct itemType;
		}

		[FormerlySerializedAs("m_ShopPage")]
		[SerializeField]
		private GameObject m_shopPage;

		private GameObject m_shopPageInstance;

		private Shop m_shop;
	}
}
