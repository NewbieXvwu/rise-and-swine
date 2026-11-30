using System.Collections.Generic;
using Spine.Unity;
using UnityEngine;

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
		GameObject gameObject = GameObject.Find("CakeRaceTutorial");
		if (gameObject != null)
		{
			cakeRaceTutorial = gameObject.GetComponent<CakeRaceTutorial>();
		}
	}

	protected override void OnEnable()
	{
		base.OnEnable();
		base.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * 10f;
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
			TextMesh[] componentsInChildren = priceLabel.gameObject.GetComponentsInChildren<TextMesh>();
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				componentsInChildren[i].text = string.Format("[snout] {0}", SnoutCoinPrice);
				TextMeshSpriteIcons.EnsureSpriteIcon(componentsInChildren[i]);
			}
		}
		string formattedTimeFromSeconds = LootCrateSlot.GetFormattedTimeFromSeconds(secondsLeft);
		if (timerLabel)
		{
			TextMesh[] componentsInChildren2 = timerLabel.gameObject.GetComponentsInChildren<TextMesh>();
			TextMeshHelper.UpdateTextMeshes(componentsInChildren2, formattedTimeFromSeconds, false);
		}
		if (unlockNowControls != null)
		{
			Transform transform = unlockNowControls.transform.Find("StartUnlockButton/TimeLabel");
			if (transform != null)
			{
				TextMesh[] componentsInChildren3 = transform.gameObject.GetComponentsInChildren<TextMesh>();
				TextMeshHelper.UpdateTextMeshes(componentsInChildren3, formattedTimeFromSeconds, false);
			}
		}
		if (skeletonAnimation)
		{
			skeletonAnimation.initialSkinName = lootCrate.ToString();
			skeletonAnimation.Initialize(true);
			skeletonAnimation.state.AddAnimation(0, "Idle", true, 0f);
		}
		InitRewardItems(lootCrate);
	}

	private void InitRewardItems(LootCrateType lootCrate)
	{
		if (!gridLayout)
		{
			return;
		}
		List<Tuple<LootCrateRewards.Reward, BasePart.PartTier>> list = LootCrateRewards.MinimumRewards(lootCrate);
		for (int i = 0; i < list.Count; i++)
		{
			LootCrateRewards.Reward item = list[i].Item1;
			GameObject original;
			if (item != LootCrateRewards.Reward.Part)
			{
				original = randomItemPrefab;
			}
			else if (list[i].Item2 == BasePart.PartTier.Common)
			{
				original = commonItemPrefab;
			}
			else if (list[i].Item2 == BasePart.PartTier.Rare)
			{
				original = rareItemPrefab;
			}
			else
			{
				original = epicItemPrefab;
			}
			GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(original, Vector3.zero, Quaternion.identity);
			LayerHelper.SetLayer(gameObject, base.gameObject.layer, true);
			LayerHelper.SetSortingLayer(gameObject, "Popup", true);
			LayerHelper.SetOrderInLayer(gameObject, 0, true);
			gameObject.transform.parent = gridLayout.transform;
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
			base.Confirm();
			Close();
		}
		else
		{
			base.OpenShop();
		}
	}

	public void DiscardCrate()
	{
		Close();
	}

	public void StartUnlockingNow()
	{
		BeginOpeningTutorialShown = true;
		base.Confirm();
		Close();
	}

	public new void Close()
	{
		if (crateHolder && crateHolder.childCount > 0)
		{
			for (int i = 0; i < crateHolder.childCount; i++)
			{
				UnityEngine.Object.Destroy(crateHolder.GetChild(i).gameObject);
			}
		}
		base.Close();
		UnityEngine.Object.Destroy(base.gameObject);
	}

	[SerializeField]
	private string[] skinNames;

	[SerializeField]
	private TextMesh priceLabel;

	[SerializeField]
	private TextMesh timerLabel;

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
	private SkeletonAnimation skeletonAnimation;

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
