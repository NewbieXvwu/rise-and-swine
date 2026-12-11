using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public partial class LootWheel
	{
		private WheelSlot GetRewardSlot(int counter = 0)
		{
			const int maxRewardRollRetries = 10;
			if (counter > maxRewardRollRetries)
			{
				return null;
			}
			float totalWeight = 0f;
			for (int i = 0; i < wheelSlots.Length; i++)
			{
				totalWeight += wheelSlots[i].Probability;
			}
			if (totalWeight <= 0f)
			{
				return null;
			}
			float roll = UnityEngine.Random.Range(0f, 1f) * totalWeight;
			float accumulatedWeight = 0f;
			for (int j = 0; j < wheelSlots.Length; j++)
			{
				accumulatedWeight += wheelSlots[j].Probability;
				if (roll <= accumulatedWeight)
				{
					return wheelSlots[j];
				}
			}
			return GetRewardSlot(++counter);
		}

		private void GiveReward(WheelSlot slot)
		{
			const float partRewardShakeLeadInSeconds = 0.3f;
			LootWheelRewards.LootWheelReward reward;
			if (!slot.GetReward(out reward))
			{
				return;
			}
			switch (reward.Type)
			{
				case LootWheelRewards.RewardType.Dessert:
					RewardDesserts(reward.Amount);
					break;
				case LootWheelRewards.RewardType.Scrap:
					RewardScrap(reward.Amount);
					ScrapButton.Instance.UpdateAmount(false);
					break;
				case LootWheelRewards.RewardType.Powerup:
					RewardPowerup(reward.PowerupReward);
					break;
				case LootWheelRewards.RewardType.Part:
					RewardPart(reward.PartReward);
					break;
			}
			if (slot.SlotType == LootWheel.WheelSlotType.Part)
			{
				SetStarsEnabled((BasePart.PartTier)slot.RewardIndex, true, delegate
				{
					m_shakePlayback.State.AddAnimation(0, m_shakeAnimationName, false, 0f);
					CoroutineRunner.Instance.DelayAction(delegate
					{
						ShowRewardRoutine(slot, reward.Amount, reward.Type, delegate
						{
							SetCheckMark((BasePart.PartTier)slot.RewardIndex, true);
							PayoutFinished?.Invoke();
						});
					}, partRewardShakeLeadInSeconds, false);
				});
			}
			else
			{
				ShowRewardRoutine(slot, reward.Amount, reward.Type, delegate
				{
					slot.SetCollectIndicator(true);
					PayoutFinished?.Invoke();
				});
			}
		}

		private void RewardDesserts(int amount)
		{
			for (int i = 0; i < amount; i++)
			{
				int dessertIndex = UnityEngine.Random.Range(0, WPFMonoBehaviour.gameData.m_desserts.Count - 1);
				GameProgress.AddDesserts(WPFMonoBehaviour.gameData.m_desserts[dessertIndex].name, 1);
			}
		}

		private void RewardPart(BasePart part)
		{
			CustomizationManager.UnlockPart(part, "_LootWheel");
		}

		private void RewardScrap(int amount)
		{
			GameProgress.AddScrap(amount);
		}

		private void RewardPowerup(LootCrateRewards.Powerup powerup)
		{
			switch (powerup)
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
		}

		private void ShowRewardRoutine(WheelSlot slot, int rewardAmount, LootWheelRewards.RewardType reward, Action OnEnd)
		{
			const float rewardRevealDelaySeconds = 0.5f;
			bool showHorns;
			GameObject rewardImage;
			LootWheelRewardingRoutine.BackgroundType backgroundType;
			if (slot.SlotType == LootWheel.WheelSlotType.Part)
			{
				if (slot.RewardIndex == 1)
				{
					rewardImage = m_commonPart.transform.parent.gameObject;
					backgroundType = LootWheelRewardingRoutine.BackgroundType.Common;
				}
				else if (slot.RewardIndex == 2)
				{
					rewardImage = m_rarePart.transform.parent.gameObject;
					backgroundType = LootWheelRewardingRoutine.BackgroundType.Rare;
				}
				else
				{
					rewardImage = m_epicPart.transform.parent.gameObject;
					backgroundType = LootWheelRewardingRoutine.BackgroundType.Epic;
				}
				showHorns = true;
				backgroundType = ((reward != LootWheelRewards.RewardType.Part) ? LootWheelRewardingRoutine.BackgroundType.Regular : backgroundType);
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.lootWheelJackPot);
			}
			else
			{
				rewardImage = slot.CollectableIcon;
				backgroundType = LootWheelRewardingRoutine.BackgroundType.Regular;
				showHorns = false;
			}
			CoroutineRunner.Instance.DelayAction(delegate
			{
				m_rewardRoutine.ShowRewarding(showHorns, rewardAmount, Instantiate<GameObject>(rewardImage), backgroundType, OnEnd);
				m_popup.DoneButtonEnabled = true;
				if ((!Singleton<BuildCustomizationLoader>.Instance.IsOdyssey && m_currentSpin < TotalRewards) || (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey && m_currentSpin < m_odysseySpinCount))
				{
					m_popup.SpinButtonEnabled = true;
					m_currentPrice = CalculateSpinPrice(m_currentSpin);
					SetPriceToButton(m_currentPrice);
					SetSpinText(m_currentSpin);
				}
			}, rewardRevealDelaySeconds, false);
		}

		private void SendFlurryLootWheelSpinEvent(WheelSlot slot, int snoutCost)
		{
		}
	}
}
