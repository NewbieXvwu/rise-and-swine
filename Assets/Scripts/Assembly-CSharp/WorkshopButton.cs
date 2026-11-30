using System;
using UnityEngine;

public class WorkshopButton : Button
{
	protected override void ButtonAwake()
	{
		bool flag = WorkshopMenu.FirstLootCrateCollected || WorkshopMenu.AnyLootCrateCollected;
		bool @bool = GameProgress.GetBool("Workshop_Visited", false, GameProgress.Location.Local, null);
		base.gameObject.SetActive(flag);
		if (flag && !@bool)
		{
			Wiggle();
		}
		else if (!flag && !@bool)
		{
			FreeLootCrate.OnFreeLootCrateCollected = (Action)Delegate.Combine(FreeLootCrate.OnFreeLootCrateCollected, new Action(ButtonAwake));
			ShopManager.onPurchaseSucceeded += OnItemPurchase;
		}
	}

	private void OnDestroy()
	{
		FreeLootCrate.OnFreeLootCrateCollected = (Action)Delegate.Remove(FreeLootCrate.OnFreeLootCrateCollected, new Action(ButtonAwake));
		ShopManager.onPurchaseSucceeded -= OnItemPurchase;
	}

	private void Wiggle()
	{
		if (tagAdded)
		{
			return;
		}
		GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(newTag);
		gameObject.transform.parent = base.transform;
		gameObject.transform.localPosition = new Vector3(1.1f, 1.1f, -1f);
		tagAdded = true;
	}

	private void Start()
	{
	}

	private void OnItemPurchase(ShopProduct type)
	{
		switch (type)
		{
			case ShopProduct.WoodenLootCrate:
			case ShopProduct.MetalLootCrate:
			case ShopProduct.GoldenLootCrate:
			case ShopProduct.WoodenLootCrateSale:
			case ShopProduct.MetalLootCrateSale:
			case ShopProduct.GoldenLootCrateSale:
				ButtonAwake();
				break;
		}
	}

	protected override void OnActivate()
	{
		Singleton<GameManager>.Instance.LoadWorkshop(false);
	}

	[SerializeField]
	private GameObject newTag;

	private bool tagAdded;
}
