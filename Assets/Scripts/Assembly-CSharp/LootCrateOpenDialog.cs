using System;
using System.Collections;
using System.Collections.Generic;
using Spine.Unity;
using UnityEngine;

public class LootCrateOpenDialog : WPFMonoBehaviour
{
	public static bool DialogOpen
	{
		get
		{
			return LootCrateOpenDialog.s_dialogOpen;
		}
	}

	public event Dialog.OnClose onClose;

	public static LootCrateOpenDialog CreateLootCrateOpenDialog()
	{
		if (LootCrateOpenDialog.instance == null && WPFMonoBehaviour.gameData.m_lootcrateOpenDialog != null)
		{
			GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_lootcrateOpenDialog, Vector3.zero, Quaternion.identity);
			LootCrateOpenDialog.instance = gameObject.GetComponent<LootCrateOpenDialog>();
		}
		return LootCrateOpenDialog.instance;
	}

	private void Awake()
	{
		lootCrateAnimationInstance = UnityEngine.Object.Instantiate<GameObject>(lootCrateAnimation, Vector3.up * 1000f, Quaternion.identity);
		lootCrateAnimationInstance.SetActive(false);
	}

	public void PrepareOpening()
	{
		if (WPFMonoBehaviour.levelManager)
		{
			levelLootcrateOpened = true;
			WPFMonoBehaviour.levelManager.SetGameState(LevelManager.GameState.LootCrateOpening);
		}
	}

	public void AddLootCrate(LootCrateType lootCrateType, int amount, LootCrate.AnalyticData data, bool fromQueue = false, int xp = 0)
	{
		if (lootcrateRewardQueue == null)
		{
			lootcrateRewardQueue = new Queue<LootCrateRewardQueueElement>();
		}
		if (lootCrateAnimation != null)
		{
			if (lootCrateAnimationInstance == null)
			{
				lootCrateAnimationInstance = UnityEngine.Object.Instantiate<GameObject>(lootCrateAnimation, Vector3.up * 1000f, Quaternion.identity);
			}
			else
			{
				lootCrateAnimationInstance.SetActive(true);
			}
			lootCrateAnimationInstance.transform.parent = base.transform;
			LootCrateRewardQueueElement lootCrateRewardQueueElement = null;
			if (!fromQueue)
			{
				bool flag = lootcrateRewardQueue.Count == 0;
				for (int i = 0; i < amount; i++)
				{
					lootCrateRewardQueueElement = new LootCrateRewardQueueElement(lootCrateType, data, xp);
					lootcrateRewardQueue.Enqueue(lootCrateRewardQueueElement);
				}
				if (!flag)
				{
					return;
				}
			}
			else
			{
				lootCrateRewardQueueElement = lootcrateRewardQueue.Peek();
			}
			closeButton.SetActive(false);
			closeButtonGfx.SetActive(false);
			crateOpened = false;
			LootCrateRewards.SlotRewards[] randomRewards = LootCrateRewards.GetRandomRewards(lootCrateType);
			if (randomRewards == null)
			{
				return;
			}
			int num = 0;
			LootCrateButton componentInChildren = lootCrateAnimationInstance.GetComponentInChildren<LootCrateButton>();
			componentInChildren.GainedXP = lootCrateRewardQueueElement.xp;
			componentInChildren.Init(lootCrateType);
			LootCrateButton lootCrateButton = componentInChildren;
			lootCrateButton.onOpeningDone = (Action)Delegate.Combine(lootCrateButton.onOpeningDone, new Action(delegate ()
			{
				base.StartCoroutine(CrateOpened());
			}));
			base.StartCoroutine(DelayIntro(componentInChildren, Vector3.forward * -1f));
			List<BasePart> list = new List<BasePart>();
			int num2 = 0;
			int num3 = 0;
			int num4 = 0;
			int num5 = 0;
			int num6 = 0;
			int num7 = 0;
			List<int> list2 = new List<int>();
			for (int j = 0; j < randomRewards.Length; j++)
			{
				int num8 = UnityEngine.Random.Range(0, randomRewards.Length);
				int num9 = randomRewards.Length;
				while (list2.Contains(num8) && num9 >= 0)
				{
					if (++num8 >= randomRewards.Length)
					{
						num8 = 0;
					}
					num9--;
				}
				if (num9 >= 0)
				{
					list2.Add(num8);
					LootCrateRewards.SlotRewards reward = randomRewards[num8];
					LootCrateRewards.Reward type = reward.Type;
					switch (type)
					{
						case LootCrateRewards.Reward.Part:
							{
								bool isDuplicatePart = false;
								int num10 = 0;
								int num11 = 10;
								BasePart randomLootCrateRewardPartFromTier;
								do
								{
									randomLootCrateRewardPartFromTier = CustomizationManager.GetRandomLootCrateRewardPartFromTier(reward.PartTier, false);
									num11--;
								}
								while (list.Contains(randomLootCrateRewardPartFromTier) && num11 > 0);
								list.Add(randomLootCrateRewardPartFromTier);
								if (CustomizationManager.IsPartUnlocked(randomLootCrateRewardPartFromTier))
								{
									num10 = Singleton<GameConfigurationManager>.Instance.GetValue<int>("part_salvage_rewards", randomLootCrateRewardPartFromTier.m_partTier.ToString());
									GameProgress.AddScrap(num10);
									num2 += num10;
									num7++;
									isDuplicatePart = true;
								}
								else
								{
									CustomizationManager.UnlockPart(randomLootCrateRewardPartFromTier, lootCrateType.ToString() + "_crate");
								}
								componentInChildren.SetIcon(num, randomLootCrateRewardPartFromTier.m_constructionIconSprite.gameObject, string.Empty, (int)reward.PartTier, isDuplicatePart, true);
								componentInChildren.SetScrapIcon(num, scrapIcons[0], num10.ToString());
								BasePart.PartTier partTier = reward.PartTier;
								if (partTier != BasePart.PartTier.Common)
								{
									if (partTier != BasePart.PartTier.Rare)
									{
										if (partTier == BasePart.PartTier.Epic)
										{
											num6++;
										}
									}
									else
									{
										num5++;
									}
								}
								else
								{
									num4++;
								}
								break;
							}
						case LootCrateRewards.Reward.Powerup:
							{
								GameObject iconPrefab = powerUpIcons[reward.Powerup - LootCrateRewards.Powerup.Magnet];
								string customTypeOfGain = lootCrateType.ToString() + " crate";
								switch (reward.Powerup)
								{
									case LootCrateRewards.Powerup.Magnet:
										GameProgress.AddSuperMagnet(1);
										break;
									case LootCrateRewards.Powerup.Superglue:
										GameProgress.AddSuperGlue(1);
										break;
									case LootCrateRewards.Powerup.Turbo:
										GameProgress.AddTurboCharge(1);
										break;
									case LootCrateRewards.Powerup.Supermechanic:
										GameProgress.AddBluePrints(1);
										break;
									case LootCrateRewards.Powerup.NightVision:
										GameProgress.AddNightVision(1);
										break;
								}
								componentInChildren.SetIcon(num, iconPrefab, string.Empty, 0, false, true);
								break;
							}
						case LootCrateRewards.Reward.Dessert:
							if (reward.GoldenCupcake)
							{
								GameObject gameObject = WPFMonoBehaviour.gameData.m_desserts[WPFMonoBehaviour.gameData.m_desserts.Count - 1];
								Dessert component = gameObject.GetComponent<Dessert>();
								GameProgress.AddDesserts(component.saveId, 1);
								componentInChildren.SetIcon(num, dessertIcons[1], string.Empty, 0, false, true);
							}
							else
							{
								GameObject gameObject2 = WPFMonoBehaviour.gameData.m_desserts[UnityEngine.Random.Range(0, WPFMonoBehaviour.gameData.m_desserts.Count - 1)];
								Dessert component2 = gameObject2.GetComponent<Dessert>();
								GameProgress.AddDesserts(component2.saveId, reward.Desserts);
								componentInChildren.SetIcon(num, dessertIcons[0], reward.Desserts.ToString(), 0, false, true);
							}
							num3 += reward.Desserts;
							break;
						case LootCrateRewards.Reward.Scrap:
							{
								GameProgress.AddScrap(reward.Scrap);
								num2 += reward.Scrap;
								GameObject scrapRewardContainer = componentInChildren.SetIcon(num, scrapIcons[0], reward.Scrap.ToString(), 0, false, true);
								LootRewardElement component3 = scrapRewardContainer.GetComponent<LootRewardElement>();
								if (component3 != null)
								{
									LootRewardElement lootRewardElement = component3;
									lootRewardElement.onRewardOpened = (Action)Delegate.Combine(lootRewardElement.onRewardOpened, new Action(delegate ()
									{
										ScrapButton.Instance.AddParticles(scrapRewardContainer, reward.Scrap, 0f, (float)reward.Scrap);
									}));
								}
								break;
							}
						case LootCrateRewards.Reward.Coin:
							{
								GameProgress.AddSnoutCoins(reward.Coins);
								GameObject coinRewardContainer = componentInChildren.SetIcon(num, coinIcons[0], reward.Coins.ToString(), 0, false, true);
								LootRewardElement component4 = coinRewardContainer.GetComponent<LootRewardElement>();
								if (component4 != null)
								{
									LootRewardElement lootRewardElement2 = component4;
									lootRewardElement2.onRewardOpened = (Action)Delegate.Combine(lootRewardElement2.onRewardOpened, new Action(delegate ()
									{
										SnoutButton.Instance.AddParticles(coinRewardContainer, reward.Scrap, 0f, (float)reward.Scrap);
									}));
								}
								break;
							}
					}
					num++;
				}
			}
			if (lootCrateRewardQueueElement != null && num > 0)
			{
				lootCrateRewardQueueElement.SetRewarded();
				int @int = GameProgress.GetInt(lootCrateType.ToString() + "_crates_collected", 0, GameProgress.Location.Local, null);
				GameProgress.SetInt(lootCrateType.ToString() + "_crates_collected", @int + 1, GameProgress.Location.Local);
			}
			EventManager.Send(new LootCrateDelivered(lootCrateType));
			int value = GameProgress.GetInt("Total_parts_scrapped", 0, GameProgress.Location.Local, null) + num7;
			GameProgress.SetInt("Total_parts_scrapped", value, GameProgress.Location.Local);
			int value2 = GameProgress.GetInt("Total_parts_received", 0, GameProgress.Location.Local, null) + num4 + num5 + num6;
			GameProgress.SetInt("Total_parts_received", value2, GameProgress.Location.Local);
		}
	}

	private void ReportCustomPartsGainedEvent(string itemName, string typeOfGain, int amount)
	{
		GameManager.GameState gameState = Singleton<GameManager>.Instance.GetGameState();
		string value = "None";
		if (gameState == GameManager.GameState.Level)
		{
			value = Singleton<GameManager>.Instance.CurrentLevelIdentifier;
		}
	}

	private IEnumerator DelayIntro(LootCrateButton button, Vector3 position)
	{
		yield return null;
		button.PlayIntro();
		yield return null;
		button.transform.localPosition = position;
		yield break;
	}

	private IEnumerator CrateOpened()
	{
		closeButton.SetActive(true);
		closeBtnAnimation.state.AddAnimation(0, "Intro1", false, 0f);
		crateOpened = true;
		yield return null;
		closeButtonGfx.SetActive(true);
		yield break;
	}

	public void Close()
	{
		if (lootCrateAnimationInstance != null)
		{
			UnityEngine.Object.Destroy(lootCrateAnimationInstance);
			lootCrateAnimationInstance = null;
		}
		while (lootcrateRewardQueue.Count > 0)
		{
			LootCrateRewardQueueElement lootCrateRewardQueueElement = lootcrateRewardQueue.Peek();
			if (!lootCrateRewardQueueElement.isRewarded)
			{
				AddLootCrate(lootCrateRewardQueueElement.lootCrateType, 1, lootCrateRewardQueueElement.data, true, 0);
				return;
			}
			lootcrateRewardQueue.Dequeue();
		}
		if (levelLootcrateOpened && WPFMonoBehaviour.levelManager != null)
		{
			WPFMonoBehaviour.levelManager.SetGameState(LevelManager.GameState.Continue);
		}
		levelLootcrateOpened = false;
		base.gameObject.SetActive(false);
		if (onClose != null)
		{
			onClose();
		}
	}

	private void OnEnable()
	{
		closeButton.SetActive(false);
		closeButtonGfx.SetActive(false);
		if (Singleton<GuiManager>.IsInstantiated())
		{
			Singleton<GuiManager>.Instance.GrabPointer(this);
		}
		if (Singleton<KeyListener>.IsInstantiated())
		{
			Singleton<KeyListener>.Instance.GrabFocus(this);
		}
		KeyListener.keyReleased += HandleKeyReleased;
		EventManager.Send(new UIEvent(UIEvent.Type.OpenedLootCrateDialog));
		if (!Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
		{
			ResourceBar.Instance.LockItem(ResourceBar.Item.SnoutCoin, true, false, true);
		}
		ResourceBar.Instance.LockItem(ResourceBar.Item.Scrap, true, false, true);
		LootCrateOpenDialog.s_dialogOpen = true;
	}

	private void OnDisable()
	{
		if (Singleton<GuiManager>.IsInstantiated())
		{
			Singleton<GuiManager>.Instance.ReleasePointer(this);
		}
		if (Singleton<KeyListener>.IsInstantiated())
		{
			Singleton<KeyListener>.Instance.ReleaseFocus(this);
		}
		KeyListener.keyReleased -= HandleKeyReleased;
		EventManager.Send(new UIEvent(UIEvent.Type.ClosedLootCrateDialog));
		if (!Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
		{
			ResourceBar.Instance.ReleaseItem(ResourceBar.Item.SnoutCoin);
		}
		ResourceBar.Instance.ReleaseItem(ResourceBar.Item.Scrap);
		LootCrateOpenDialog.s_dialogOpen = false;
	}

	private void HandleKeyReleased(KeyCode obj)
	{
		if (!crateOpened)
		{
			return;
		}
		if (obj == KeyCode.Escape)
		{
			Close();
		}
	}

	private static bool s_dialogOpen;

	private static LootCrateOpenDialog instance;

	private Queue<LootCrateRewardQueueElement> lootcrateRewardQueue;

	[SerializeField]
	private GameObject lootCrateAnimation;

	[SerializeField]
	private SkeletonAnimation closeBtnAnimation;

	[SerializeField]
	private GameObject closeButton;

	[SerializeField]
	private GameObject closeButtonGfx;

	[SerializeField]
	private GameObject[] powerUpIcons;

	[SerializeField]
	private GameObject[] scrapIcons;

	[SerializeField]
	private GameObject[] dessertIcons;

	[SerializeField]
	private GameObject[] coinIcons;

	private GameObject lootCrateAnimationInstance;

	private bool crateOpened;

	private bool levelLootcrateOpened;

	private class LootCrateRewardQueueElement
	{
		public LootCrateRewardQueueElement(LootCrateType _lootCrateType, LootCrate.AnalyticData _data, int _xp)
		{
			lootCrateType = _lootCrateType;
			data = _data;
			isRewarded = false;
			xp = _xp;
		}

		public void SetRewarded()
		{
			isRewarded = true;
			GameProgress.RemoveLootcrate(lootCrateType);
		}

		public LootCrateType lootCrateType;

		public LootCrate.AnalyticData data;

		public bool isRewarded;

		public int xp;
	}

	public class LootCrateDelivered : EventManager.Event
	{
		public LootCrateDelivered(LootCrateType type)
		{
			this.type = type;
		}

		public LootCrateType Type
		{
			get
			{
				return type;
			}
		}

		private LootCrateType type;
	}
}
