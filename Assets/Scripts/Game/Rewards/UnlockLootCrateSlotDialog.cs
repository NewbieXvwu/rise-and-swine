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
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class UnlockLootCrateSlotDialog : TextDialog
	{
		// The dialog sits this far in front of the HUD camera.
		private const float PopupDepth = 10f;

		public int SnoutCoinPrice { get; private set; }

		private bool BeginOpeningTutorialShown
		{
			get
			{
				return GameProgress.GetBool(ProgressKeys.BeginOpeningTutorialShown, false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool(ProgressKeys.BeginOpeningTutorialShown, value, GameProgress.Location.Local);
			}
		}

		protected override void Awake()
		{
			base.Awake();
			GameObject tutorialObject = GameObject.Find("CakeRaceTutorial");
			// Only the cake race menu has the tutorial.
			if (tutorialObject != null)
			{
				m_cakeRaceTutorial = tutorialObject.GetComponent<CakeRaceTutorial>();
			}
		}

		protected override void OnEnable()
		{
			base.OnEnable();
			transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * PopupDepth;
			if (!BeginOpeningTutorialShown && m_cakeRaceTutorial != null && m_unlockNowControls != null)
			{
				m_cakeRaceTutorial.OpenCrateTutorial(m_unlockNowControls.transform);
			}
		}

		protected override void OnDisable()
		{
			base.OnDisable();
			if (m_cakeRaceTutorial != null)
			{
				m_cakeRaceTutorial.SetActive(false);
			}
		}

		public void InitPopup(int price, int secondsLeft, GameObject cratePrefab, LootCrateType lootCrate)
		{
			m_currentCrateType = lootCrate;
			SnoutCoinPrice = price;
			if (m_priceLabel)
			{
				TextMeshPro[] textMeshes = m_priceLabel.gameObject.GetComponentsInChildren<TextMeshPro>();
				for (int i = 0; i < textMeshes.Length; i++)
				{
					textMeshes[i].text = string.Format("[snout] {0}", SnoutCoinPrice);
					TextMeshSpriteIcons.EnsureSpriteIcon(textMeshes[i]);
				}
			}
			string timeText = LootCrateSlot.GetFormattedTimeFromSeconds(secondsLeft);
			if (m_timerLabel)
			{
				TextMeshPro[] textMeshes = m_timerLabel.gameObject.GetComponentsInChildren<TextMeshPro>();
				TextMeshHelper.UpdateTextMeshes(textMeshes, timeText, false);
			}
			if (m_unlockNowControls != null)
			{
				Transform timeLabelTransform = m_unlockNowControls.transform.Find("StartUnlockButton/TimeLabel");
				if (timeLabelTransform != null)
				{
					TextMeshPro[] textMeshes = timeLabelTransform.gameObject.GetComponentsInChildren<TextMeshPro>();
					TextMeshHelper.UpdateTextMeshes(textMeshes, timeText, false);
				}
				else
				{
					Debug.LogError("UnlockLootCrateSlotDialog: the unlock-now controls have no StartUnlockButton/TimeLabel", this);
				}
			}
			if (m_skeletonAnimation)
			{
				m_skeletonAnimation.InitialSkinName = lootCrate.ToString();
				m_skeletonAnimation.Initialize(true);
				m_skeletonAnimation.State.AddAnimation(0, "Idle", true, 0f);
			}
			InitRewardItems(lootCrate);
		}

		private void InitRewardItems(LootCrateType lootCrate)
		{
			if (!m_gridLayout)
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
					itemPrefab = m_randomItemPrefab;
				}
				else if (rewards[i].Item2 == BasePart.PartTier.Common)
				{
					itemPrefab = m_commonItemPrefab;
				}
				else if (rewards[i].Item2 == BasePart.PartTier.Rare)
				{
					itemPrefab = m_rareItemPrefab;
				}
				else
				{
					itemPrefab = m_epicItemPrefab;
				}
				GameObject itemObject = Instantiate<GameObject>(itemPrefab, Vector3.zero, Quaternion.identity);
				LayerHelper.SetLayer(itemObject, base.gameObject.layer, true);
				LayerHelper.SetSortingLayer(itemObject, "Popup", true);
				LayerHelper.SetOrderInLayer(itemObject, 0, true);
				itemObject.transform.parent = m_gridLayout.transform;
			}
			m_gridLayout.UpdateLayout();
		}

		public void SetInfoLabel(UnlockType infoType)
		{
			if (m_timerInfos == null)
			{
				return;
			}
			for (int i = 0; i < m_timerInfos.Length; i++)
			{
				if (m_timerInfos[i] != null)
				{
					m_timerInfos[i].SetActive(i == (int)infoType);
				}
			}
			if (m_openNowControls != null)
			{
				m_openNowControls.SetActive(infoType <= UnlockLootCrateSlotDialog.UnlockType.PurchaseInactiveCrate);
			}
			if (m_unlockNowControls != null)
			{
				m_unlockNowControls.SetActive(infoType == UnlockLootCrateSlotDialog.UnlockType.StartUnlocking);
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
			if (m_crateHolder && m_crateHolder.childCount > 0)
			{
				for (int i = 0; i < m_crateHolder.childCount; i++)
				{
					Destroy(m_crateHolder.GetChild(i).gameObject);
				}
			}
			base.Close();
			Destroy(gameObject);
		}

		[FormerlySerializedAs("skinNames")]
		[SerializeField]
		private string[] m_skinNames;

		[FormerlySerializedAs("priceLabel")]
		[SerializeField]
		private TextMeshPro m_priceLabel;

		[FormerlySerializedAs("timerLabel")]
		[SerializeField]
		private TextMeshPro m_timerLabel;

		[FormerlySerializedAs("crateHolder")]
		[SerializeField]
		private Transform m_crateHolder;

		[FormerlySerializedAs("timerInfos")]
		[SerializeField]
		private GameObject[] m_timerInfos;

		[FormerlySerializedAs("gridLayout")]
		[SerializeField]
		private GridLayout m_gridLayout;

		[FormerlySerializedAs("epicItemPrefab")]
		[SerializeField]
		private GameObject m_epicItemPrefab;

		[FormerlySerializedAs("rareItemPrefab")]
		[SerializeField]
		private GameObject m_rareItemPrefab;

		[FormerlySerializedAs("commonItemPrefab")]
		[SerializeField]
		private GameObject m_commonItemPrefab;

		[FormerlySerializedAs("randomItemPrefab")]
		[SerializeField]
		private GameObject m_randomItemPrefab;

		[FormerlySerializedAs("skeletonAnimation")]
		[SerializeField]
		private SpineCompactPlayback m_skeletonAnimation;

		[FormerlySerializedAs("openNowControls")]
		[SerializeField]
		private GameObject m_openNowControls;

		[FormerlySerializedAs("unlockNowControls")]
		[SerializeField]
		private GameObject m_unlockNowControls;

		private CakeRaceTutorial m_cakeRaceTutorial;

		private LootCrateType m_currentCrateType = LootCrateType.None;

		public enum UnlockType
		{
			PurchaseLockedCrate,
			PurchaseInactiveCrate,
			StartUnlocking,
			DiscardPopup
		}
	}
}
