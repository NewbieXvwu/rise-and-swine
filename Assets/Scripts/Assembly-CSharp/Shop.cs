using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public class Shop : WPFMonoBehaviour
{
	private void Awake()
	{
		this.pageScroller = base.GetComponent<PageScroller>();
		this.pageScroller.PageCount = this.m_pages.Length;
		this.pageScroller.OnPageChanged += this.OnPageChanged;
		this.m_currentPage = 0;
		this.pageScroller.SetPage(this.m_currentPage);
		if (this.m_currentPage == 0)
		{
			this.OnPageChanged(-1, this.m_currentPage);
		}
		this.m_BestValueRibbon.SetActive(false);
		this.m_MostPopularRibbon.SetActive(false);
		EventManager.Connect(new EventManager.OnEvent<ShopManager.PurchaseEvent>(this.OnPurchaseItem));
	}

	private void OnDestroy()
	{
		EventManager.Disconnect(new EventManager.OnEvent<ShopManager.PurchaseEvent>(this.OnPurchaseItem));
		if (this.subscribedToPurchaseEvents)
		{
			ShopManager.onPurchaseSucceeded -= this.OnPurchaseSucceeded;
			ShopManager.onPurchaseSucceeded -= this.UnlockScreen;
			ShopManager.onPurchaseFailed -= this.UnlockScreen;
			this.subscribedToPurchaseEvents = false;
		}
		if (this.m_LockOverlay != null)
		{
			UnityEngine.Object.Destroy(this.m_LockOverlay);
		}
	}

	private void Start()
	{
		this.isStarted = true;
		this.LayoutItems();
		this.UpdateAllData();
	}

	private void OnEnable()
	{
		if (this.isStarted)
		{
			this.UpdateAllData();
		}
		if (!this.subscribedToPurchaseEvents)
		{
			ShopManager.onPurchaseSucceeded += this.OnPurchaseSucceeded;
			ShopManager.onPurchaseSucceeded += this.UnlockScreen;
			ShopManager.onPurchaseFailed += this.UnlockScreen;
			this.subscribedToPurchaseEvents = true;
		}
		KeyListener.keyReleased += this.HandleKeyReleased;
		Singleton<KeyListener>.Instance.GrabFocus(this);
		this.UpdateLowerButtons(GameProgress.GetInt("LastShopPage", 0, GameProgress.Location.Local, null));
		this.UpdateBestPrices();
	}

	private void LockScreen()
	{
		this.m_LockOverlay.transform.parent = base.transform.parent;
		this.m_LockOverlay.SetActive(true);
		EventManager.Send(new UIEvent(UIEvent.Type.ShopLockedScreen));
	}

	public void UnlockScreen(ShopProduct type = ShopProduct.Undefined)
	{
		this.m_LockOverlay.SetActive(false);
		EventManager.Send(new UIEvent(UIEvent.Type.ShopUnlockedScreen));
	}

	private void UpdateAllData()
	{
		if (!this.isProductListHandlerAttached)
		{
			VirtualCatalogManager.onVirtualProductListParsed += this.OnVirtualProductListParsed;
			this.isProductListHandlerAttached = true;
		}
		this.UpdatePrices(CurrencyType.SnoutCoin, true);
		this.UpdatePurchasedCounters();
	}

	private void HandleKeyReleased(KeyCode keyCode)
	{
		if (keyCode == KeyCode.Escape && !this.m_LockOverlay.activeSelf)
		{
			this.Close();
		}
	}

	private void OnDisable()
	{
		if (this.isProductListHandlerAttached)
		{
			VirtualCatalogManager.onVirtualProductListParsed -= this.OnVirtualProductListParsed;
			this.isProductListHandlerAttached = false;
		}
		if (this.subscribedToPurchaseEvents)
		{
			ShopManager.onPurchaseSucceeded -= this.OnPurchaseSucceeded;
			ShopManager.onPurchaseSucceeded -= this.UnlockScreen;
			ShopManager.onPurchaseFailed -= this.UnlockScreen;
			this.subscribedToPurchaseEvents = false;
		}
		KeyListener.keyReleased -= this.HandleKeyReleased;
		if (Singleton<KeyListener>.IsInstantiated())
		{
			Singleton<KeyListener>.Instance.ReleaseFocus(this);
		}
	}

	private void OnVirtualProductListParsed()
	{
		this.UpdatePrices(CurrencyType.SnoutCoin, false);
		this.UpdatePurchasedCounters();
	}

	private void UpdateBestPrices()
	{
		List<ShopRibbon> list = new List<ShopRibbon>();
		Dictionary<string, string> values = Singleton<GameConfigurationManager>.Instance.GetValues("shop_ribbons");
		if (values == null)
		{
			return;
		}
		foreach (KeyValuePair<string, string> pair in values)
		{
			string[] array = pair.Key.Split(new char[]
			{
				'/'
			});
			if (array.Length >= 2)
			{
				ShopRibbon shopRibbon = new ShopRibbon();
				if (array[0].Equals("Android"))
				{
					shopRibbon.platform = RuntimePlatform.Android;
					shopRibbon.itemId = string.Empty;
					for (int i = 1; i < array.Length; i++)
					{
						if (i > 1)
						{
							ShopRibbon shopRibbon2 = shopRibbon;
							shopRibbon2.itemId += "/";
						}
						ShopRibbon shopRibbon3 = shopRibbon;
						shopRibbon3.itemId += array[i];
					}
					int num;
					if (int.TryParse(pair.Value, out num) && Enum.IsDefined(typeof(ShopRibbon.Ribbon), num))
					{
						shopRibbon.ribbonType = (ShopRibbon.Ribbon)num;
						list.Add(shopRibbon);
					}
				}
			}
		}
		this.m_ribbons = list.ToArray();
		this.UpdateRibbons();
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
		PurchaseInfo[] componentsInChildren = base.gameObject.GetComponentsInChildren<PurchaseInfo>();
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			if (updateAll || componentsInChildren[i].currencyType == updateType)
			{
				this.SetPriceIndicator(componentsInChildren[i], this.GetFormattedPrice(componentsInChildren[i].purchaseItem));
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
		Transform sale = infoData.transform.Find("Sale");
		if (sale != null)
		{
			sale.gameObject.SetActive(false);
		}
		Vector3 offset = -Vector3.right * price.transform.localPosition.x;
		Transform purchased = price.FindChildOrInstantiate("PurchasedIndicator", this.m_purchasedIndicator, price.transform.position + offset, price.transform.rotation);
		Transform hideIfPurchased = infoData.transform.Find("HideIfPurchased");
		Renderer infoRenderer = infoData.GetComponent<Renderer>();
		if (infoRenderer != null)
		{
			Renderer[] purchasedRenderers = purchased.GetComponentsInChildren<Renderer>();
			for (int i = 0; i < purchasedRenderers.Length; i++)
			{
				purchasedRenderers[i].sortingLayerID = infoRenderer.sortingLayerID;
			}
		}
		purchased.gameObject.SetActive(false);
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
			purchased.gameObject.SetActive(true);
			if (hideIfPurchased != null)
			{
				hideIfPurchased.gameObject.SetActive(false);
			}
			Button button = infoData.GetComponent<Button>();
			if (button != null)
			{
				UnityEngine.Object.Destroy(button);
			}
		}
		else if (!string.IsNullOrEmpty(formattedPrice))
		{
			infoData.EnableCollider(true);
			TextMesh[] texts = price.GetComponentsInChildren<TextMesh>();
			for (int k = 0; k < texts.Length; k++)
			{
				if (k < priceRenderers.Length && priceRenderers[k] != null)
				{
					priceRenderers[k].enabled = infoData.doUpdatePrice;
				}
				if (infoData.doUpdatePrice && texts[k] != null)
				{
					texts[k].text = formattedPrice;
					TextMeshSpriteIcons.EnsureSpriteIcon(texts[k]);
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
		bool flag = pageName.Equals("PowerUps");
		bool flag2 = this.IsPowerUpPage(pageName);
		bool flag3 = this.IsPowerUpPage(this.m_pages[this.m_currentPage].name);
		if ((flag2 || flag) && flag && !flag3)
		{
			pageName = "SuperGlue";
		}
		for (int i = 0; i < this.m_pages.Length; i++)
		{
			if (this.m_pages[i].name == pageName)
			{
				if (immediatly)
				{
					base.GetComponent<PageScroller>().SetPage(i);
				}
				else
				{
					base.GetComponent<PageScroller>().ScrollToPage(i);
				}
				this.UpdateLowerButtons(i);
				break;
			}
		}
	}

	private void UpdateLowerButtons(int page)
	{
		this.m_currentPage = page;
	}

	private void UpdateRibbons()
	{
		if (this.m_ribbons == null || this.m_ribbons.Length <= 0)
		{
			return;
		}
		for (int i = 0; i < this.m_ribbons.Length; i++)
		{
			this.m_ribbons[i].ribbon = this.AddRibbon(this.m_ribbons[i]);
		}
	}

	private GameObject AddRibbon(ShopRibbon ribbon)
	{
		Transform transform = this.m_ShopItems.transform.Find("Pages/" + ribbon.itemId);
		if (!transform || !transform.gameObject.activeInHierarchy)
		{
			return null;
		}
		string text = string.Empty;
		GameObject original = null;
		ShopRibbon.Ribbon ribbonType = ribbon.ribbonType;
		if (ribbonType != ShopRibbon.Ribbon.BestValue)
		{
			if (ribbonType == ShopRibbon.Ribbon.MostPopular)
			{
				text = "MostPopularRibbon";
				original = this.m_MostPopularRibbon;
			}
		}
		else
		{
			text = "BestValueRibbon";
			original = this.m_BestValueRibbon;
		}
		if (string.IsNullOrEmpty(text))
		{
			return null;
		}
		Transform transform2 = transform.Find(text);
		GameObject gameObject;
		if (transform2 == null)
		{
			gameObject = UnityEngine.Object.Instantiate<GameObject>(original);
			gameObject.name = text;
		}
		else
		{
			gameObject = transform2.gameObject;
		}
		Vector3 position = transform.position;
		gameObject.transform.position = position + Vector3.back;
		gameObject.transform.parent = transform;
		gameObject.SetActive(true);
		return gameObject;
	}

	public void UpdatePurchasedCounters()
	{
		if (this.m_ShopToolBar == null)
		{
			return;
		}
		Transform transform = this.m_ShopToolBar.transform.Find("Pages");
		int num = transform.childCount;
		while (--num >= 0)
		{
			Transform child = transform.GetChild(num);
			Transform transform2 = child.Find("Counter/Text");
			if (transform2)
			{
				if (child.name == "SuperGlue")
				{
					transform2.GetComponent<TextMesh>().text = GameProgress.SuperGlueCount().ToString();
				}
				else if (child.name == "SuperMagnet")
				{
					transform2.GetComponent<TextMesh>().text = GameProgress.SuperMagnetCount().ToString();
				}
				else if (child.name == "TurboCharge")
				{
					transform2.GetComponent<TextMesh>().text = GameProgress.TurboChargeCount().ToString();
				}
				else if (child.name == "SuperBluePrints")
				{
					transform2.GetComponent<TextMesh>().text = GameProgress.BluePrintCount().ToString();
				}
				else if (child.name == "NightVisions")
				{
					transform2.GetComponent<TextMesh>().text = GameProgress.NightVisionCount().ToString();
				}
			}
		}
	}

	private void LayoutItems()
	{
		float num = 2f * WPFMonoBehaviour.hudCamera.orthographicSize * (float)Screen.width / (float)Screen.height;
		for (int i = 0; i < this.m_pages.Length; i++)
		{
			Vector3 localPosition = this.m_pages[i].transform.localPosition;
			localPosition.x = (float)i * num;
			this.m_pages[i].transform.localPosition = localPosition;
			this.m_pages[i].SetActive(true);
		}
	}

	private void OnPageChanged(int oldPage, int newPage)
	{
		Transform transform = this.m_ShopToolBar.transform.Find("Pages");
		if (oldPage >= 0)
		{
			Transform child = transform.GetChild(oldPage);
			Vector3 localPosition = child.localPosition;
			localPosition.y = 0f;
			base.StartCoroutine(this.MoveTo(child, child.localPosition, localPosition));
		}
		if (newPage >= 0)
		{
			Transform child2 = transform.GetChild(newPage);
			Vector3 localPosition2 = child2.localPosition;
			localPosition2.y = 0.4f;
			base.StartCoroutine(this.MoveTo(child2, child2.localPosition, localPosition2));
		}
		this.UpdateLowerButtons(newPage);
	}

	private void OnPurchaseSucceeded(ShopProduct type)
	{
		this.UpdatePurchasedCounters();
		if (base.gameObject.activeInHierarchy)
		{
			base.StartCoroutine(this.WaitAndUpdate());
		}
	}

	private IEnumerator WaitAndUpdate()
	{
		yield return null;
		this.UpdatePrices(CurrencyType.SnoutCoin, false);
		yield break;
	}

	public void Open(Action onClose, string pageName = null)
	{
		if (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
		{
			this.Close();
			return;
		}
		Singleton<ShopManager>.Instance.UpdatePosition();
		if (onClose != null)
		{
			this.m_onClose = (Action)Delegate.Combine(this.m_onClose, onClose);
		}
		if (!base.gameObject.activeSelf)
		{
			EventManager.Send(new UIEvent(UIEvent.Type.OpenIapMenu));
			base.gameObject.SetActive(true);
		}
		this.LayoutItems();
		if (!string.IsNullOrEmpty(pageName))
		{
			this.ChangeShopPage(pageName, true);
		}
		else
		{
			this.ChangeShopPage("LootCrates", true);
		}
	}

	public void Close()
	{
		if (base.gameObject.activeSelf)
		{
			EventManager.Send(new UIEvent(UIEvent.Type.CloseIapMenu));
			base.gameObject.SetActive(false);
		}
		if (this.m_onClose != null)
		{
			this.m_onClose();
		}
		this.m_onClose = null;
	}

	public void ConfirmSinglePurchase(string inAppPurchaseItemTypeAsString, string spriteID, string effectID, int itemCount, Action onClose)
	{
		if (Enum.IsDefined(typeof(ShopProduct), inAppPurchaseItemTypeAsString))
		{
			ShopProduct inAppPurchaseItemType = (ShopProduct)Enum.Parse(typeof(ShopProduct), inAppPurchaseItemTypeAsString);
			int price = Singleton<VirtualCatalogManager>.Instance.GetProductPrice(inAppPurchaseItemType);
			string itemKey = this.ItemLocalizationKey(inAppPurchaseItemType);
			string productLocalizationKey = Singleton<VirtualCatalogManager>.Instance.GetProductLocalizationKey(inAppPurchaseItemType);
			this.ShowConfirmationPopup(Singleton<GameManager>.Instance.gameData.m_purchaseProductConfirmDialog, inAppPurchaseItemTypeAsString, spriteID, effectID, itemKey, productLocalizationKey, price, itemCount, () => GameProgress.SnoutCoinCount() >= price, onClose);
		}
	}

	public void ConfirmPurchase(string inAppPurchaseItemTypeAsString, string spriteID, string effectID, int itemCount)
	{
		if (Enum.IsDefined(typeof(ShopProduct), inAppPurchaseItemTypeAsString))
		{
			ShopProduct inAppPurchaseItemType = (ShopProduct)Enum.Parse(typeof(ShopProduct), inAppPurchaseItemTypeAsString);
			int price = Singleton<VirtualCatalogManager>.Instance.GetProductPrice(inAppPurchaseItemType);
			string itemKey = this.ItemLocalizationKey(inAppPurchaseItemType);
			string productLocalizationKey = Singleton<VirtualCatalogManager>.Instance.GetProductLocalizationKey(inAppPurchaseItemType);
			this.ShowConfirmationPopup(Singleton<GameManager>.Instance.gameData.m_purchaseProductConfirmDialog, inAppPurchaseItemTypeAsString, spriteID, effectID, itemKey, productLocalizationKey, price, itemCount, () => GameProgress.SnoutCoinCount() >= price, null);
		}
	}

	public void ConfirmLootCratePurchase(string inAppPurchaseItemTypeAsString)
	{
		if (Enum.IsDefined(typeof(ShopProduct), inAppPurchaseItemTypeAsString))
		{
			ShopProduct inAppPurchaseItemType = (ShopProduct)Enum.Parse(typeof(ShopProduct), inAppPurchaseItemTypeAsString);
			int price = Singleton<VirtualCatalogManager>.Instance.GetProductPrice(inAppPurchaseItemType);
			string itemKey = this.ItemLocalizationKey(inAppPurchaseItemType);
			string productLocalizationKey = Singleton<VirtualCatalogManager>.Instance.GetProductLocalizationKey(inAppPurchaseItemType);
			this.ShowConfirmationPopup(Singleton<GameManager>.Instance.gameData.m_purchaseLootcrateConfirmDialog, inAppPurchaseItemTypeAsString, string.Empty, string.Empty, itemKey, productLocalizationKey, price, 0, () => GameProgress.SnoutCoinCount() >= price, null);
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
		if (dialogPrefab != null && this.confirmDialog == null)
		{
			GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(dialogPrefab);
			gameObject.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * 5f;
			this.confirmDialog = gameObject.GetComponent<PurchaseProductConfirmDialog>();
			this.confirmDialog.Close();
		}
		if (this.confirmDialog != null)
		{
			this.confirmDialog.ItemCount = itemCount;
			this.confirmDialog.ItemSpriteID = spriteID;
			this.confirmDialog.EffectSpriteID = effectID;
			this.confirmDialog.Cost = cost;
			this.confirmDialog.ShowConfirmEnabled = null;
			this.confirmDialog.ItemLocalizationKey = itemKey;
			this.confirmDialog.ItemDescriptionKey = descriptionKey;
			this.confirmDialog.Open();
			bool shopWasOpen = base.gameObject.activeSelf;
			this.confirmDialog.SetOnConfirm(delegate
			{
				if (requirements())
				{
					this.PurchaseItem(inAppPurchaseItemTypeAsString);
				}
				else
				{
					if (shopWasOpen)
					{
						this.gameObject.SetActive(true);
					}
					this.confirmDialog.Close();
					NotEnoughCoinsPopup.Show();
				}
			});
			this.confirmDialog.onClose += delegate ()
			{
				if (onClose != null)
				{
					onClose();
				}
				UnityEngine.Object.Destroy(this.confirmDialog.gameObject);
			};
		}
	}

	private void OnPurchaseItem(ShopManager.PurchaseEvent data)
	{
		this.PurchaseItem(data.itemType.ToString());
	}

	public void PurchaseItem(string inAppPurchaseItemTypeAsString)
	{
		if (!this.subscribedToPurchaseEvents)
		{
			ShopManager.onPurchaseSucceeded += this.OnPurchaseSucceeded;
			ShopManager.onPurchaseSucceeded += this.UnlockScreen;
			ShopManager.onPurchaseFailed += this.UnlockScreen;
			this.subscribedToPurchaseEvents = true;
		}
		if (!Enum.IsDefined(typeof(ShopProduct), inAppPurchaseItemTypeAsString))
		{
			return;
		}
		ShopProduct purchaseId = (ShopProduct)Enum.Parse(typeof(ShopProduct), inAppPurchaseItemTypeAsString);
		if (string.IsNullOrEmpty(this.GetFormattedPrice(purchaseId)))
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
		this.LockScreen();
		Singleton<ShopManager>.Instance.PurchaseItem(purchaseId);
	}

	private IEnumerator MoveTo(Transform target, Vector3 from, Vector3 to)
	{
		float current = 0f;
		while (target.gameObject.activeInHierarchy && current < 0.15f)
		{
			target.localPosition = Vector3.Lerp(from, to, current / 0.15f);
			yield return null;
			current += Time.unscaledDeltaTime;
		}
		target.localPosition = to;
		yield break;
	}

	private const string SUPER_GLUE_KEY = "IAP_SUPER_GLUE";

	private const string SUPER_MAGNET_KEY = "IAP_SUPER_MAGNET";

	private const string TURBO_CHARGE_KEY = "IAP_TURBO_CHARGE";

	private const string NIGHTVISION_KEY = "IAP_NIGHTVISION";

	private const string LOOTCRATE_KEY = "IAP_WOODEN_LOOTCRATE";

	private const string BLUEPRINT_KEY = "IAP_BLUEPRINT";

	private const string BUNDLE_KEY = "IAP_BUNDLE";

	public GameObject m_SelectionBack;

	public GameObject m_BestValueRibbon;

	public GameObject m_MostPopularRibbon;

	public GameObject m_ShopItems;

	public GameObject m_ShopToolBar;

	public GameObject m_scrollPivot;



	public GameObject m_purchasedIndicator;


	public GameObject m_LockOverlay;


	private TextDialog starterPackDialog;

	private ShopRibbon[] m_ribbons;

	public GameObject[] m_pages;

	private int m_currentPage = -1;

	private PageScroller pageScroller;

	private Action m_onClose;

	private bool isProductListHandlerAttached;

	private bool isStarted;


	private bool subscribedToPurchaseEvents;

	private PurchaseProductConfirmDialog confirmDialog;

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
