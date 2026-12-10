using System;
using RiseAndSwine.Core;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class WorkshopButton : Button
	{
		// Where the button's badge sits, in front of the button.
		private const float BadgeOffset = 1.1f;

		protected override void ButtonAwake()
		{
			bool workshopUnlocked = WorkshopMenu.FirstLootCrateCollected || WorkshopMenu.AnyLootCrateCollected;
			bool visitedWorkshop = GameProgress.GetBool(ProgressKeys.WorkshopVisited, false, GameProgress.Location.Local, null);
			gameObject.SetActive(workshopUnlocked);
			if (workshopUnlocked && !visitedWorkshop)
			{
				Wiggle();
			}
			else if (!workshopUnlocked && !visitedWorkshop)
			{
				FreeLootCrate.OnFreeLootCrateCollected += new Action(ButtonAwake);
				ShopManager.onPurchaseSucceeded += OnItemPurchase;
			}
		}

		private void OnDestroy()
		{
			FreeLootCrate.OnFreeLootCrateCollected -= new Action(ButtonAwake);
			ShopManager.onPurchaseSucceeded -= OnItemPurchase;
		}

		private void Wiggle()
		{
			if (tagAdded)
			{
				return;
			}
			GameObject gameObject = Instantiate<GameObject>(newTag);
			gameObject.transform.parent = transform;
			gameObject.transform.localPosition = new Vector3(BadgeOffset, BadgeOffset, -1f);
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
}
