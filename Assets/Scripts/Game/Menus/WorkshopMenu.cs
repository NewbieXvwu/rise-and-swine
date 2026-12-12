using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class WorkshopMenu : MonoBehaviour
	{
		public static bool FirstLootCrateCollected
		{
			get
			{
				return GameProgress.GetBool(ProgressKeys.CollectedFirstLootCrate, false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool(ProgressKeys.CollectedFirstLootCrate, value, GameProgress.Location.Local);
			}
		}

		public static bool AnyLootCrateCollected
		{
			get
			{
				return GameProgress.GetBool(ProgressKeys.AnyLootCrateCollected, false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool(ProgressKeys.AnyLootCrateCollected, value, GameProgress.Location.Local);
			}
		}

		private bool IsMachineLocked
		{
			get
			{
				return machineIsLocked || introPlaying;
			}
		}

		private SpriteText MachineLabel
		{
			get
			{
				return (!IsAlienMachine) ? normalMachineLabel : alienMachineLabel;
			}
		}

		private bool IsAlienMachine
		{
			get
			{
				return alienConverter.IsAlienMachine;
			}
		}

		private void Awake()
		{
			gameData = WPFMonoBehaviour.gameData;
			AlienCraftingMachineConverter beginUpgradeConverter = alienConverter;
			beginUpgradeConverter.OnBeginUpgrade += new Action(OnUpgradeMachineBegin);
			AlienCraftingMachineConverter behindCurtainConverter = alienConverter;
			behindCurtainConverter.OnMachineBehindCurtain += new Action(OnMachineBehindCurtain);
			AlienCraftingMachineConverter endUpgradeConverter = alienConverter;
			endUpgradeConverter.OnEndUpgrade += new Action(OnUpgradeMachineEnd);
			Transform partListTransform = base.transform.Find("LowerRightButtons/PartList");
			if (partListTransform != null)
			{
				partListingButton = partListTransform.GetComponent<CustomizePartWidget>();
			}
			else
			{
				Debug.LogError("WorkshopMenu: no LowerRightButtons/PartList child", this);
			}
			commonPrice = Singleton<GameConfigurationManager>.Instance.GetValue<int>(WorkshopMenu.CRAFT_PRICE_CONFIG_KEY, BasePart.PartTier.Common.ToString());
			rarePrice = Singleton<GameConfigurationManager>.Instance.GetValue<int>(WorkshopMenu.CRAFT_PRICE_CONFIG_KEY, BasePart.PartTier.Rare.ToString());
			epicPrice = Singleton<GameConfigurationManager>.Instance.GetValue<int>(WorkshopMenu.CRAFT_PRICE_CONFIG_KEY, BasePart.PartTier.Epic.ToString());
			ShopManager.onPurchaseSucceeded += OnItemPurchase;
			KeyListener.keyReleased += HandleKeyReleased;
			WorkshopMenu.isDestroyed = false;
		}

		private void OnUpgradeMachineBegin()
		{
			machineIsLocked = true;
		}

		private void OnMachineBehindCurtain()
		{
			UpdateLiquidTank((float)currentMachineScrapAmount, (float)AlienCustomizationManager.GetPrice(), false);
			UpdateAlienPartSilhouette();
		}

		private void OnUpgradeMachineEnd()
		{
			machineIsLocked = false;
			machineAnimation.State.End += OnMachineAnimationEnd;
			machineAnimation.State.Start += OnMachineAnimationStart;
			machineAnimation.State.Event += OnAnimationEvent;
		}

		private void HandleKeyReleased(KeyCode obj)
		{
			if (obj == KeyCode.Escape && !machineIsLocked)
			{
				Singleton<GameManager>.Instance.LoadEpisodeSelection(true);
			}
		}

		private void OnItemPurchase(ShopProduct type)
		{
			if (type == ShopProduct.WoodenLootCrate || type == ShopProduct.MetalLootCrate || type == ShopProduct.GoldenLootCrate)
			{
				partListingButton.UpdateNewTagState();
			}
		}

		private void OnEnable()
		{
			EventManager.Connect(this, new EventManager.OnEvent<CraftingMachineEvent>(OnCraftingMachineEvent));
			if (machineIdleLoop != null)
			{
				AudioSource idleLoopSource = machineIdleLoop.GetComponent<AudioSource>();
				if (idleLoopSource != null)
				{
					AudioOutput.Play(idleLoopSource);
				}
			}
		}

		private void Start()
		{
			CoroutineRunner.Instance.StartCoroutine(Init());
		}

		private IEnumerator Init()
		{
			if (alienConverter.IsAlienMachine && alienConverter.RoutineShown)
			{
				alienConverter.ConvertToAlien();
				UpdateAlienPartSilhouette();
				UpdateLiquidTank((float)currentMachineScrapAmount, (float)AlienCustomizationManager.GetPrice(), true);
			}
			SetMachineScrapAmount(GameProgress.GetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local, null));
			currentMachineScrapAmount = targetMachineScrapAmount;
			UpdateMachineScrapLabel();
			pullChainButton.LockDragging(true);
			pullChainButton.SetPositionOffset(Vector3.up * 10f);
			machineAnimation.State.End += OnMachineAnimationEnd;
			machineAnimation.State.Start += OnMachineAnimationStart;
			machineAnimation.State.Event += OnAnimationEvent;
			SetMachineAnimation(introAnimationName, false, false, true);
			machineAnimation.TimeScale = 0f;
			yield return new WaitForSeconds(0.1f);
			if (WorkshopMenu.isDestroyed)
			{
				yield break;
			}
			machineAnimation.TimeScale = 1f;
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.machineIntro);
			int idleAnimationIndex = (int)GetPartTierFromAmount(GameProgress.GetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local, null));
			SetMachineAnimation(idleAnimationNames[idleAnimationIndex], true, true, true);
			if (collectRewardButton != null)
			{
				collectRewardButton.SetActive(false);
			}
			yield return new WaitForSeconds(1f);
			if (WorkshopMenu.isDestroyed)
			{
				yield break;
			}
			SetMachineIdleSound(idleAnimationIndex);
			float remainingChainOffsetFactor = 1f;
			while (remainingChainOffsetFactor > 0f)
			{
				remainingChainOffsetFactor -= Time.deltaTime;
				pullChainButton.SetPositionOffset(Vector3.up * remainingChainOffsetFactor * 10f);
				yield return null;
				if (WorkshopMenu.isDestroyed)
				{
					yield break;
				}
			}
			pullChainButton.LockDragging(false);
			introPlaying = false;
			yield break;
		}

		private void OnDestroy()
		{
			WorkshopMenu.isDestroyed = true;
			// BackgroundMask keeps a static stack of layers across scenes. Left while the
			// reward is up, the menu used to release its layer only when the next level-up
			// reached its dead LevelUpEvent handler; now that the handler ends with the
			// menu, release it here, or every later popup leaves the screen darkened.
			if (m_rewardMaskShown)
			{
				BackgroundMask.Show(false, this, "Popup", null, Vector3.back, true);
				m_rewardMaskShown = false;
			}
			machineAnimation.State.End -= OnMachineAnimationEnd;
			machineAnimation.State.Start -= OnMachineAnimationStart;
			machineAnimation.State.Event -= OnAnimationEvent;
			AlienCraftingMachineConverter beginUpgradeConverter = alienConverter;
			beginUpgradeConverter.OnBeginUpgrade -= new Action(OnUpgradeMachineBegin);
			AlienCraftingMachineConverter behindCurtainConverter = alienConverter;
			behindCurtainConverter.OnMachineBehindCurtain -= new Action(OnMachineBehindCurtain);
			AlienCraftingMachineConverter endUpgradeConverter = alienConverter;
			endUpgradeConverter.OnEndUpgrade -= new Action(OnUpgradeMachineEnd);
			ShopManager.onPurchaseSucceeded -= OnItemPurchase;
			KeyListener.keyReleased -= HandleKeyReleased;
		}

		private void OnDisable()
		{
			EventManager.Disconnect(new EventManager.OnEvent<CraftingMachineEvent>(OnCraftingMachineEvent));
		}

		private void OnCraftingMachineEvent(CraftingMachineEvent data)
		{
			SetMachineScrapAmount(GameProgress.GetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local, null));
		}

		private void UpdateMachineScrapLabel()
		{
			if (MachineLabel != null)
			{
				MachineLabel.Text = string.Format("{0}", Mathf.Clamp(currentMachineScrapAmount, 0, int.MaxValue));
			}
		}

		private void SetMachineScrapAmount(int newAmount)
		{
			if (targetMachineScrapAmount == newAmount)
			{
				return;
			}
			targetMachineScrapAmount = newAmount;
			if (!IsAlienMachine && machineArrow != null)
			{
				float targetAngleMagnitude = 1f;
				machineArrowStutterStrength = 1f;
				if (newAmount > 0)
				{
					if (newAmount < commonPrice)
					{
						targetAngleMagnitude = (float)newAmount / (float)commonPrice * 38f;
						machineArrowStutterStrength = 1f;
					}
					else if (newAmount < rarePrice)
					{
						targetAngleMagnitude = 63f + (float)(newAmount - commonPrice) / (float)(rarePrice - commonPrice) * 22f;
						machineArrowStutterStrength = 2f;
					}
					else if (newAmount < epicPrice)
					{
						targetAngleMagnitude = 116f + (float)(newAmount - rarePrice) / (float)(epicPrice - rarePrice) * 22f;
						machineArrowStutterStrength = 3f;
					}
					else
					{
						targetAngleMagnitude = 164f;
						machineArrowStutterStrength = 4f;
					}
					machineArrowStutterStrength *= 3f;
					targetAngleMagnitude = Mathf.Clamp(targetAngleMagnitude, 1f, 164f);
				}
				machineArrowTargetAngle = -targetAngleMagnitude;
				float startingAngle = machineArrow.localEulerAngles.z;
				if (Mathf.Approximately(startingAngle, 0f) || startingAngle < 0f)
				{
					startingAngle += 360f;
				}
				machineArrowFromAngle = startingAngle;
				arrowAngleFade = 0f;
			}
			else if (IsAlienMachine && liquidFillOverride != null)
			{
				UpdateLiquidTank((float)targetMachineScrapAmount, (float)AlienCustomizationManager.GetPrice(), false);
			}
		}

		public void OpenShop()
		{
			if (IsMachineLocked)
			{
				return;
			}
			SetActive(false);
			Singleton<ShopManager>.Instance.OpenShopPage(delegate
			{
				SetActive(true);
			}, "LootCrates");
		}

		private void SetActive(bool active)
		{
			foreach (GameObject workshopObject in hideObjects)
			{
				if (workshopObject)
				{
					workshopObject.SetActive(active);
				}
			}
			gameObject.SetActive(active);
		}

		public void OpenPartList()
		{
			if (pullLeverButton.IsActivating() || (IsMachineLocked && !waitingAnimationToEnd.Equals(introAnimationName)))
			{
				return;
			}
			if (partListingButton)
			{
				partListingButton.OpenPartList();
			}
		}

		public void GoBack()
		{
			if (IsMachineLocked && !waitingAnimationToEnd.Equals(introAnimationName))
			{
				return;
			}
			if ((Singleton<GameManager>.Instance.GetPrevGameState() == GameManager.GameState.LevelSelection || Singleton<GameManager>.Instance.GetPrevGameState() == GameManager.GameState.Level) && Singleton<GameManager>.Instance.CurrentEpisode != string.Empty)
			{
				Singleton<GameManager>.Instance.LoadLevelSelection(Singleton<GameManager>.Instance.CurrentEpisode, true);
			}
			else
			{
				Singleton<GameManager>.Instance.LoadEpisodeSelection(true);
			}
		}

		private void Update()
		{
			if (machineArrow != null)
			{
				float stutteringTargetAngle = machineArrowTargetAngle + 360f + (FloatMath.Sin(Time.time * machineArrowStutterStrength) + FloatMath.Sin(Time.time * 2f * machineArrowStutterStrength) * machineArrowStutterStrength * 0.4f);
				Vector3 targetEulerAngles = Vector3.forward * Mathf.Clamp(stutteringTargetAngle, 1f, 359f);
				arrowAngleFade += GameTime.DeltaTime;
				machineArrow.localEulerAngles = Vector3.Lerp(Vector3.forward * machineArrowFromAngle, targetEulerAngles, arrowAngleFade);
			}
			if (targetMachineScrapAmount != currentMachineScrapAmount && Time.realtimeSinceStartup >= nextLabelUpdate)
			{
				nextLabelUpdate = Time.realtimeSinceStartup + SoftCurrencyButton.updateInterval;
				int scrapIncrement = SoftCurrencyButton.GetDeltaAmount(currentMachineScrapAmount, targetMachineScrapAmount);
				if (currentMachineScrapAmount < targetMachineScrapAmount)
				{
					currentMachineScrapAmount += scrapIncrement;
				}
				else if (currentMachineScrapAmount > targetMachineScrapAmount)
				{
					currentMachineScrapAmount -= scrapIncrement;
				}
				UpdateMachineScrapLabel();
			}
			if (!IsMachineLocked && queuedAddScrapActions > 0)
			{
				queuedAddScrapActions--;
				AddScrap(0);
			}
		}

		public void ChainPulled()
		{
			if (pullChainButton.IsActivating())
			{
				return;
			}
			AddScrap(0);
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.pullChain);
		}

		public void AddScrap(int addScrapAmount = 0)
		{
			queuedAddScrapActions++;
			if (IsMachineLocked)
			{
				return;
			}
			queuedAddScrapActions--;
			int totalScrap = GameProgress.ScrapCount();
			int loadedScrap = GameProgress.GetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local, null);
			int availableScrap = totalScrap - loadedScrap;
			int commonCraftCost = Singleton<GameConfigurationManager>.Instance.GetValue<int>(WorkshopMenu.CRAFT_PRICE_CONFIG_KEY, BasePart.PartTier.Common.ToString());
			int rareCraftCost = Singleton<GameConfigurationManager>.Instance.GetValue<int>(WorkshopMenu.CRAFT_PRICE_CONFIG_KEY, BasePart.PartTier.Rare.ToString());
			int epicCraftCost = Singleton<GameConfigurationManager>.Instance.GetValue<int>(WorkshopMenu.CRAFT_PRICE_CONFIG_KEY, BasePart.PartTier.Epic.ToString());
			int legendaryCraftCost = AlienCustomizationManager.GetPrice();
			bool noCommonPartsToCraft = CustomizationManager.CustomizationCount(BasePart.PartTier.Common, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable) <= 0;
			bool noRarePartsToCraft = CustomizationManager.CustomizationCount(BasePart.PartTier.Rare, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable) <= 0;
			bool noEpicPartsToCraft = CustomizationManager.CustomizationCount(BasePart.PartTier.Epic, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable) <= 0;
			bool noLegendaryPartsToCraft = CustomizationManager.CustomizationCount(BasePart.PartTier.Legendary, CustomizationManager.PartFlags.Locked | CustomizationManager.PartFlags.Craftable) <= 0;
			BasePart.PartTier nextTier = BasePart.PartTier.Regular;
			int scrapToLoad = 0;
			int machineAnimationIndex;
			if (addScrapAmount > 0)
			{
				scrapToLoad = addScrapAmount;
				if (scrapToLoad + loadedScrap < commonCraftCost)
				{
					machineAnimationIndex = 0;
				}
				else if (scrapToLoad + loadedScrap < rareCraftCost)
				{
					machineAnimationIndex = 1;
				}
				else if (scrapToLoad + loadedScrap < epicCraftCost)
				{
					machineAnimationIndex = 2;
				}
				else if (IsAlienMachine && scrapToLoad + loadedScrap < legendaryCraftCost)
				{
					machineAnimationIndex = 2;
				}
				else
				{
					machineAnimationIndex = 3;
				}
				if (!IsAlienMachine && scrapToLoad + loadedScrap > epicCraftCost)
				{
					scrapToLoad = epicCraftCost - loadedScrap;
				}
				else if (IsAlienMachine && scrapToLoad + loadedScrap > legendaryCraftCost)
				{
					scrapToLoad = legendaryCraftCost - loadedScrap;
				}
			}
			else if (!noCommonPartsToCraft && loadedScrap < commonCraftCost)
			{
				nextTier = BasePart.PartTier.Common;
				scrapToLoad = commonCraftCost - loadedScrap;
				machineAnimationIndex = 0;
			}
			else if (!noRarePartsToCraft && loadedScrap < rareCraftCost)
			{
				nextTier = BasePart.PartTier.Rare;
				scrapToLoad = rareCraftCost - loadedScrap;
				machineAnimationIndex = 1;
			}
			else if (!noEpicPartsToCraft && loadedScrap < epicCraftCost)
			{
				nextTier = BasePart.PartTier.Epic;
				scrapToLoad = epicCraftCost - loadedScrap;
				machineAnimationIndex = 2;
			}
			else if (IsAlienMachine && !noLegendaryPartsToCraft && loadedScrap < legendaryCraftCost)
			{
				nextTier = BasePart.PartTier.Legendary;
				scrapToLoad = legendaryCraftCost - loadedScrap;
				machineAnimationIndex = 0;
			}
			else
			{
				machineAnimationIndex = 3;
			}
			if (scrapToLoad > 0 && availableScrap > 0)
			{
				if (scrapToLoad > availableScrap)
				{
					ShowGetMoreScrapDialog(scrapToLoad - availableScrap, nextTier);
					scrapToLoad = availableScrap;
				}
				int previousAnimationIndex = (int)GetPartTierFromAmount(loadedScrap);
				loadedScrap += scrapToLoad;
				GameProgress.SetInt(ProgressKeys.MachineScrapAmount, loadedScrap, GameProgress.Location.Local);
				EventManager.Send(new CraftingMachineEvent(WorkshopMenu.CraftingMachineAction.AddScrap, GameProgress.GetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local, null)));
				machineAnimationIndex = (int)GetPartTierFromAmount(loadedScrap);
				if (machineAnimationIndex >= 0)
				{
					SetMachineAnimation(chainPullAnimationName, false, true, false);
					SetMachineAnimation(feedAnimationNames[machineAnimationIndex], false, false, true);
					SetMachineAnimation(idleAnimationNames[machineAnimationIndex], true, true, true);
					if (machineAnimationIndex != previousAnimationIndex)
					{
						SetMachineIdleSound(machineAnimationIndex);
					}
				}
				StartCoroutine(MoveNuts(nutRootUpper, nutRootLower, scrapToLoad, 0.2f));
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.insertScrap);
			}
			else
			{
				queuedAddScrapActions = 0;
				SetMachineAnimation(idleAnimationNames[machineAnimationIndex], true, true, true);
				SetMachineIdleSound(machineAnimationIndex);
				if (scrapToLoad > 0 && availableScrap <= 0)
				{
					ShowGetMoreScrapDialog(scrapToLoad, nextTier);
				}
			}
		}

		private void ShowGetMoreScrapDialog(int missingScrapAmount, BasePart.PartTier nextTier)
		{
			GameData dialogGameData = Singleton<GameManager>.Instance.gameData;
			int coinsPerScrap = Singleton<GameConfigurationManager>.Instance.GetValue<int>("scrap_to_coin_value", "value");
			if (coinsPerScrap > 0)
			{
				int coinCost = missingScrapAmount * coinsPerScrap;
				if (getMoreScrapDialog == null && dialogGameData.m_getMoreScrapDialog != null)
				{
					GameObject dialogObject = Instantiate<GameObject>(dialogGameData.m_getMoreScrapDialog);
					dialogObject.transform.position = new Vector3(0f, 0f, -15f);
					getMoreScrapDialog = dialogObject.GetComponent<GetMoreScrapDialog>();
				}
				if (getMoreScrapDialog != null)
				{
					getMoreScrapDialog.SetScrapAmount(missingScrapAmount, nextTier);
					getMoreScrapDialog.ConfirmButtonText = string.Format("[snout] {0}", coinCost);
					getMoreScrapDialog.ShowConfirmEnabled = (() => true);
					getMoreScrapDialog.Close();
					getMoreScrapDialog.SetOnConfirm(delegate
					{
						if (GameProgress.UseSnoutCoins(coinCost))
						{
							Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse);
							GameProgress.AddScrap(missingScrapAmount);
							SnoutButton.Instance.UpdateAmount(false);
							AddScrap(0);
							getMoreScrapDialog.Close();
						}
						else
						{
							getMoreScrapDialog.Close();
							NotEnoughCoinsPopup.Show();
						}
					});
					getMoreScrapDialog.Open();
				}
			}
		}

		private IEnumerator MoveNuts(Transform spawnTf, Transform targetTf, int amount, float waitTime)
		{
			if (amount <= 0)
			{
				yield break;
			}
			bool movingUp = targetTf.position.y > spawnTf.position.y;
			yield return new WaitForSeconds(waitTime);
			Transform[] nuts = new Transform[10];
			for (int nutIndex = 0; nutIndex < nuts.Length; nutIndex++)
			{
				GameObject nutObject = Instantiate<GameObject>(nutPrefabs[0]);
				nuts[nutIndex] = nutObject.transform;
				nuts[nutIndex].position = spawnTf.position + Vector3.right * ((float)UnityEngine.Random.Range(0, nutIndex) / 10f) - Vector3.right;
				nuts[nutIndex].localEulerAngles = Vector3.forward * UnityEngine.Random.Range(0f, 180f);
			}
			int remainingNutCount = nuts.Length;
			float elapsedTime = 0f;
			while (remainingNutCount > 0)
			{
				elapsedTime += Time.deltaTime;
				for (int nutIndex = 0; nutIndex < nuts.Length; nutIndex++)
				{
					if (nuts[nutIndex] != null)
					{
						float horizontalOffsetToTarget = targetTf.position.x - nuts[nutIndex].position.x;
						if (movingUp)
						{
							nuts[nutIndex].position += Vector3.up * Time.deltaTime * ((float)(nutIndex * 2) + 30f) + Vector3.right * horizontalOffsetToTarget * Time.deltaTime * 10f;
						}
						else
						{
							nuts[nutIndex].position -= Vector3.up * Time.deltaTime * ((float)(nutIndex * 2) + 30f) - Vector3.right * horizontalOffsetToTarget * Time.deltaTime * 10f;
						}
						if ((movingUp && nuts[nutIndex].position.y > targetTf.position.y) || (!movingUp && nuts[nutIndex].position.y < targetTf.position.y))
						{
							if (elapsedTime >= 0.8f)
							{
								Destroy(nuts[nutIndex].gameObject);
								remainingNutCount--;
							}
							else
							{
								nuts[nutIndex].position = spawnTf.position + Vector3.right * 3f * ((float)UnityEngine.Random.Range(0, nutIndex) / 10f) - Vector3.right;
							}
						}
					}
				}
				yield return null;
			}
			yield break;
		}

		private void RemoveScrap(int removeAmount)
		{
			int loadedScrap = GameProgress.GetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local, null);
			if (loadedScrap >= removeAmount)
			{
				GameProgress.SetInt(ProgressKeys.MachineScrapAmount, loadedScrap - removeAmount, GameProgress.Location.Local);
				EventManager.Send(new CraftingMachineEvent(WorkshopMenu.CraftingMachineAction.RemoveScrap, GameProgress.GetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local, null)));
			}
			else
			{
				ResetScrap(false);
			}
		}

		public void ResetScrap(bool playAnimation = true)
		{
			if (IsMachineLocked)
			{
				return;
			}
			queuedAddScrapActions = 0;
			if (playAnimation)
			{
				int loadedScrap = GameProgress.GetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local, null);
				if (loadedScrap > 0)
				{
					SetMachineAnimation(resetAnimationName, false, false, true);
					SetMachineAnimation(idleAnimationNames[0], true, true, true);
					StartCoroutine(MoveNuts(nutRootLower, nutRootUpper, loadedScrap, 0.5f));
					Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.ejectScrap);
				}
			}
			GameProgress.SetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local);
			EventManager.Send(new CraftingMachineEvent(WorkshopMenu.CraftingMachineAction.ResetScrap, 0));
			SetMachineIdleSound(0);
		}

		private BasePart.PartTier GetPartTierFromAmount(int amount)
		{
			for (int tierIndex = 3; tierIndex > 0; tierIndex--)
			{
				if (amount == AlienCustomizationManager.GetPrice())
				{
					return BasePart.PartTier.Legendary;
				}
				GameConfigurationManager configuration = Singleton<GameConfigurationManager>.Instance;
				string craftPriceKey = WorkshopMenu.CRAFT_PRICE_CONFIG_KEY;
				BasePart.PartTier candidateTier = (BasePart.PartTier)tierIndex;
				if (amount >= configuration.GetValue<int>(craftPriceKey, candidateTier.ToString()))
				{
					return (BasePart.PartTier)tierIndex;
				}
			}
			return BasePart.PartTier.Regular;
		}

		public void CraftSelectedPart()
		{
			if (IsMachineLocked)
			{
				return;
			}
			queuedAddScrapActions = 0;
			BasePart.PartTier selectedTier = GetPartTierFromAmount(GameProgress.GetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local, null));
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.craftLeverCrank);
			if (selectedTier == BasePart.PartTier.Regular)
			{
				SetMachineAnimation(insufficientScrapAnimationName, false, false, true);
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.craftEmpty);
				MaterialAnimation labelAnimation = MachineLabel.GetComponent<MaterialAnimation>();
				if (labelAnimation != null)
				{
					labelAnimation.PlayAnimation(true, 5);
				}
				return;
			}
			SnoutButton.Instance.EnableButton(false);
			int craftCost = 0;
			BasePart craftedPart = null;
			if (selectedTier == BasePart.PartTier.Legendary && AlienCustomizationManager.GetNextUnlockable(out craftedPart))
			{
				craftCost = AlienCustomizationManager.GetPrice();
			}
			else if (selectedTier != BasePart.PartTier.Legendary)
			{
				craftCost = Singleton<GameConfigurationManager>.Instance.GetValue<int>(WorkshopMenu.CRAFT_PRICE_CONFIG_KEY, selectedTier.ToString());
				craftedPart = CustomizationManager.GetRandomCraftablePartFromTier(selectedTier, true);
			}
			if (craftedPart && craftCost > 0 && GameProgress.UseScrap(craftCost))
			{
				SetMachineAnimation((!IsAlienMachine) ? craftAnimationName : slimeCraftAnimationName, false, false, false);
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.craftPart);
				CustomizationManager.UnlockPart(craftedPart, "crafted");
				RemoveScrap(craftCost);
				SetMachineIdleSound(0);
				PlayerProgress.ExperienceType experienceType = PlayerProgress.ExperienceType.CommonPartCrafted;
				if (selectedTier == BasePart.PartTier.Rare)
				{
					experienceType = PlayerProgress.ExperienceType.RarePartCrafted;
				}
				if (selectedTier == BasePart.PartTier.Epic)
				{
					experienceType = PlayerProgress.ExperienceType.EpicPartCrafted;
				}
				if (selectedTier == BasePart.PartTier.Legendary)
				{
					experienceType = PlayerProgress.ExperienceType.LegendaryPartCrafted;
				}
				PlayerProgressBar.Instance.DelayUpdate();
				int awardedExperience = Singleton<PlayerProgress>.Instance.AddExperience(experienceType);
				ShowReward(craftedPart, awardedExperience);
				string craftedCountKey = ProgressKeys.CraftCount(PartTierSaveNames.Of(craftedPart.m_partTier));
				int craftedCount = GameProgress.GetInt(craftedCountKey, 0, GameProgress.Location.Local, null);
				GameProgress.SetInt(craftedCountKey, craftedCount + 1, GameProgress.Location.Local);
				partsCraftedWhileInScreen++;
				EventManager.Send(new CraftingMachineEvent(WorkshopMenu.CraftingMachineAction.CraftPart, 0));
			}
			else if (craftedPart)
			{
			}
		}

		private void ShowReward(BasePart part, int exp)
		{
			if (rewardGameObject != null)
			{
				Destroy(rewardGameObject);
			}
			rewardGameObject = Instantiate<GameObject>(lootRewardBackgrounds[(int)part.m_partTier]);
			rewardGameObject.transform.parent = rewardSpawnRoot.transform;
			rewardGameObject.transform.localPosition = Vector3.zero;
			rewardGameObject.transform.localScale = Vector3.one * 2f;
			rewardGameObject.transform.localRotation = Quaternion.identity;
			GameObject rewardIcon = Instantiate<GameObject>(part.m_constructionIconSprite.gameObject);
			LootRewardElement rewardElement = rewardGameObject.GetComponent<LootRewardElement>();
			if (rewardElement)
			{
				rewardIcon.transform.parent = rewardElement.IconRoot;
			}
			rewardIcon.transform.localPosition = -Vector3.forward * 0.5f;
			rewardIcon.transform.localScale = Vector3.one * 1.5f;
			rewardIcon.transform.localEulerAngles = Vector3.forward * 270f;
			StartCoroutine(WaitForReward(rewardGameObject, exp));
		}

		private IEnumerator WaitForReward(GameObject reward, int exp)
		{
			Transform[] rewardTransforms = reward.GetComponentsInChildren<Transform>();
			foreach (Transform rewardTransform in rewardTransforms)
			{
				rewardTransform.gameObject.layer = LayerMask.NameToLayer("Default");
			}
			MeshRenderer[] rewardRenderers = reward.GetComponentsInChildren<MeshRenderer>();
			foreach (MeshRenderer rewardRenderer in rewardRenderers)
			{
				rewardRenderer.sortingLayerName = "Default";
				rewardRenderer.sortingOrder = 0;
			}
			reward.SetActive(false);
			float remainingWait = 1f;
			while (remainingWait > 0f)
			{
				remainingWait -= Time.deltaTime;
				yield return null;
			}
			reward.SetActive(true);
			remainingWait = 6.18f;
			while (remainingWait > 0f)
			{
				remainingWait -= Time.deltaTime;
				yield return null;
			}
			if (IsAlienMachine)
			{
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.alienMachineReveal);
			}
			foreach (MeshRenderer rewardRenderer in rewardRenderers)
			{
				rewardRenderer.sortingLayerName = "Popup";
				rewardRenderer.sortingOrder = 0;
			}
			reward.transform.ResetPosition(TransformCategory.Axis.Z);
			BackgroundMask.Show(true, this, "Popup", null, Vector3.forward, true);
			m_rewardMaskShown = true;
			ResourceBar.Instance.ShowItem(ResourceBar.Item.PlayerProgress, true, false);
			foreach (Transform rewardTransform in rewardTransforms)
			{
				rewardTransform.gameObject.layer = LayerMask.NameToLayer("HUD");
			}
			yield return new WaitForSeconds(2f);
			if (PlayerProgressBar.Instance)
			{
				PlayerProgressBar.Instance.AddParticles(reward, exp, 0f, 0f, delegate (bool active)
				{
					if (active)
					{
						ResourceBar.Instance.ShowItem(ResourceBar.Item.PlayerProgress, true, true);
					}
				});
			}
			if (collectRewardButton != null)
			{
				collectRewardButton.SetActive(true);
			}
			// Only CollectReward disconnects. Left while the reward is up (the settings
			// panel's debug menu loads another scene), the dead menu used to get the next
			// level-up: it showed the snout coins on the live resource bar and then threw
			// MissingReferenceException, which skipped the rest of
			// PlayerProgress.CheckLevelUp and every LevelUpEvent handler after it.
			EventManager.Connect(this, new EventManager.OnEvent<LevelUpEvent>(OnPlayerLevelUp));
			yield break;
		}

#if UNITY_EDITOR
		// Shows a reward as crafting does, without the crafting, for the smoke test
		// that leaves the Workshop while the reward is up.
		internal void ShowRewardForTests(GameObject reward)
		{
			StartCoroutine(WaitForReward(reward, 0));
		}
#endif

		private void OnPlayerLevelUp(LevelUpEvent data)
		{
			CollectReward(false);
		}

		public void CollectReward(bool hideProgressBar = true)
		{
			EventManager.Disconnect(new EventManager.OnEvent<LevelUpEvent>(OnPlayerLevelUp));
			if (collectRewardButton != null)
			{
				collectRewardButton.SetActive(false);
			}
			if (rewardGameObject != null)
			{
				Destroy(rewardGameObject);
			}
			machineIsLocked = false;
			BackgroundMask.Show(false, this, "Popup", null, Vector3.back, true);
			m_rewardMaskShown = false;
			if (hideProgressBar)
			{
				ResourceBar.Instance.ShowItem(ResourceBar.Item.PlayerProgress, false, true);
			}
			ResourceBar.Instance.ShowItem(ResourceBar.Item.SnoutCoin, true, true);
			SetMachineAnimation(hideRewardAnimationName, false, false, true);
			partListingButton.UpdateNewTagState();
			if (!IsAlienMachine)
			{
				customizationsFullCheck.Check();
			}
			else
			{
				UpdateAlienPartSilhouette();
			}
			alienConverter.Check();
		}

		private void SetMachineAnimation(string newAnimation, bool loop = false, bool queue = false, bool releaseAfterEnd = true)
		{
			if (machineAnimation != null)
			{
				if (queue)
				{
					machineAnimation.State.AddAnimation(0, newAnimation, loop, 0f);
				}
				else
				{
					machineIsLocked = true;
					waitingAnimationToEnd = ((!releaseAfterEnd) ? string.Empty : newAnimation);
					machineAnimation.State.SetAnimation(0, newAnimation, loop);
				}
			}
		}

		private void OnMachineAnimationStart(SpineCompactAnimationState state, int trackIndex)
		{
			if (idleAnimationNames != null && idleAnimationNames.Length > 3)
			{
				bool isEpicIdle = idleAnimationNames[3].Equals(state.ToString());
				if (machineSmokePuffEffect != null)
				{
					if (isEpicIdle)
					{
						machineSmokePuffEffect.Play();
					}
					else
					{
						machineSmokePuffEffect.Stop();
					}
				}
			}
		}

		private void OnMachineAnimationEnd(SpineCompactAnimationState state, int trackIndex)
		{
			if (waitingAnimationToEnd.Equals(state.ToString()))
			{
				machineIsLocked = false;
			}
			if (introAnimationName.Equals(state.ToString()))
			{
				EventManager.Send(new CraftingMachineEvent(WorkshopMenu.CraftingMachineAction.Idle, 0));
			}
		}

		private void SetMachineIdleSound(int index)
		{
			int idleSoundIndex = Mathf.Clamp(index, 0, gameData.commonAudioCollection.machineIdles.Length - 1);
			if (machineIdleLoop == null)
			{
				machineIdleLoop = Singleton<AudioManager>.Instance.SpawnLoopingEffect(gameData.commonAudioCollection.machineIdles[idleSoundIndex], transform);
			}
			else
			{
				AudioSource idleLoopSource = machineIdleLoop.GetComponent<AudioSource>();
				Singleton<AudioManager>.Instance.StopLoopingEffect(idleLoopSource);
				machineIdleLoop = Singleton<AudioManager>.Instance.SpawnLoopingEffect(gameData.commonAudioCollection.machineIdles[idleSoundIndex], transform);
			}
		}

		private void OnAnimationEvent(SpineCompactAnimationState state, int trackIndex, SpineCompactEvent e)
		{
			string eventName = e.Name;
			if (eventName != null)
			{
				if (!(eventName == "Intro_MachineDrop"))
				{
					if (!(eventName == "InsufficientScrap"))
					{
						if (!(eventName == "Reset_Button_Push"))
						{
							if (!(eventName == "LightBulb"))
							{
								if (!(eventName == "Item_Extract"))
								{
									if (eventName == "Item_Drop")
									{
										Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.partCraftedJingle);
									}
								}
								else if (IsAlienMachine)
								{
									Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.craftingSlime);
								}
							}
							else
							{
								Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.lightBulb);
							}
						}
						else
						{
							Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.ejectScrapButton);
						}
					}
					else if (machineCraftEmptyEffect)
					{
						machineCraftEmptyEffect.Play();
					}
				}
				else if (machineDropEffect)
				{
					machineDropEffect.Play();
				}
			}
		}

		private void UpdateLiquidTank(float currentScrap, float requiredScrap, bool quick = false)
		{
			float fillFraction = currentScrap / requiredScrap;
			float fillHeight = maxFill * fillFraction;
			Vector3 targetLocalPosition = liquidFillOverride.localPosition;
			targetLocalPosition.y = fillHeight;
			if (quick)
			{
				liquidFillOverride.localPosition = targetLocalPosition;
			}
			else
			{
				StartCoroutine(CoroutineRunner.MoveObject(liquidFillOverride, targetLocalPosition, 1f, true));
			}
		}

		private void UpdateAlienPartSilhouette()
		{
			if (!AlienCustomizationManager.Initialized)
			{
				return;
			}
			if (!AlienCustomizationManager.HasCraftableItems)
			{
				nextAlienPartIcon.ClearSprite();
				checkMark.SetActive(true);
				return;
			}
			checkMark.SetActive(false);
			BasePart nextAlienPart;
			if (AlienCustomizationManager.GetNextUnlockable(out nextAlienPart))
			{
				string iconId = nextAlienPart.m_constructionIconSprite.Id;
				SpriteData iconSpriteData = Singleton<RuntimeSpriteDatabase>.Instance.Find(iconId);
				nextAlienPartIcon.SetSprite(nextAlienPart.m_constructionIconSprite.gameObject);
			}
			else
			{
				nextAlienPartIcon.ClearSprite();
			}
		}

		public static string CRAFT_PRICE_CONFIG_KEY = "part_crafting_prices";

		public static string SALVAGE_PRICE_CONFIG_KEY = "part_salvage_rewards";

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			WorkshopMenu.isDestroyed = true;
		}

		public static bool isDestroyed = true;

		[SerializeField]
		private SpriteText normalMachineLabel;

		[SerializeField]
		private SpriteText alienMachineLabel;

		[SerializeField]
		private Transform machineArrow;

		[SerializeField]
		private GameObject collectRewardButton;

		[SerializeField]
		private GameObject[] lootRewardBackgrounds;

		[SerializeField]
		private GameObject checkMark;

		[SerializeField]
		private GameObject rewardSpawnRoot;

		[SerializeField]
		private GameObject[] hideObjects;

		[SerializeField]
		private SpineCompactPlayback machineAnimation;

		[SerializeField]
		private string introAnimationName;

		[SerializeField]
		private string hideRewardAnimationName;

		[SerializeField]
		private string meterFillAnimationName;

		[SerializeField]
		private string resetAnimationName;

		[SerializeField]
		private string craftAnimationName;

		[SerializeField]
		private string slimeCraftAnimationName;

		[SerializeField]
		private string chainPullAnimationName;

		[SerializeField]
		private string insufficientScrapAnimationName;

		[SerializeField]
		private string[] feedAnimationNames;

		[SerializeField]
		private string[] idleAnimationNames;

		[SerializeField]
		private GameObject[] nutPrefabs;

		[SerializeField]
		private Transform nutRootUpper;

		[SerializeField]
		private Transform nutRootLower;

		[SerializeField]
		private PullButton pullChainButton;

		[SerializeField]
		private PullButton pullLeverButton;

		[SerializeField]
		private PartListing partListing;

		[SerializeField]
		private ParticleSystem machineDropEffect;

		[SerializeField]
		private ParticleSystem machineCraftEmptyEffect;

		[SerializeField]
		private ParticleSystem machineSmokePuffEffect;

		[SerializeField]
		private CustomizationsFullCheck customizationsFullCheck;

		private CustomizePartWidget partListingButton;

		[SerializeField]
		private AlienCraftingMachineConverter alienConverter;

		[SerializeField]
		private Transform liquidFillOverride;

		[SerializeField]
		private float maxFill;

		[SerializeField]
		private CustomShaderSprite nextAlienPartIcon;

		[SerializeField]
		private string alienSkinName;

		private GameData gameData;

		private bool machineIsLocked = true;

		private bool m_rewardMaskShown;

		private bool introPlaying = true;

		private string waitingAnimationToEnd = string.Empty;

		private float machineArrowFromAngle;

		private float machineArrowTargetAngle;

		private float machineArrowStutterStrength = 1f;

		private GameObject rewardGameObject;

		private int queuedAddScrapActions;

		private GetMoreScrapDialog getMoreScrapDialog;

		private int commonPrice;

		private int rarePrice;

		private int epicPrice;

		private int targetMachineScrapAmount;

		private int currentMachineScrapAmount;

		protected float nextLabelUpdate;

		private GameObject machineIdleLoop;

		private int partsCraftedWhileInScreen;

		private float arrowAngleFade;

		public enum CraftingMachineAction
		{
			None,
			Idle,
			ResetScrap,
			AddScrap,
			RemoveScrap,
			CraftPart
		}

		public struct CraftingMachineEvent : EventManager.Event
		{
			public CraftingMachineEvent(CraftingMachineAction action, int scrapAmountInMachine = 0)
			{
				this.action = action;
				this.scrapAmountInMachine = scrapAmountInMachine;
			}

			public CraftingMachineAction action;

			public int scrapAmountInMachine;
		}
	}
}
