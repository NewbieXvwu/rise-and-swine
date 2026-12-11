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
	public partial class LootWheel : WPFMonoBehaviour
	{
		// Serialized defaults for the wheel's spin and its tick sound.
		private const float DefaultInitialSpinTime = 0.75f;
		private const float DefaultDecelerationRate = 0.15f;
		private const float DefaultSpinVelocity = 30f;
		private const float DefaultTickSoundRate = 5f;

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
				return m_initialized;
			}
		}

		public bool Dirty
		{
			get
			{
				return m_currentSpin > 0;
			}
		}

		private void Awake()
		{
			m_initialized = false;
			m_subscribed = false;
			m_shakePlayback = GetComponentInParent<SpineCompactPlayback>();
			spinner = new LootWheelSpinner(wheelRigidbody, m_needleTransform, wheelSlots);
			rewards = new LootWheelRewards();
			m_epicStarAnimation = m_epicPartStarsRoot.gameObject.GetComponentInChildren<SpineCompactPlayback>(true);
			m_rareStarAnimation = m_rarePartStarsRoot.gameObject.GetComponentInChildren<SpineCompactPlayback>(true);
			m_commonStarAnimation = m_commonPartStarsRoot.gameObject.GetComponentInChildren<SpineCompactPlayback>(true);
		}

		private void OnDestroy()
		{
			if (m_epicStarAnimation != null && m_epicStarAnimation.State != null)
			{
				m_epicStarAnimation.State.Complete -= OnStarAnimationComplete;
			}
			if (m_rareStarAnimation != null && m_rareStarAnimation.State != null)
			{
				m_rareStarAnimation.State.Complete -= OnStarAnimationComplete;
			}
			if (m_commonStarAnimation != null && m_commonStarAnimation.State != null)
			{
				m_commonStarAnimation.State.Complete -= OnStarAnimationComplete;
			}
			if (rewards != null)
			{
				LootWheelRewards wheelRewards = rewards;
				wheelRewards.OnInitialized -= new Action(Initialize);
			}
		}

		public void ForceReInit()
		{
			m_initialized = false;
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
					if (m_commonPart != null)
					{
						Destroy(m_commonPart);
					}
					m_commonPart = InstantiateRewardImage(m_commonPartRoot, slotRewards[0]);
					if (m_rarePart != null)
					{
						Destroy(m_rarePart);
					}
					m_rarePart = InstantiateRewardImage(m_rarePartRoot, slotRewards[1]);
					if (m_epicPart != null)
					{
						Destroy(m_epicPart);
					}
					m_epicPart = InstantiateRewardImage(m_epicPartRoot, slotRewards[2]);
				}
			}
			if (!m_subscribed)
			{
				if (m_epicStarAnimation != null && m_epicStarAnimation.State != null)
				{
					m_epicStarAnimation.State.Complete += OnStarAnimationComplete;
				}
				if (m_rareStarAnimation != null && m_rareStarAnimation.State != null)
				{
					m_rareStarAnimation.State.Complete += OnStarAnimationComplete;
				}
				if (m_commonStarAnimation != null && m_commonStarAnimation.State != null)
				{
					m_commonStarAnimation.State.Complete += OnStarAnimationComplete;
				}
				m_subscribed = true;
			}
			SetStarsEnabled(BasePart.PartTier.Epic, false, null);
			SetStarsEnabled(BasePart.PartTier.Rare, false, null);
			SetStarsEnabled(BasePart.PartTier.Common, false, null);
			SetCheckMark(BasePart.PartTier.Epic, false);
			SetCheckMark(BasePart.PartTier.Rare, false);
			SetCheckMark(BasePart.PartTier.Common, false);
			m_currentSpin = 0;
			m_currentPrice = CalculateSpinPrice(m_currentSpin);
			SetPriceToButton(m_currentPrice);
			SetSpinText(m_currentSpin);
			m_popup.DoneButtonHidden = true;
			m_popup.SpinButtonEnabled = true;
			m_initialized = true;
		}

		public void Spin()
		{
			if (!m_initialized || spinner.IsSpinning)
			{
				return;
			}
			WheelSlot rewardSlot = GetRewardSlot(0);
			if (rewardSlot != null && GameProgress.UseSnoutCoins(m_currentPrice))
			{
				if (m_currentPrice > 0)
				{
					Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse);
				}
				SnoutButton.Instance.UpdateAmount(false);
				m_popup.SpinButtonEnabled = false;
				m_popup.DoneButtonEnabled = false;
				spinner.Spin(rewardSlot, m_initialSpinTime, m_spinVelocity, m_decelerationRate, m_tickSoundRate, delegate
				{
					OnSpinEnd(rewardSlot);
				});
				SendFlurryLootWheelSpinEvent(rewardSlot, m_currentPrice);
			}
			else
			{
				NotEnoughCoinsPopup.Show();
				m_popup.gameObject.SetActive(true);
			}
		}

		private void OnSpinEnd(WheelSlot reward)
		{
			m_currentSpin++;
			SpinCompleted?.Invoke(reward);
			GiveReward(reward);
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

		[FormerlySerializedAs("needleTransform")]
		[SerializeField]
		private Transform m_needleTransform;

		[SerializeField]
		private Rigidbody wheelRigidbody;

		[SerializeField]
		private WheelSlot[] wheelSlots;

		[FormerlySerializedAs("rewardRoutine")]
		[SerializeField]
		private LootWheelRewardingRoutine m_rewardRoutine;

		private SpineCompactPlayback m_shakePlayback;

		[FormerlySerializedAs("starAnimationName")]
		[SerializeField]
		private string m_starAnimationName;

		[FormerlySerializedAs("shakeAnimationName")]
		[SerializeField]
		private string m_shakeAnimationName;

		[FormerlySerializedAs("epicPartRoot")]
		[SerializeField]
		private Transform m_epicPartRoot;

		[FormerlySerializedAs("rarePartRoot")]
		[SerializeField]
		private Transform m_rarePartRoot;

		[FormerlySerializedAs("commonPartRoot")]
		[SerializeField]
		private Transform m_commonPartRoot;

		[FormerlySerializedAs("epicPartStarsRoot")]
		[SerializeField]
		private Transform m_epicPartStarsRoot;

		[FormerlySerializedAs("rarePartStarsRoot")]
		[SerializeField]
		private Transform m_rarePartStarsRoot;

		[FormerlySerializedAs("commonPartStarsRoot")]
		[SerializeField]
		private Transform m_commonPartStarsRoot;

		[FormerlySerializedAs("popup")]
		[SerializeField]
		private LootWheelPopup m_popup;

		[FormerlySerializedAs("spinText")]
		[SerializeField]
		private GameObject m_spinText;

		[FormerlySerializedAs("spinAgainText")]
		[SerializeField]
		private GameObject m_spinAgainText;

		[FormerlySerializedAs("scrapIconPrefab")]
		[SerializeField]
		private GameObject m_scrapIconPrefab;

		[FormerlySerializedAs("genericTextPrefab")]
		[SerializeField]
		private GameObject m_genericTextPrefab;

		[FormerlySerializedAs("initialSpinTime")]
		[SerializeField]
		private float m_initialSpinTime = DefaultInitialSpinTime;

		[FormerlySerializedAs("decelerationRate")]
		[SerializeField]
		private float m_decelerationRate = DefaultDecelerationRate;

		[FormerlySerializedAs("spinVelocity")]
		[SerializeField]
		private float m_spinVelocity = DefaultSpinVelocity;

		[FormerlySerializedAs("tickSoundRate")]
		[SerializeField]
		private float m_tickSoundRate = DefaultTickSoundRate;

		[FormerlySerializedAs("odysseySpinCount")]
		[SerializeField]
		private int m_odysseySpinCount;

		private LootWheelSpinner spinner;

		private LootWheelRewards rewards;

		private bool m_initialized;

		private bool m_subscribed;

		private GameObject m_epicPart;

		private GameObject m_rarePart;

		private GameObject m_commonPart;

		private int m_currentSpin;

		private int m_currentPrice;

		private Action m_onStarAnimationEnd;

		private SpineCompactPlayback m_epicStarAnimation;

		private SpineCompactPlayback m_rareStarAnimation;

		private SpineCompactPlayback m_commonStarAnimation;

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
