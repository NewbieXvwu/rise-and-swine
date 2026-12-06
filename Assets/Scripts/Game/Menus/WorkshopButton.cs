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
		protected override void ButtonAwake()
		{
			bool flag = WorkshopMenu.FirstLootCrateCollected || WorkshopMenu.AnyLootCrateCollected;
			bool @bool = GameProgress.GetBool("Workshop_Visited", false, GameProgress.Location.Local, null);
			gameObject.SetActive(flag);
			if (flag && !@bool)
			{
				Wiggle();
			}
			else if (!flag && !@bool)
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
}
