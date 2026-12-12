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
	public partial class WorkshopMenu
	{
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

		public void ChainPulled()
		{
			if (pullChainButton.IsActivating)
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
	}
}
