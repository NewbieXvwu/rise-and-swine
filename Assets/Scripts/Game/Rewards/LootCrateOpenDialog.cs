using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class LootCrateOpenDialog : WPFMonoBehaviour
	{
		// The crate animation is created this far above the scene, out of view.
		private const float OffscreenAnimationHeight = 1000f;

		// Rolls for a part reward that is not already in this crate; after this
		// many the last roll is kept even if it repeats.
		private const int MaxPartRolls = 10;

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
			if (LootCrateOpenDialog.s_instance == null && WPFMonoBehaviour.gameData.m_lootcrateOpenDialog != null)
			{
				GameObject dialogObject = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_lootcrateOpenDialog, Vector3.zero, Quaternion.identity);
				LootCrateOpenDialog.s_instance = dialogObject.GetComponent<LootCrateOpenDialog>();
			}
			return LootCrateOpenDialog.s_instance;
		}

		private void Awake()
		{
			m_lootCrateAnimationInstance = Instantiate<GameObject>(m_lootCrateAnimation, Vector3.up * OffscreenAnimationHeight, Quaternion.identity);
			m_lootCrateAnimationInstance.SetActive(false);
		}

		public void PrepareOpening()
		{
			if (WPFMonoBehaviour.levelManager)
			{
				m_levelLootCrateOpened = true;
				WPFMonoBehaviour.levelManager.SetGameState(LevelManager.GameState.LootCrateOpening);
			}
		}

		public void AddLootCrate(LootCrateType lootCrateType, int amount, LootCrate.AnalyticData data, bool fromQueue = false, int xp = 0)
		{
			if (m_lootCrateRewardQueue == null)
			{
				m_lootCrateRewardQueue = new Queue<LootCrateRewardQueueElement>();
			}
			if (m_lootCrateAnimation != null)
			{
				if (m_lootCrateAnimationInstance == null)
				{
					m_lootCrateAnimationInstance = Instantiate<GameObject>(m_lootCrateAnimation, Vector3.up * OffscreenAnimationHeight, Quaternion.identity);
				}
				else
				{
					m_lootCrateAnimationInstance.SetActive(true);
				}
				m_lootCrateAnimationInstance.transform.parent = transform;
				LootCrateRewardQueueElement queueElement = null;
				if (!fromQueue)
				{
					bool queueWasEmpty = m_lootCrateRewardQueue.Count == 0;
					for (int i = 0; i < amount; i++)
					{
						queueElement = new LootCrateRewardQueueElement(lootCrateType, data, xp);
						m_lootCrateRewardQueue.Enqueue(queueElement);
					}
					if (!queueWasEmpty)
					{
						return;
					}
				}
				else
				{
					queueElement = m_lootCrateRewardQueue.Peek();
				}
				closeButton.SetActive(false);
				closeButtonGfx.SetActive(false);
				crateOpened = false;
				LootCrateRewards.SlotRewards[] randomRewards = LootCrateRewards.GetRandomRewards(lootCrateType);
				if (randomRewards == null)
				{
					return;
				}
				int iconIndex = 0;
				LootCrateButton crateButton = m_lootCrateAnimationInstance.GetComponentInChildren<LootCrateButton>();
				crateButton.GainedXP = queueElement.XP;
				crateButton.Init(lootCrateType);
				LootCrateButton crateButtonEvents = crateButton;
				crateButtonEvents.OpeningDone += new Action(delegate ()
				{
					StartCoroutine(CrateOpened());
				});
				StartCoroutine(DelayIntro(crateButton, Vector3.forward * -1f));
				List<BasePart> chosenParts = new List<BasePart>();
				int scrapTotal = 0;
				int dessertTotal = 0;
				int commonCount = 0;
				int rareCount = 0;
				int epicCount = 0;
				int partsScrapped = 0;
				List<int> chosenRewardIndices = new List<int>();
				for (int j = 0; j < randomRewards.Length; j++)
				{
					int rewardIndex = UnityEngine.Random.Range(0, randomRewards.Length);
					int remainingTries = randomRewards.Length;
					while (chosenRewardIndices.Contains(rewardIndex) && remainingTries >= 0)
					{
						if (++rewardIndex >= randomRewards.Length)
						{
							rewardIndex = 0;
						}
						remainingTries--;
					}
					if (remainingTries >= 0)
					{
						chosenRewardIndices.Add(rewardIndex);
						LootCrateRewards.SlotRewards slotReward = randomRewards[rewardIndex];
						LootCrateRewards.Reward rewardType = slotReward.Type;
						switch (rewardType)
						{
							case LootCrateRewards.Reward.Part:
								{
									bool isDuplicatePart = false;
									int salvageAmount = 0;
									int partTries = MaxPartRolls;
									BasePart randomLootCrateRewardPartFromTier;
									do
									{
										randomLootCrateRewardPartFromTier = CustomizationManager.GetRandomLootCrateRewardPartFromTier(slotReward.PartTier, false);
										partTries--;
									}
									while (chosenParts.Contains(randomLootCrateRewardPartFromTier) && partTries > 0);
									chosenParts.Add(randomLootCrateRewardPartFromTier);
									if (CustomizationManager.IsPartUnlocked(randomLootCrateRewardPartFromTier))
									{
										salvageAmount = Singleton<GameConfigurationManager>.Instance.GetValue<int>("part_salvage_rewards", randomLootCrateRewardPartFromTier.m_partTier.ToString());
										GameProgress.AddScrap(salvageAmount);
										scrapTotal += salvageAmount;
										partsScrapped++;
										isDuplicatePart = true;
									}
									else
									{
										CustomizationManager.UnlockPart(randomLootCrateRewardPartFromTier, lootCrateType.ToString() + "_crate");
									}
									crateButton.SetIcon(iconIndex, randomLootCrateRewardPartFromTier.m_constructionIconSprite.gameObject, string.Empty, (int)slotReward.PartTier, isDuplicatePart, true);
									crateButton.SetScrapIcon(iconIndex, m_scrapIcons[0], salvageAmount.ToString());
									BasePart.PartTier partTier = slotReward.PartTier;
									if (partTier != BasePart.PartTier.Common)
									{
										if (partTier != BasePart.PartTier.Rare)
										{
											if (partTier == BasePart.PartTier.Epic)
											{
												epicCount++;
											}
										}
										else
										{
											rareCount++;
										}
									}
									else
									{
										commonCount++;
									}
									break;
								}
							case LootCrateRewards.Reward.Powerup:
								{
									GameObject iconPrefab = m_powerUpIcons[slotReward.Powerup - LootCrateRewards.Powerup.Magnet];
									string customTypeOfGain = lootCrateType.ToString() + " crate";
									switch (slotReward.Powerup)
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
									crateButton.SetIcon(iconIndex, iconPrefab, string.Empty, 0, false, true);
									break;
								}
							case LootCrateRewards.Reward.Dessert:
								if (slotReward.GoldenCupcake)
								{
									GameObject goldenCupcake = WPFMonoBehaviour.gameData.m_desserts[WPFMonoBehaviour.gameData.m_desserts.Count - 1];
									Dessert goldenDessert = goldenCupcake.GetComponent<Dessert>();
									GameProgress.AddDesserts(goldenDessert.saveId, 1);
									crateButton.SetIcon(iconIndex, m_dessertIcons[1], string.Empty, 0, false, true);
								}
								else
								{
									GameObject dessertObject = WPFMonoBehaviour.gameData.m_desserts[UnityEngine.Random.Range(0, WPFMonoBehaviour.gameData.m_desserts.Count - 1)];
									Dessert dessert = dessertObject.GetComponent<Dessert>();
									GameProgress.AddDesserts(dessert.saveId, slotReward.Desserts);
									crateButton.SetIcon(iconIndex, m_dessertIcons[0], slotReward.Desserts.ToString(), 0, false, true);
								}
								dessertTotal += slotReward.Desserts;
								break;
							case LootCrateRewards.Reward.Scrap:
								{
									GameProgress.AddScrap(slotReward.Scrap);
									scrapTotal += slotReward.Scrap;
									GameObject scrapRewardContainer = crateButton.SetIcon(iconIndex, m_scrapIcons[0], slotReward.Scrap.ToString(), 0, false, true);
									LootRewardElement scrapRewardElement = scrapRewardContainer.GetComponent<LootRewardElement>();
									if (scrapRewardElement != null)
									{
										LootRewardElement scrapElement = scrapRewardElement;
										scrapElement.RewardOpened += new Action(delegate ()
										{
											ScrapButton.Instance.AddParticles(scrapRewardContainer, slotReward.Scrap, 0f, (float)slotReward.Scrap);
										});
									}
									break;
								}
							case LootCrateRewards.Reward.Coin:
								{
									GameProgress.AddSnoutCoins(slotReward.Coins);
									GameObject coinRewardContainer = crateButton.SetIcon(iconIndex, m_coinIcons[0], slotReward.Coins.ToString(), 0, false, true);
									LootRewardElement coinRewardElement = coinRewardContainer.GetComponent<LootRewardElement>();
									if (coinRewardElement != null)
									{
										LootRewardElement coinElement = coinRewardElement;
										coinElement.RewardOpened += new Action(delegate ()
										{
											SnoutButton.Instance.AddParticles(coinRewardContainer, slotReward.Scrap, 0f, (float)slotReward.Scrap);
										});
									}
									break;
								}
						}
						iconIndex++;
					}
				}
				if (queueElement != null && iconIndex > 0)
				{
					queueElement.SetRewarded();
					int collectedCount = GameProgress.GetInt(ProgressKeys.CratesCollected(LootCrateSaveNames.Of(lootCrateType)), 0, GameProgress.Location.Local, null);
					GameProgress.SetInt(ProgressKeys.CratesCollected(LootCrateSaveNames.Of(lootCrateType)), collectedCount + 1, GameProgress.Location.Local);
				}
				EventManager.Send(new LootCrateDelivered(lootCrateType));
				int partsScrappedTotal = GameProgress.GetInt(ProgressKeys.TotalPartsScrapped, 0, GameProgress.Location.Local, null) + partsScrapped;
				GameProgress.SetInt(ProgressKeys.TotalPartsScrapped, partsScrappedTotal, GameProgress.Location.Local);
				int partsReceivedTotal = GameProgress.GetInt(ProgressKeys.TotalPartsReceived, 0, GameProgress.Location.Local, null) + commonCount + rareCount + epicCount;
				GameProgress.SetInt(ProgressKeys.TotalPartsReceived, partsReceivedTotal, GameProgress.Location.Local);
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
			closeBtnAnimation.State.AddAnimation(0, "Intro1", false, 0f);
			crateOpened = true;
			yield return null;
			closeButtonGfx.SetActive(true);
			yield break;
		}

		public void Close()
		{
			if (m_lootCrateAnimationInstance != null)
			{
				Destroy(m_lootCrateAnimationInstance);
				m_lootCrateAnimationInstance = null;
			}
			while (m_lootCrateRewardQueue.Count > 0)
			{
				LootCrateRewardQueueElement queueElement = m_lootCrateRewardQueue.Peek();
				if (!queueElement.IsRewarded)
				{
					AddLootCrate(queueElement.CrateType, 1, queueElement.data, true, 0);
					return;
				}
				m_lootCrateRewardQueue.Dequeue();
			}
			if (m_levelLootCrateOpened && WPFMonoBehaviour.levelManager != null)
			{
				WPFMonoBehaviour.levelManager.SetGameState(LevelManager.GameState.Continue);
			}
			m_levelLootCrateOpened = false;
			gameObject.SetActive(false);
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

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			LootCrateOpenDialog.s_dialogOpen = false;
			LootCrateOpenDialog.s_instance = null;
		}

		private static bool s_dialogOpen;

		private static LootCrateOpenDialog s_instance;

		private Queue<LootCrateRewardQueueElement> m_lootCrateRewardQueue;

		[FormerlySerializedAs("lootCrateAnimation")]
		[SerializeField]
		private GameObject m_lootCrateAnimation;

		[SerializeField]
		private SpineCompactPlayback closeBtnAnimation;

		[SerializeField]
		private GameObject closeButton;

		[SerializeField]
		private GameObject closeButtonGfx;

		[FormerlySerializedAs("powerUpIcons")]
		[SerializeField]
		private GameObject[] m_powerUpIcons;

		[FormerlySerializedAs("scrapIcons")]
		[SerializeField]
		private GameObject[] m_scrapIcons;

		[FormerlySerializedAs("dessertIcons")]
		[SerializeField]
		private GameObject[] m_dessertIcons;

		[FormerlySerializedAs("coinIcons")]
		[SerializeField]
		private GameObject[] m_coinIcons;

		private GameObject m_lootCrateAnimationInstance;

		private bool crateOpened;

		private bool m_levelLootCrateOpened;

		private class LootCrateRewardQueueElement
		{
			public LootCrateRewardQueueElement(LootCrateType _lootCrateType, LootCrate.AnalyticData _data, int _xp)
			{
				CrateType = _lootCrateType;
				data = _data;
				IsRewarded = false;
				XP = _xp;
			}

			public void SetRewarded()
			{
				IsRewarded = true;
				GameProgress.RemoveLootcrate(CrateType);
			}

			public LootCrateType CrateType;

			public LootCrate.AnalyticData data;

			public bool IsRewarded;

			public int XP;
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
}
