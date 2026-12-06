using System.Collections.Generic;
using UnityEngine;
using TMPro;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Ui;
using GridLayout = RiseAndSwine.Ui.GridLayout;

namespace RiseAndSwine.Rewards
{
	public class UnlockLootCrateSlotDialog : TextDialog
	{
		public int SnoutCoinPrice { get; private set; }

		private bool BeginOpeningTutorialShown
		{
			get
			{
				return GameProgress.GetBool("BeginOpeninTutorialShown", false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool("BeginOpeninTutorialShown", value, GameProgress.Location.Local);
			}
		}

		protected override void Awake()
		{
			base.Awake();
			GameObject tutorialObject = GameObject.Find("CakeRaceTutorial");
			if (tutorialObject != null)
			{
				cakeRaceTutorial = tutorialObject.GetComponent<CakeRaceTutorial>();
			}
		}

		protected override void OnEnable()
		{
			base.OnEnable();
			transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * 10f;
			if (!BeginOpeningTutorialShown && cakeRaceTutorial != null && unlockNowControls != null)
			{
				cakeRaceTutorial.OpenCrateTutorial(unlockNowControls.transform);
			}
		}

		protected override void OnDisable()
		{
			base.OnDisable();
			if (cakeRaceTutorial != null)
			{
				cakeRaceTutorial.SetActive(false);
			}
		}

		public void InitPopup(int price, int secondsLeft, GameObject cratePrefab, LootCrateType lootCrate)
		{
			currentCrateType = lootCrate;
			SnoutCoinPrice = price;
			if (priceLabel)
			{
				TextMeshPro[] textMeshes = priceLabel.gameObject.GetComponentsInChildren<TextMeshPro>();
				for (int i = 0; i < textMeshes.Length; i++)
				{
					textMeshes[i].text = string.Format("[snout] {0}", SnoutCoinPrice);
					TextMeshSpriteIcons.EnsureSpriteIcon(textMeshes[i]);
				}
			}
			string timeText = LootCrateSlot.GetFormattedTimeFromSeconds(secondsLeft);
			if (timerLabel)
			{
				TextMeshPro[] textMeshes = timerLabel.gameObject.GetComponentsInChildren<TextMeshPro>();
				TextMeshHelper.UpdateTextMeshes(textMeshes, timeText, false);
			}
			if (unlockNowControls != null)
			{
				Transform timeLabelTransform = unlockNowControls.transform.Find("StartUnlockButton/TimeLabel");
				if (timeLabelTransform != null)
				{
					TextMeshPro[] textMeshes = timeLabelTransform.gameObject.GetComponentsInChildren<TextMeshPro>();
					TextMeshHelper.UpdateTextMeshes(textMeshes, timeText, false);
				}
			}
			if (skeletonAnimation)
			{
				skeletonAnimation.InitialSkinName = lootCrate.ToString();
				skeletonAnimation.Initialize(true);
				skeletonAnimation.State.AddAnimation(0, "Idle", true, 0f);
			}
			InitRewardItems(lootCrate);
		}

		private void InitRewardItems(LootCrateType lootCrate)
		{
			if (!gridLayout)
			{
				return;
			}
			List<Tuple<LootCrateRewards.Reward, BasePart.PartTier>> rewards = LootCrateRewards.MinimumRewards(lootCrate);
			for (int i = 0; i < rewards.Count; i++)
			{
				LootCrateRewards.Reward rewardType = rewards[i].Item1;
				GameObject itemPrefab;
				if (rewardType != LootCrateRewards.Reward.Part)
				{
					itemPrefab = randomItemPrefab;
				}
				else if (rewards[i].Item2 == BasePart.PartTier.Common)
				{
					itemPrefab = commonItemPrefab;
				}
				else if (rewards[i].Item2 == BasePart.PartTier.Rare)
				{
					itemPrefab = rareItemPrefab;
				}
				else
				{
					itemPrefab = epicItemPrefab;
				}
				GameObject itemObject = Instantiate<GameObject>(itemPrefab, Vector3.zero, Quaternion.identity);
				LayerHelper.SetLayer(itemObject, base.gameObject.layer, true);
				LayerHelper.SetSortingLayer(itemObject, "Popup", true);
				LayerHelper.SetOrderInLayer(itemObject, 0, true);
				itemObject.transform.parent = gridLayout.transform;
			}
			gridLayout.UpdateLayout();
		}

		public void SetInfoLabel(UnlockType infoType)
		{
			if (timerInfos == null)
			{
				return;
			}
			for (int i = 0; i < timerInfos.Length; i++)
			{
				if (timerInfos[i] != null)
				{
					timerInfos[i].SetActive(i == (int)infoType);
				}
			}
			if (openNowControls != null)
			{
				openNowControls.SetActive(infoType <= UnlockLootCrateSlotDialog.UnlockType.PurchaseInactiveCrate);
			}
			if (unlockNowControls != null)
			{
				unlockNowControls.SetActive(infoType == UnlockLootCrateSlotDialog.UnlockType.StartUnlocking);
			}
		}

		public void TryToUnlock()
		{
			if (GameProgress.SnoutCoinCount() >= SnoutCoinPrice)
			{
				Confirm();
				Close();
			}
			else
			{
				OpenShop();
			}
		}

		public void DiscardCrate()
		{
			Close();
		}

		public void StartUnlockingNow()
		{
			BeginOpeningTutorialShown = true;
			Confirm();
			Close();
		}

		public new void Close()
		{
			if (crateHolder && crateHolder.childCount > 0)
			{
				for (int i = 0; i < crateHolder.childCount; i++)
				{
					Destroy(crateHolder.GetChild(i).gameObject);
				}
			}
			base.Close();
			Destroy(gameObject);
		}

		[SerializeField]
		private string[] skinNames;

		[SerializeField]
		private TextMeshPro priceLabel;

		[SerializeField]
		private TextMeshPro timerLabel;

		[SerializeField]
		private Transform crateHolder;

		[SerializeField]
		private GameObject[] timerInfos;

		[SerializeField]
		private GridLayout gridLayout;

		[SerializeField]
		private GameObject epicItemPrefab;

		[SerializeField]
		private GameObject rareItemPrefab;

		[SerializeField]
		private GameObject commonItemPrefab;

		[SerializeField]
		private GameObject randomItemPrefab;

		[SerializeField]
		private SpineCompactPlayback skeletonAnimation;

		[SerializeField]
		private GameObject openNowControls;

		[SerializeField]
		private GameObject unlockNowControls;

		private CakeRaceTutorial cakeRaceTutorial;

		private LootCrateType currentCrateType = LootCrateType.None;

		public enum UnlockType
		{
			PurchaseLockedCrate,
			PurchaseInactiveCrate,
			StartUnlocking,
			DiscardPopup
		}
	}
}
