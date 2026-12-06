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

namespace RiseAndSwine.Rewards
{
	public class LootWheel : WPFMonoBehaviour
	{
		private int TotalRewards
		{
			get
			{
				int totalRewards = 0;
				for (int i = 0; i < wheelSlots.Length; i++)
				{
					totalRewards += wheelSlots[i].TotalRewards;
				}
				return totalRewards;
			}
		}

		public event Action<WheelSlot> SpinCompleted;

		public event Action PayoutFinished;

		public bool Initialized
		{
			get
			{
				return initialized;
			}
		}

		public bool Dirty
		{
			get
			{
				return currentSpin > 0;
			}
		}

		private void Awake()
		{
			initialized = false;
			subscribed = false;
			shakePlayback = GetComponentInParent<SpineCompactPlayback>();
			spinner = new LootWheelSpinner(wheelRigidbody, needleTransform, wheelSlots);
			rewards = new LootWheelRewards();
			epicStarAnim = epicPartStarsRoot.gameObject.GetComponentInChildren<SpineCompactPlayback>(true);
			rareStarAnim = rarePartStarsRoot.gameObject.GetComponentInChildren<SpineCompactPlayback>(true);
			commonStarAnim = commonPartStarsRoot.gameObject.GetComponentInChildren<SpineCompactPlayback>(true);
		}

		private void OnDestroy()
		{
			if (epicStarAnim != null && epicStarAnim.State != null)
			{
				epicStarAnim.State.Complete -= OnStarAnimationComplete;
			}
			if (rareStarAnim != null && rareStarAnim.State != null)
			{
				rareStarAnim.State.Complete -= OnStarAnimationComplete;
			}
			if (commonStarAnim != null && commonStarAnim.State != null)
			{
				commonStarAnim.State.Complete -= OnStarAnimationComplete;
			}
			if (rewards != null)
			{
				LootWheelRewards wheelRewards = rewards;
				wheelRewards.OnInitialized -= new Action(Initialize);
			}
		}

		public void ForceReInit()
		{
			initialized = false;
			if (rewards.Initialized)
			{
				Initialize();
			}
			else
			{
				LootWheelRewards wheelRewards = rewards;
				wheelRewards.OnInitialized += new Action(Initialize);
			}
		}

		private void Initialize()
		{
			for (int i = 0; i < wheelSlots.Length; i++)
			{
				LootWheelRewards.LootWheelReward[] slotRewards = wheelSlots[i].InitReward(rewards);
				if (wheelSlots[i].SlotType == LootWheel.WheelSlotType.Part)
				{
					if (commonPart != null)
					{
						Destroy(commonPart);
					}
					commonPart = InstantiateRewardImage(commonPartRoot, slotRewards[0]);
					if (rarePart != null)
					{
						Destroy(rarePart);
					}
					rarePart = InstantiateRewardImage(rarePartRoot, slotRewards[1]);
					if (epicPart != null)
					{
						Destroy(epicPart);
					}
					epicPart = InstantiateRewardImage(epicPartRoot, slotRewards[2]);
				}
			}
			if (!subscribed)
			{
				if (epicStarAnim != null && epicStarAnim.State != null)
				{
					epicStarAnim.State.Complete += OnStarAnimationComplete;
				}
				if (rareStarAnim != null && rareStarAnim.State != null)
				{
					rareStarAnim.State.Complete += OnStarAnimationComplete;
				}
				if (commonStarAnim != null && commonStarAnim.State != null)
				{
					commonStarAnim.State.Complete += OnStarAnimationComplete;
				}
				subscribed = true;
			}
			SetStarsEnabled(BasePart.PartTier.Epic, false, null);
			SetStarsEnabled(BasePart.PartTier.Rare, false, null);
			SetStarsEnabled(BasePart.PartTier.Common, false, null);
			SetCheckMark(BasePart.PartTier.Epic, false);
			SetCheckMark(BasePart.PartTier.Rare, false);
			SetCheckMark(BasePart.PartTier.Common, false);
			currentSpin = 0;
			currentPrice = CalculateSpinPrice(currentSpin);
			SetPriceToButton(currentPrice);
			SetSpinText(currentSpin);
			popup.DoneButtonHidden = true;
			popup.SpinButtonEnabled = true;
			initialized = true;
		}

		private GameObject InstantiateRewardImage(Transform root, LootWheelRewards.LootWheelReward reward)
		{
			GameObject label = root.parent.Find("Label").gameObject;
			LootWheelRewards.RewardType type = reward.Type;
			GameObject rewardObject;
			if (type != LootWheelRewards.RewardType.Part)
			{
				if (type != LootWheelRewards.RewardType.Scrap)
				{
					return null;
				}
				label.SetActive(true);
				const float scrapAmountLabelVerticalOffset = -0.05f;
				const float scrapAmountLabelDepthOffset = -0.1f;
				const float scrapAmountLabelScale = 0.08f;
				rewardObject = Instantiate<GameObject>(scrapIconPrefab);
				GameObject amountLabel = Instantiate<GameObject>(genericTextPrefab);
				amountLabel.transform.parent = label.transform;
				amountLabel.transform.localPosition = Vector3.zero;
				amountLabel.transform.position += new Vector3(0f, scrapAmountLabelVerticalOffset, scrapAmountLabelDepthOffset);
				amountLabel.transform.localScale = new Vector3(scrapAmountLabelScale, scrapAmountLabelScale, 1f);
				TextMeshPro[] textMeshes = amountLabel.GetComponentsInChildren<TextMeshPro>();
				for (int i = 0; i < textMeshes.Length; i++)
				{
					WorldTextLayout layout = textMeshes[i].GetComponent<WorldTextLayout>();
					layout.Alignment = TextAlignment.Center;
					layout.Anchor = TextAnchor.MiddleCenter;
					textMeshes[i].text = reward.Amount.ToString();
				}
				SetLayer(amountLabel, base.gameObject.layer);
				SetSortingLayer(amountLabel, "Popup");
				SetOrderInLayer(amountLabel, 0);
			}
			else
			{
				rewardObject = Instantiate<GameObject>(reward.PartReward.m_constructionIconSprite.gameObject);
				label.SetActive(false);
			}
			rewardObject.transform.parent = root;
			rewardObject.transform.localPosition = Vector3.zero;
			SetSortingLayer(rewardObject, "Popup");
			SetLayer(rewardObject, base.gameObject.layer);
			SetOrderInLayer(rewardObject, 0);
			return rewardObject;
		}

		public void Spin()
		{
			if (!initialized || spinner.IsSpinning)
			{
				return;
			}
			WheelSlot rewardSlot = GetRewardSlot(0);
			if (rewardSlot != null && GameProgress.UseSnoutCoins(currentPrice))
			{
				if (currentPrice > 0)
				{
					Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse);
				}
				SnoutButton.Instance.UpdateAmount(false);
				popup.SpinButtonEnabled = false;
				popup.DoneButtonEnabled = false;
				spinner.Spin(rewardSlot, initialSpinTime, spinVelocity, decelerationRate, tickSoundRate, delegate
				{
					OnSpinEnd(rewardSlot);
				});
				SendFlurryLootWheelSpinEvent(rewardSlot, currentPrice);
			}
			else
			{
				NotEnoughCoinsPopup.Show();
				popup.gameObject.SetActive(true);
			}
		}

		private void OnSpinEnd(WheelSlot reward)
		{
			currentSpin++;
			SpinCompleted?.Invoke(reward);
			GiveReward(reward);
		}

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
					shakePlayback.State.AddAnimation(0, shakeAnimationName, false, 0f);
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
					rewardImage = commonPart.transform.parent.gameObject;
					backgroundType = LootWheelRewardingRoutine.BackgroundType.Common;
				}
				else if (slot.RewardIndex == 2)
				{
					rewardImage = rarePart.transform.parent.gameObject;
					backgroundType = LootWheelRewardingRoutine.BackgroundType.Rare;
				}
				else
				{
					rewardImage = epicPart.transform.parent.gameObject;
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
				rewardRoutine.ShowRewarding(showHorns, rewardAmount, Instantiate<GameObject>(rewardImage), backgroundType, OnEnd);
				popup.DoneButtonEnabled = true;
				if ((!Singleton<BuildCustomizationLoader>.Instance.IsOdyssey && currentSpin < TotalRewards) || (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey && currentSpin < odysseySpinCount))
				{
					popup.SpinButtonEnabled = true;
					currentPrice = CalculateSpinPrice(currentSpin);
					SetPriceToButton(currentPrice);
					SetSpinText(currentSpin);
				}
			}, rewardRevealDelaySeconds, false);
		}

		private void SetSpinText(int currentSpins)
		{
			bool isFreeSpin = currentSpins <= 0;
			spinText.SetActive(isFreeSpin);
			spinAgainText.SetActive(!isFreeSpin);
		}

		private int CalculateSpinPrice(int currentSpin)
		{
			const float spinPriceRoundingStep = 10f;
			if (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				return 0;
			}
			if (currentSpin <= 0)
			{
				return 0;
			}
			float priceStep = rewards.RewardValueAvg * 2f * rewards.SpinPriceVariation / (float)TotalRewards;
			float basePrice = rewards.RewardValueAvg * (1f - rewards.SpinPriceVariation);
			float price = (basePrice + (float)currentSpin * priceStep) * rewards.SpinPriceMultiplier;
			return Mathf.RoundToInt(price / spinPriceRoundingStep) * (int)spinPriceRoundingStep;
		}

		private void SetPriceToButton(int price)
		{
			if (price <= 0)
			{
				popup.ResetSpinButtonTextMaterials();
				popup.SpinButtonText = "TEXT_FREE";
				popup.RefreshSpinButtonTranslation();
			}
			else
			{
				popup.SpinButtonText = string.Format("[snout] {0}", price);
			}
		}

		private void SetStarsEnabled(BasePart.PartTier tier, bool enabled, Action OnAnimationEnd)
		{
			if (tier != BasePart.PartTier.Epic)
			{
				if (tier != BasePart.PartTier.Rare)
				{
					if (tier == BasePart.PartTier.Common)
					{
						SetStarEnabled(commonPartStarsRoot, enabled, OnAnimationEnd);
					}
				}
				else
				{
					SetStarEnabled(rarePartStarsRoot, enabled, OnAnimationEnd);
				}
			}
			else
			{
				SetStarEnabled(epicPartStarsRoot, enabled, OnAnimationEnd);
			}
		}

		private void SetCheckMark(BasePart.PartTier tier, bool enabled)
		{
			if (tier != BasePart.PartTier.Epic)
			{
				if (tier != BasePart.PartTier.Rare)
				{
					if (tier == BasePart.PartTier.Common)
					{
						SetCheckMark(commonPartStarsRoot.parent, enabled);
					}
				}
				else
				{
					SetCheckMark(rarePartStarsRoot.parent, enabled);
				}
			}
			else
			{
				SetCheckMark(epicPartStarsRoot.parent, enabled);
			}
		}

		private void SetStarEnabled(Transform starRoot, bool enabled, Action OnAnimationEnd)
		{
			starRoot.Find("Star").gameObject.SetActive(enabled);
			if (enabled)
			{
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.lootWheelStarExplosion);
				onStarAnimationEnd += OnAnimationEnd;
				SpineCompactPlayback starAnimation = starRoot.gameObject.GetComponentInChildren<SpineCompactPlayback>();
				starAnimation.State.AddAnimation(0, starAnimationName, false, 0f);
			}
		}

		private void OnStarAnimationComplete(SpineCompactAnimationState state, int trackIndex, int loopCount)
		{
			if (onStarAnimationEnd != null)
			{
				onStarAnimationEnd();
				onStarAnimationEnd = null;
			}
		}

		private void SetCheckMark(Transform root, bool enabled)
		{
			root.Find("Checked").gameObject.SetActive(enabled);
		}

		private void SetSortingLayer(GameObject go, string layer)
		{
			Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
			for (int i = 0; i < renderers.Length; i++)
			{
				renderers[i].sortingLayerName = layer;
			}
		}

		private void SetOrderInLayer(GameObject go, int order)
		{
			Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
			for (int i = 0; i < renderers.Length; i++)
			{
				renderers[i].sortingOrder = order;
			}
		}

		private void SetLayer(GameObject go, int layer)
		{
			go.layer = layer;
			for (int i = 0; i < go.transform.childCount; i++)
			{
				SetLayer(go.transform.GetChild(i).gameObject, layer);
			}
		}

		private void SendFlurryLootWheelSpinEvent(WheelSlot slot, int snoutCost)
		{
		}

		[SerializeField]
		private Transform needleTransform;

		[SerializeField]
		private Rigidbody wheelRigidbody;

		[SerializeField]
		private WheelSlot[] wheelSlots;

		[SerializeField]
		private LootWheelRewardingRoutine rewardRoutine;

		private SpineCompactPlayback shakePlayback;

		[SerializeField]
		private string starAnimationName;

		[SerializeField]
		private string shakeAnimationName;

		[SerializeField]
		private Transform epicPartRoot;

		[SerializeField]
		private Transform rarePartRoot;

		[SerializeField]
		private Transform commonPartRoot;

		[SerializeField]
		private Transform epicPartStarsRoot;

		[SerializeField]
		private Transform rarePartStarsRoot;

		[SerializeField]
		private Transform commonPartStarsRoot;

		[SerializeField]
		private LootWheelPopup popup;

		[SerializeField]
		private GameObject spinText;

		[SerializeField]
		private GameObject spinAgainText;

		[SerializeField]
		private GameObject scrapIconPrefab;

		[SerializeField]
		private GameObject genericTextPrefab;

		[SerializeField]
		private float initialSpinTime = 0.75f;

		[SerializeField]
		private float decelerationRate = 0.15f;

		[SerializeField]
		private float spinVelocity = 30f;

		[SerializeField]
		private float tickSoundRate = 5f;

		[SerializeField]
		private int odysseySpinCount;

		private LootWheelSpinner spinner;

		private LootWheelRewards rewards;

		private bool initialized;

		private bool subscribed;

		private GameObject epicPart;

		private GameObject rarePart;

		private GameObject commonPart;

		private int currentSpin;

		private int currentPrice;

		private Action onStarAnimationEnd;

		private SpineCompactPlayback epicStarAnim;

		private SpineCompactPlayback rareStarAnim;

		private SpineCompactPlayback commonStarAnim;

		public enum WheelSlotType
		{
			Part,
			Scrap1,
			Scrap2,
			Dessert1,
			Dessert2,
			Dessert3,
			Powerup
		}

		[Serializable]
		public class WheelSlot
		{
			public float RotationBegin
			{
				get
				{
					return m_rotationBegin;
				}
			}

			public float RotationEnd
			{
				get
				{
					return m_rotationEnd;
				}
			}

			public WheelSlotType SlotType
			{
				get
				{
					return m_slotType;
				}
			}

			public int RewardIndex
			{
				get
				{
					return m_rewardIndex;
				}
			}

			public bool RewardsCollected
			{
				get
				{
					return m_rewardIndex >= m_rewards.Length;
				}
			}

			public int RewardsLeft
			{
				get
				{
					return m_rewards.Length - m_rewardIndex;
				}
			}

			public int TotalRewards
			{
				get
				{
					return m_rewards.Length;
				}
			}

			public GameObject CollectableIcon
			{
				get
				{
					return m_collectableIcon;
				}
			}

			public float Probability
			{
				get
				{
					if (m_rewardIndex >= m_rewards.Length)
					{
						return 0f;
					}
					float totalProbability = 0f;
					for (int i = 0; i < m_probabilities.Length; i++)
					{
						totalProbability += m_probabilities[i];
					}
					return totalProbability;
				}
			}

			public LootWheelRewards.LootWheelReward[] InitReward(LootWheelRewards rewards)
			{
				m_rewardIndex = 0;
				switch (m_slotType)
				{
					case LootWheel.WheelSlotType.Part:
						m_rewards = new LootWheelRewards.LootWheelReward[]
						{
						rewards.GetReward(LootWheelRewards.WheelReward.CommonPart),
						rewards.GetReward(LootWheelRewards.WheelReward.RarePart),
						rewards.GetReward(LootWheelRewards.WheelReward.EpicPart)
						};
						break;
					case LootWheel.WheelSlotType.Scrap1:
						m_rewards = new LootWheelRewards.LootWheelReward[]
						{
						rewards.GetReward(LootWheelRewards.WheelReward.Scrap1)
						};
						break;
					case LootWheel.WheelSlotType.Scrap2:
						m_rewards = new LootWheelRewards.LootWheelReward[]
						{
						rewards.GetReward(LootWheelRewards.WheelReward.Scrap2)
						};
						break;
					case LootWheel.WheelSlotType.Dessert1:
						m_rewards = new LootWheelRewards.LootWheelReward[]
						{
						rewards.GetReward(LootWheelRewards.WheelReward.Dessert1)
						};
						break;
					case LootWheel.WheelSlotType.Dessert2:
						m_rewards = new LootWheelRewards.LootWheelReward[]
						{
						rewards.GetReward(LootWheelRewards.WheelReward.Dessert2)
						};
						break;
					case LootWheel.WheelSlotType.Dessert3:
						m_rewards = new LootWheelRewards.LootWheelReward[]
						{
						rewards.GetReward(LootWheelRewards.WheelReward.Dessert3)
						};
						break;
					case LootWheel.WheelSlotType.Powerup:
						m_rewards = new LootWheelRewards.LootWheelReward[]
						{
						rewards.GetReward(LootWheelRewards.WheelReward.Powerup)
						};
						break;
				}
				m_probabilities = new float[m_rewards.Length];
				for (int i = 0; i < m_probabilities.Length; i++)
				{
					float valueRatio = (float)rewards.TotalRewardValues / (float)m_rewards[i].TotalValue;
					m_probabilities[i] = valueRatio / rewards.TotalRewardInverseValues;
				}
				if (m_countIndicator != null && m_rewards.Length > 0)
				{
					TextMeshPro[] countTexts = m_countIndicator.gameObject.GetComponentsInChildren<TextMeshPro>();
					for (int j = 0; j < countTexts.Length; j++)
					{
						countTexts[j].text = m_rewards[0].Amount.ToString();
					}
				}
				if (m_slotType == LootWheel.WheelSlotType.Part)
				{
					CheckDuplicateParts();
				}
				if (m_slotType == LootWheel.WheelSlotType.Powerup && m_rewards.Length > 0)
				{
					CreatePowerupIcon(m_rewards[0].PowerupReward);
				}
				m_collectedIndicator.SetActive(false);
				return m_rewards;
			}

			public void SetCollectIndicator(bool set)
			{
				m_collectedIndicator.SetActive(set);
			}

			public bool PeekReward(out LootWheelRewards.LootWheelReward reward)
			{
				if (m_rewardIndex < m_rewards.Length && m_rewardIndex >= 0)
				{
					reward = m_rewards[m_rewardIndex];
					return true;
				}
				reward = LootWheelRewards.LootWheelReward.Empty;
				return false;
			}

			public bool GetReward(out LootWheelRewards.LootWheelReward reward)
			{
				if (m_rewardIndex < m_rewards.Length && m_rewardIndex >= 0)
				{
					reward = m_rewards[m_rewardIndex++];
					return true;
				}
				reward = LootWheelRewards.LootWheelReward.Empty;
				return false;
			}

			private void CheckDuplicateParts()
			{
				ConfigData salvageConfig = Singleton<GameConfigurationManager>.Instance.GetConfig("part_salvage_rewards");
				for (int i = 0; i < m_rewards.Length; i++)
				{
					if (CustomizationManager.IsPartUnlocked(m_rewards[i].PartReward))
					{
						int salvageAmount = int.Parse(salvageConfig[m_rewards[i].PartReward.m_partTier.ToString()]);
						m_rewards[i] = new LootWheelRewards.LootWheelReward(salvageAmount, m_rewards[i].SingleValue, LootWheelRewards.RewardType.Scrap);
					}
				}
			}

			private void CreatePowerupIcon(LootCrateRewards.Powerup powerup)
			{
				if (m_collectableIcon == null)
				{
					return;
				}
				Sprite sprite = m_collectableIcon.GetComponent<Sprite>();
				if (sprite == null)
				{
					return;
				}
				string spriteId = string.Empty;
				switch (m_rewards[0].PowerupReward)
				{
					case LootCrateRewards.Powerup.Magnet:
						spriteId = WPFMonoBehaviour.gameData.m_superMagnetIcon.GetComponent<Sprite>().Id;
						break;
					case LootCrateRewards.Powerup.Superglue:
						spriteId = WPFMonoBehaviour.gameData.m_superGlueIcon.GetComponent<Sprite>().Id;
						break;
					case LootCrateRewards.Powerup.Turbo:
						spriteId = WPFMonoBehaviour.gameData.m_turboChargeIcon.GetComponent<Sprite>().Id;
						break;
					case LootCrateRewards.Powerup.Supermechanic:
						spriteId = WPFMonoBehaviour.gameData.m_superMechanicIcon.GetComponent<Sprite>().Id;
						break;
					case LootCrateRewards.Powerup.NightVision:
						spriteId = WPFMonoBehaviour.gameData.m_nightVisionIcon.GetComponent<Sprite>().Id;
						break;
				}
				if (!string.IsNullOrEmpty(spriteId))
				{
					RuntimeSpriteDatabase spriteDatabase = Singleton<RuntimeSpriteDatabase>.Instance;
					sprite.SelectSprite(spriteDatabase.Find(spriteId), true);
				}
			}

			[SerializeField]
			private float m_rotationBegin;

			[HideInInspector]
			[SerializeField]
			private float m_rotationEnd;

			[SerializeField]
			private WheelSlotType m_slotType;

			[SerializeField]
			private TextMeshPro m_countIndicator;

			[SerializeField]
			private GameObject m_collectedIndicator;

			[SerializeField]
			private GameObject m_collectableIcon;

			private LootWheelRewards.LootWheelReward[] m_rewards;

			private float[] m_probabilities;

			private int m_rewardIndex;
		}
	}
}
