using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using TMPro;
using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;

namespace RiseAndSwine.Store
{
	public class Shop : WPFMonoBehaviour
	{
		private void Awake()
		{
			m_pageScroller = GetComponent<PageScroller>();
			m_pageScroller.PageCount = m_pages.Length;
			m_pageScroller.OnPageChanged += OnPageChanged;
			m_currentPage = 0;
			m_pageScroller.SetPage(m_currentPage);
			if (m_currentPage == 0)
			{
				OnPageChanged(-1, m_currentPage);
			}
			m_BestValueRibbon.SetActive(false);
			m_MostPopularRibbon.SetActive(false);
			EventManager.Connect(new EventManager.OnEvent<ShopManager.PurchaseEvent>(OnPurchaseItem));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<ShopManager.PurchaseEvent>(OnPurchaseItem));
			if (m_subscribedToPurchaseEvents)
			{
				ShopManager.onPurchaseSucceeded -= OnPurchaseSucceeded;
				ShopManager.onPurchaseSucceeded -= UnlockScreen;
				ShopManager.onPurchaseFailed -= UnlockScreen;
				m_subscribedToPurchaseEvents = false;
			}
			if (m_LockOverlay != null)
			{
				Destroy(m_LockOverlay);
			}
		}

		private void Start()
		{
			m_isStarted = true;
			LayoutItems();
			UpdateAllData();
		}

		private void OnEnable()
		{
			if (m_isStarted)
			{
				UpdateAllData();
			}
			if (!m_subscribedToPurchaseEvents)
			{
				ShopManager.onPurchaseSucceeded += OnPurchaseSucceeded;
				ShopManager.onPurchaseSucceeded += UnlockScreen;
				ShopManager.onPurchaseFailed += UnlockScreen;
				m_subscribedToPurchaseEvents = true;
			}
			KeyListener.keyReleased += HandleKeyReleased;
			Singleton<KeyListener>.Instance.GrabFocus(this);
			UpdateLowerButtons(GameProgress.GetInt(ProgressKeys.LastShopPage, 0, GameProgress.Location.Local, null));
			UpdateBestPrices();
		}

		private void LockScreen()
		{
			m_LockOverlay.transform.parent = transform.parent;
			m_LockOverlay.SetActive(true);
			EventManager.Send(new UIEvent(UIEvent.Type.ShopLockedScreen));
		}

		public void UnlockScreen(ShopProduct type = ShopProduct.Undefined)
		{
			m_LockOverlay.SetActive(false);
			EventManager.Send(new UIEvent(UIEvent.Type.ShopUnlockedScreen));
		}

		private void UpdateAllData()
		{
			if (!m_isProductListHandlerAttached)
			{
				VirtualCatalogManager.onVirtualProductListParsed += OnVirtualProductListParsed;
				m_isProductListHandlerAttached = true;
			}
			UpdatePrices(CurrencyType.SnoutCoin, true);
			UpdatePurchasedCounters();
		}

		private void HandleKeyReleased(KeyCode keyCode)
		{
			if (keyCode == KeyCode.Escape && !m_LockOverlay.activeSelf)
			{
				Close();
			}
		}

		private void OnDisable()
		{
			if (m_isProductListHandlerAttached)
			{
				VirtualCatalogManager.onVirtualProductListParsed -= OnVirtualProductListParsed;
				m_isProductListHandlerAttached = false;
			}
			if (m_subscribedToPurchaseEvents)
			{
				ShopManager.onPurchaseSucceeded -= OnPurchaseSucceeded;
				ShopManager.onPurchaseSucceeded -= UnlockScreen;
				ShopManager.onPurchaseFailed -= UnlockScreen;
				m_subscribedToPurchaseEvents = false;
			}
			KeyListener.keyReleased -= HandleKeyReleased;
			if (Singleton<KeyListener>.IsInstantiated())
			{
				Singleton<KeyListener>.Instance.ReleaseFocus(this);
			}
		}

		private void OnVirtualProductListParsed()
		{
			UpdatePrices(CurrencyType.SnoutCoin, false);
			UpdatePurchasedCounters();
		}

		private void UpdateBestPrices()
		{
			List<ShopRibbon> ribbons = new List<ShopRibbon>();
			Dictionary<string, string> ribbonConfig = Singleton<GameConfigurationManager>.Instance.GetValues("shop_ribbons");
			if (ribbonConfig == null)
			{
				return;
			}
			foreach (KeyValuePair<string, string> pair in ribbonConfig)
			{
				string[] pathParts = pair.Key.Split(new char[]
				{
					'/'
				});
				if (pathParts.Length >= 2)
				{
					ShopRibbon ribbon = new ShopRibbon();
					if (pathParts[0].Equals("Android"))
					{
						ribbon.platform = RuntimePlatform.Android;
						ribbon.itemId = string.Empty;
						for (int i = 1; i < pathParts.Length; i++)
						{
							if (i > 1)
							{
								ShopRibbon ribbonWithSlash = ribbon;
								ribbonWithSlash.itemId += "/";
							}
							ShopRibbon ribbonWithPart = ribbon;
							ribbonWithPart.itemId += pathParts[i];
						}
						int ribbonValue;
						if (int.TryParse(pair.Value, out ribbonValue) && Enum.IsDefined(typeof(ShopRibbon.Ribbon), ribbonValue))
						{
							ribbon.ribbonType = (ShopRibbon.Ribbon)ribbonValue;
							ribbons.Add(ribbon);
						}
					}
				}
			}
			m_ribbons = ribbons.ToArray();
			UpdateRibbons();
		}

		public string GetFormattedPrice(ShopProduct purchaseType)
		{
			int productPrice = Singleton<VirtualCatalogManager>.Instance.GetProductPrice(purchaseType);
			if (productPrice < 0)
			{
				return null;
			}
			return string.Format("[snout] {0}", productPrice);
		}

		private void UpdatePrices(CurrencyType updateType = CurrencyType.SnoutCoin, bool updateAll = false)
		{
			if (!updateAll && (updateType != CurrencyType.SnoutCoin || !Singleton<VirtualCatalogManager>.IsInstantiated()))
			{
				return;
			}
			PurchaseInfo[] componentsInChildren = gameObject.GetComponentsInChildren<PurchaseInfo>();
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				if (updateAll || componentsInChildren[i].currencyType == updateType)
				{
					SetPriceIndicator(componentsInChildren[i], GetFormattedPrice(componentsInChildren[i].purchaseItem));
				}
			}
		}

		public void SetPriceIndicator(PurchaseInfo infoData, string formattedPrice = null)
		{
			if (infoData.purchaseItem == ShopProduct.Undefined)
			{
				infoData.Show(false);
				return;
			}
			Transform price = infoData.transform.FindChildRecursively("Price");
			Transform saleTransform = infoData.transform.Find("Sale");
			// Only items on sale have a Sale marker.
			if (saleTransform != null)
			{
				saleTransform.gameObject.SetActive(false);
			}
			Vector3 priceOffset = -Vector3.right * price.transform.localPosition.x;
			Transform purchasedIndicator = price.FindChildOrInstantiate("PurchasedIndicator", m_purchasedIndicator, price.transform.position + priceOffset, price.transform.rotation);
			Transform hideIfPurchasedTransform = infoData.transform.Find("HideIfPurchased");
			Renderer priceInfoRenderer = infoData.GetComponent<Renderer>();
			if (priceInfoRenderer != null)
			{
				Renderer[] indicatorRenderers = purchasedIndicator.GetComponentsInChildren<Renderer>();
				for (int i = 0; i < indicatorRenderers.Length; i++)
				{
					indicatorRenderers[i].sortingLayerID = priceInfoRenderer.sortingLayerID;
				}
			}
			purchasedIndicator.gameObject.SetActive(false);
			bool isPurchased = Singleton<ShopManager>.Instance.IsItemPurchased(infoData.purchaseItem);
			Renderer[] priceRenderers = price.GetComponentsInChildren<Renderer>();
			for (int j = 0; j < 2; j++)
			{
				if ((infoData.doUpdatePrice || isPurchased) && j < priceRenderers.Length && priceRenderers[j] != null)
				{
					priceRenderers[j].enabled = false;
				}
			}
			if (isPurchased)
			{
				infoData.EnableCollider(false);
				purchasedIndicator.gameObject.SetActive(true);
				// Only some items have parts to hide once bought.
				if (hideIfPurchasedTransform != null)
				{
					hideIfPurchasedTransform.gameObject.SetActive(false);
				}
				Button priceButton = infoData.GetComponent<Button>();
				if (priceButton != null)
				{
					Destroy(priceButton);
				}
			}
			else if (!string.IsNullOrEmpty(formattedPrice))
			{
				infoData.EnableCollider(true);
				TextMeshPro[] priceTexts = price.GetComponentsInChildren<TextMeshPro>();
				for (int k = 0; k < priceTexts.Length; k++)
				{
					if (k < priceRenderers.Length && priceRenderers[k] != null)
					{
						priceRenderers[k].enabled = infoData.doUpdatePrice;
					}
					if (infoData.doUpdatePrice && priceTexts[k] != null)
					{
						priceTexts[k].text = formattedPrice;
						TextMeshSpriteIcons.EnsureSpriteIcon(priceTexts[k]);
					}
				}
			}
			else
			{
				infoData.EnableCollider(false);
				for (int l = 0; l < 2; l++)
				{
					if (l < priceRenderers.Length && priceRenderers[l] != null)
					{
						priceRenderers[l].enabled = false;
					}
				}
			}
		}

		private bool IsPowerUpPage(string pageName)
		{
			return pageName.Equals("SuperGlue") || pageName.Equals("TurboCharge") || pageName.Equals("SuperMagnet") || pageName.Equals("SuperBluePrints") || pageName.Equals("NightVisions");
		}

		public void ChangeShopPage(string pageName, bool immediatly = false)
		{
			bool isPowerUpsPage = pageName.Equals("PowerUps");
			bool isPowerUp = IsPowerUpPage(pageName);
			bool currentIsPowerUp = IsPowerUpPage(m_pages[m_currentPage].name);
			if ((isPowerUp || isPowerUpsPage) && isPowerUpsPage && !currentIsPowerUp)
			{
				pageName = "SuperGlue";
			}
			for (int i = 0; i < m_pages.Length; i++)
			{
				if (m_pages[i].name == pageName)
				{
					if (immediatly)
					{
						GetComponent<PageScroller>().SetPage(i);
					}
					else
					{
						GetComponent<PageScroller>().ScrollToPage(i);
					}
					UpdateLowerButtons(i);
					break;
				}
			}
		}

		private void UpdateLowerButtons(int page)
		{
			m_currentPage = page;
		}

		private void UpdateRibbons()
		{
			if (m_ribbons == null || m_ribbons.Length <= 0)
			{
				return;
			}
			for (int i = 0; i < m_ribbons.Length; i++)
			{
				m_ribbons[i].ribbon = AddRibbon(m_ribbons[i]);
			}
		}

		private GameObject AddRibbon(ShopRibbon ribbon)
		{
			Transform page = m_ShopItems.transform.Find("Pages/" + ribbon.itemId);
			// A ribbon for an item that has no page (or a hidden one) is not shown.
			if (!page || !page.gameObject.activeInHierarchy)
			{
				return null;
			}
			string ribbonName = string.Empty;
			GameObject ribbonPrefab = null;
			ShopRibbon.Ribbon ribbonType = ribbon.ribbonType;
			if (ribbonType != ShopRibbon.Ribbon.BestValue)
			{
				if (ribbonType == ShopRibbon.Ribbon.MostPopular)
				{
					ribbonName = "MostPopularRibbon";
					ribbonPrefab = m_MostPopularRibbon;
				}
			}
			else
			{
				ribbonName = "BestValueRibbon";
				ribbonPrefab = m_BestValueRibbon;
			}
			if (string.IsNullOrEmpty(ribbonName))
			{
				return null;
			}
			Transform existingRibbon = page.Find(ribbonName);
			GameObject ribbonObject;
			// Find or make: the ribbon is made the first time.
			if (existingRibbon == null)
			{
				ribbonObject = Instantiate<GameObject>(ribbonPrefab);
				ribbonObject.name = ribbonName;
			}
			else
			{
				ribbonObject = existingRibbon.gameObject;
			}
			Vector3 pagePosition = page.position;
			ribbonObject.transform.position = pagePosition + Vector3.back;
			ribbonObject.transform.parent = page;
			ribbonObject.SetActive(true);
			return ribbonObject;
		}

		public void UpdatePurchasedCounters()
		{
			if (m_ShopToolBar == null)
			{
				return;
			}
			Transform pages = m_ShopToolBar.transform.Find("Pages");
			int childIndex = pages.childCount;
			while (--childIndex >= 0)
			{
				Transform page = pages.GetChild(childIndex);
				Transform counterText = page.Find("Counter/Text");
				// Only the pages of countable items have a counter.
				if (counterText)
				{
					if (page.name == "SuperGlue")
					{
						counterText.GetComponent<TextMeshPro>().text = GameProgress.SuperGlueCount().ToString();
					}
					else if (page.name == "SuperMagnet")
					{
						counterText.GetComponent<TextMeshPro>().text = GameProgress.SuperMagnetCount().ToString();
					}
					else if (page.name == "TurboCharge")
					{
						counterText.GetComponent<TextMeshPro>().text = GameProgress.TurboChargeCount().ToString();
					}
					else if (page.name == "SuperBluePrints")
					{
						counterText.GetComponent<TextMeshPro>().text = GameProgress.BluePrintCount().ToString();
					}
					else if (page.name == "NightVisions")
					{
						counterText.GetComponent<TextMeshPro>().text = GameProgress.NightVisionCount().ToString();
					}
				}
			}
		}

		private void LayoutItems()
		{
			float pageWidth = 2f * WPFMonoBehaviour.hudCamera.orthographicSize * (float)Screen.width / (float)Screen.height;
			for (int i = 0; i < m_pages.Length; i++)
			{
				Vector3 localPosition = m_pages[i].transform.localPosition;
				localPosition.x = (float)i * pageWidth;
				m_pages[i].transform.localPosition = localPosition;
				m_pages[i].SetActive(true);
			}
		}

		private void OnPageChanged(int oldPage, int newPage)
		{
			const float selectedTabHeight = 0.4f;
			Transform pages = m_ShopToolBar.transform.Find("Pages");
			if (oldPage >= 0)
			{
				Transform oldPageTransform = pages.GetChild(oldPage);
				Vector3 localPosition = oldPageTransform.localPosition;
				localPosition.y = 0f;
				StartCoroutine(MoveTo(oldPageTransform, oldPageTransform.localPosition, localPosition));
			}
			if (newPage >= 0)
			{
				Transform newPageTransform = pages.GetChild(newPage);
				Vector3 newPagePosition = newPageTransform.localPosition;
				newPagePosition.y = selectedTabHeight;
				StartCoroutine(MoveTo(newPageTransform, newPageTransform.localPosition, newPagePosition));
			}
			UpdateLowerButtons(newPage);
		}

		private void OnPurchaseSucceeded(ShopProduct type)
		{
			UpdatePurchasedCounters();
			if (gameObject.activeInHierarchy)
			{
				StartCoroutine(WaitAndUpdate());
			}
		}

		private IEnumerator WaitAndUpdate()
		{
			yield return null;
			UpdatePrices(CurrencyType.SnoutCoin, false);
			yield break;
		}

		public void Open(Action onClose, string pageName = null)
		{
			if (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				Close();
				return;
			}
			Singleton<ShopManager>.Instance.UpdatePosition();
			if (onClose != null)
			{
				m_onClose += onClose;
			}
			if (!gameObject.activeSelf)
			{
				EventManager.Send(new UIEvent(UIEvent.Type.OpenIapMenu));
				gameObject.SetActive(true);
			}
			LayoutItems();
			if (!string.IsNullOrEmpty(pageName))
			{
				ChangeShopPage(pageName, true);
			}
			else
			{
				ChangeShopPage("LootCrates", true);
			}
		}

		public void Close()
		{
			if (gameObject.activeSelf)
			{
				EventManager.Send(new UIEvent(UIEvent.Type.CloseIapMenu));
				gameObject.SetActive(false);
			}
			if (m_onClose != null)
			{
				m_onClose();
			}
			m_onClose = null;
		}

		public void ConfirmSinglePurchase(string inAppPurchaseItemTypeAsString, string spriteID, string effectID, int itemCount, Action onClose)
		{
			if (Enum.IsDefined(typeof(ShopProduct), inAppPurchaseItemTypeAsString))
			{
				ShopProduct inAppPurchaseItemType = (ShopProduct)Enum.Parse(typeof(ShopProduct), inAppPurchaseItemTypeAsString);
				int price = Singleton<VirtualCatalogManager>.Instance.GetProductPrice(inAppPurchaseItemType);
				string itemKey = ItemLocalizationKey(inAppPurchaseItemType);
				string productLocalizationKey = Singleton<VirtualCatalogManager>.Instance.GetProductLocalizationKey(inAppPurchaseItemType);
				ShowConfirmationPopup(Singleton<GameManager>.Instance.gameData.m_purchaseProductConfirmDialog, inAppPurchaseItemTypeAsString, spriteID, effectID, itemKey, productLocalizationKey, price, itemCount, () => GameProgress.SnoutCoinCount() >= price, onClose);
			}
		}

		public void ConfirmPurchase(string inAppPurchaseItemTypeAsString, string spriteID, string effectID, int itemCount)
		{
			if (Enum.IsDefined(typeof(ShopProduct), inAppPurchaseItemTypeAsString))
			{
				ShopProduct inAppPurchaseItemType = (ShopProduct)Enum.Parse(typeof(ShopProduct), inAppPurchaseItemTypeAsString);
				int price = Singleton<VirtualCatalogManager>.Instance.GetProductPrice(inAppPurchaseItemType);
				string itemKey = ItemLocalizationKey(inAppPurchaseItemType);
				string productLocalizationKey = Singleton<VirtualCatalogManager>.Instance.GetProductLocalizationKey(inAppPurchaseItemType);
				ShowConfirmationPopup(Singleton<GameManager>.Instance.gameData.m_purchaseProductConfirmDialog, inAppPurchaseItemTypeAsString, spriteID, effectID, itemKey, productLocalizationKey, price, itemCount, () => GameProgress.SnoutCoinCount() >= price, null);
			}
		}

		public void ConfirmLootCratePurchase(string inAppPurchaseItemTypeAsString)
		{
			if (Enum.IsDefined(typeof(ShopProduct), inAppPurchaseItemTypeAsString))
			{
				ShopProduct inAppPurchaseItemType = (ShopProduct)Enum.Parse(typeof(ShopProduct), inAppPurchaseItemTypeAsString);
				int price = Singleton<VirtualCatalogManager>.Instance.GetProductPrice(inAppPurchaseItemType);
				string itemKey = ItemLocalizationKey(inAppPurchaseItemType);
				string productLocalizationKey = Singleton<VirtualCatalogManager>.Instance.GetProductLocalizationKey(inAppPurchaseItemType);
				ShowConfirmationPopup(Singleton<GameManager>.Instance.gameData.m_purchaseLootcrateConfirmDialog, inAppPurchaseItemTypeAsString, string.Empty, string.Empty, itemKey, productLocalizationKey, price, 0, () => GameProgress.SnoutCoinCount() >= price, null);
			}
		}

		private string ItemLocalizationKey(ShopProduct type)
		{
			switch (type)
			{
				case ShopProduct.BlueprintSmall:
				case ShopProduct.BlueprintMedium:
				case ShopProduct.BlueprintLarge:
				case ShopProduct.BlueprintHuge:
				case ShopProduct.BlueprintUltimate:
				case ShopProduct.BlueprintSingle:
					return "IAP_BLUEPRINT";
				case ShopProduct.SuperGlueSmall:
				case ShopProduct.SuperGlueMedium:
				case ShopProduct.SuperGlueLarge:
				case ShopProduct.SuperGlueHuge:
				case ShopProduct.SuperGlueUltimate:
				case ShopProduct.SuperGlueSingle:
					return "IAP_SUPER_GLUE";
				case ShopProduct.SuperMagnetSmall:
				case ShopProduct.SuperMagnetMedium:
				case ShopProduct.SuperMagnetLarge:
				case ShopProduct.SuperMagnetHuge:
				case ShopProduct.SuperMagnetUltimate:
				case ShopProduct.SuperMagnetSingle:
					return "IAP_SUPER_MAGNET";
				case ShopProduct.TurboChargeSmall:
				case ShopProduct.TurboChargeMedium:
				case ShopProduct.TurboChargeLarge:
				case ShopProduct.TurboChargeHuge:
				case ShopProduct.TurboChargeUltimate:
				case ShopProduct.TurboChargeSingle:
					return "IAP_TURBO_CHARGE";
				case ShopProduct.BundleStarterPack:
				case ShopProduct.BundleMediumPack:
				case ShopProduct.BundleBigPack:
				case ShopProduct.BundleHugePack:
					return "IAP_BUNDLE";
				case ShopProduct.NightVisionSmall:
				case ShopProduct.NightVisionMedium:
				case ShopProduct.NightVisionLarge:
				case ShopProduct.NightVisionHuge:
				case ShopProduct.NightVisionUltimate:
				case ShopProduct.NightVisionSingle:
					return "IAP_NIGHTVISION";
				case ShopProduct.WoodenLootCrate:
				case ShopProduct.WoodenLootCrateSale:
					return "IAP_WOODEN_LOOTCRATE";
				case ShopProduct.MetalLootCrate:
				case ShopProduct.MetalLootCrateSale:
					return "IAP_METAL_LOOTCRATE";
				case ShopProduct.GoldenLootCrate:
				case ShopProduct.GoldenLootCrateSale:
				case ShopProduct.GoldenLootCratePack:
					return "IAP_GOLD_LOOTCRATE";
			}
			return string.Empty;
		}

		private void ShowConfirmationPopup(GameObject dialogPrefab, string inAppPurchaseItemTypeAsString, string spriteID, string effectID, string itemKey, string descriptionKey, int cost, int itemCount, Func<bool> requirements, Action onClose = null)
		{
			if (dialogPrefab != null && m_confirmDialog == null)
			{
				const float confirmationDepthFromHudCamera = 5f;
				GameObject popup = Instantiate<GameObject>(dialogPrefab);
				popup.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * confirmationDepthFromHudCamera;
				m_confirmDialog = popup.GetComponent<PurchaseProductConfirmDialog>();
				m_confirmDialog.Close();
			}
			if (m_confirmDialog != null)
			{
				m_confirmDialog.ItemCount = itemCount;
				m_confirmDialog.ItemSpriteID = spriteID;
				m_confirmDialog.EffectSpriteID = effectID;
				m_confirmDialog.Cost = cost;
				m_confirmDialog.ShowConfirmEnabled = null;
				m_confirmDialog.ItemLocalizationKey = itemKey;
				m_confirmDialog.ItemDescriptionKey = descriptionKey;
				m_confirmDialog.Open();
				bool wasShopOpen = gameObject.activeSelf;
				m_confirmDialog.SetOnConfirm(delegate
				{
					if (requirements())
					{
						PurchaseItem(inAppPurchaseItemTypeAsString);
					}
					else
					{
						if (wasShopOpen)
						{
							gameObject.SetActive(true);
						}
						m_confirmDialog.Close();
						NotEnoughCoinsPopup.Show();
					}
				});
				m_confirmDialog.onClose += delegate ()
				{
					if (onClose != null)
					{
						onClose();
					}
					Destroy(m_confirmDialog.gameObject);
				};
			}
		}

		private void OnPurchaseItem(ShopManager.PurchaseEvent data)
		{
			PurchaseItem(data.itemType.ToString());
		}

		public void PurchaseItem(string inAppPurchaseItemTypeAsString)
		{
			if (!m_subscribedToPurchaseEvents)
			{
				ShopManager.onPurchaseSucceeded += OnPurchaseSucceeded;
				ShopManager.onPurchaseSucceeded += UnlockScreen;
				ShopManager.onPurchaseFailed += UnlockScreen;
				m_subscribedToPurchaseEvents = true;
			}
			if (!Enum.IsDefined(typeof(ShopProduct), inAppPurchaseItemTypeAsString))
			{
				return;
			}
			ShopProduct purchaseId = (ShopProduct)Enum.Parse(typeof(ShopProduct), inAppPurchaseItemTypeAsString);
			if (string.IsNullOrEmpty(GetFormattedPrice(purchaseId)))
			{
				UnityEngine.Debug.LogError("[Shop] No snout coin price for " + purchaseId);
				return;
			}
			// Rows that buy straight from the shop have no confirm dialog, so an
			// unaffordable charge has to say why nothing happened.
			if (GameProgress.SnoutCoinCount() < Singleton<VirtualCatalogManager>.Instance.GetProductPrice(purchaseId))
			{
				NotEnoughCoinsPopup.Show();
				return;
			}
			LockScreen();
			Singleton<ShopManager>.Instance.PurchaseItem(purchaseId);
		}

		private IEnumerator MoveTo(Transform target, Vector3 from, Vector3 to)
		{
			const float tabSlideSeconds = 0.15f;
			float elapsed = 0f;
			while (target.gameObject.activeInHierarchy && elapsed < tabSlideSeconds)
			{
				target.localPosition = Vector3.Lerp(from, to, elapsed / tabSlideSeconds);
				yield return null;
				elapsed += Time.unscaledDeltaTime;
			}
			target.localPosition = to;
			yield break;
		}

		public GameObject m_SelectionBack;

		public GameObject m_BestValueRibbon;

		public GameObject m_MostPopularRibbon;

		public GameObject m_ShopItems;

		public GameObject m_ShopToolBar;

		public GameObject m_scrollPivot;



		public GameObject m_purchasedIndicator;


		public GameObject m_LockOverlay;


		private ShopRibbon[] m_ribbons;

		public GameObject[] m_pages;

		private int m_currentPage = -1;

		private PageScroller m_pageScroller;

		private Action m_onClose;

		private bool m_isProductListHandlerAttached;

		private bool m_isStarted;


		private bool m_subscribedToPurchaseEvents;

		private PurchaseProductConfirmDialog m_confirmDialog;

		public enum PriceIndicator
		{
			Price,
			Loading,
			NotConnected,
			Purchased
		}

		private class SaleEvent
		{
			public SaleEvent(string identifier, DateTime startTime)
			{
				this.identifier = identifier;
				this.startTime = startTime;
			}

			public string identifier;

			public DateTime startTime;
		}
	}
}
