using System;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.Store;

namespace RiseAndSwine.Rewards
{
	public class LootWheelRewards
	{
		// GetRandomPowerup rolls one of four power-ups.
		private const int MagnetRoll = 0;

		private const int NightVisionRoll = 1;

		private const int SuperglueRoll = 2;

		private const int TurboRoll = 3;

		private const int PowerupRolls = 4;

		public LootWheelRewards()
		{
			if (Singleton<GameConfigurationManager>.Instance.HasData)
			{
				Initialize();
			}
			else
			{
				GameConfigurationManager configManager = Singleton<GameConfigurationManager>.Instance;
				configManager.OnHasData += new Action(Initialize);
			}
		}

		public bool Initialized
		{
			get
			{
				return m_initialized;
			}
		}

		public int TotalRewardValues
		{
			get
			{
				return m_totalValue;
			}
		}

		public float TotalRewardInverseValues
		{
			get
			{
				return m_totalInverseValue;
			}
		}

		public float RewardValueAvg
		{
			get
			{
				return m_rewardValueAvg;
			}
		}

		public float SpinPriceVariation
		{
			get
			{
				return m_spinPriceVariation;
			}
		}

		public float SpinPriceMultiplier
		{
			get
			{
				return m_spinPriceMultiplier;
			}
		}

		private void Initialize()
		{
			GameConfigurationManager configManager = Singleton<GameConfigurationManager>.Instance;
			configManager.OnHasData -= new Action(Initialize);
			m_amounts = Singleton<GameConfigurationManager>.Instance.GetConfig("loot_wheel_prize_amounts");
			m_values = Singleton<GameConfigurationManager>.Instance.GetConfig("loot_wheel_prize_values");
			m_totalValue = 0;
			for (int i = 0; i < m_values.Keys.Length; i++)
			{
				int prizeAmount = int.Parse(m_amounts[m_amounts.Keys[i]]);
				int prizeValue = int.Parse(m_values[m_values.Keys[i]]);
				m_totalValue += prizeAmount * prizeValue;
			}
			m_totalInverseValue = 0f;
			for (int j = 0; j < m_values.Keys.Length; j++)
			{
				int inversePrizeAmount = int.Parse(m_amounts[m_amounts.Keys[j]]);
				int inversePrizeValue = int.Parse(m_values[m_values.Keys[j]]);
				m_totalInverseValue += (float)m_totalValue / ((float)inversePrizeAmount * (float)inversePrizeValue);
			}
			m_rewardValueAvg = (float)m_totalValue / (float)m_values.Count;
			if (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				m_spinPriceMultiplier = 0f;
				m_spinPriceVariation = 0f;
			}
			else
			{
				ConfigData spinPriceConfig = Singleton<GameConfigurationManager>.Instance.GetConfig("loot_wheel_spin_price_params");
				m_spinPriceVariation = float.Parse(spinPriceConfig["variation_percentage"]);
				m_spinPriceMultiplier = float.Parse(spinPriceConfig["price_multiplier"]);
			}
			m_initialized = true;
			if (OnInitialized != null)
			{
				OnInitialized();
			}
		}

		public LootWheelReward GetReward(WheelReward slot)
		{
			switch (slot)
			{
				case LootWheelRewards.WheelReward.Dessert1:
					return new LootWheelReward("dessert_0", m_amounts, m_values, LootWheelRewards.RewardType.Dessert);
				case LootWheelRewards.WheelReward.Dessert2:
					return new LootWheelReward("dessert_1", m_amounts, m_values, LootWheelRewards.RewardType.Dessert);
				case LootWheelRewards.WheelReward.Dessert3:
					return new LootWheelReward("dessert_2", m_amounts, m_values, LootWheelRewards.RewardType.Dessert);
				case LootWheelRewards.WheelReward.Scrap1:
					return new LootWheelReward("scrap_0", m_amounts, m_values, LootWheelRewards.RewardType.Scrap);
				case LootWheelRewards.WheelReward.Scrap2:
					return new LootWheelReward("scrap_1", m_amounts, m_values, LootWheelRewards.RewardType.Scrap);
				case LootWheelRewards.WheelReward.Powerup:
					return new LootWheelReward("powerup", m_amounts, m_values, LootWheelRewards.RewardType.Powerup, GetRandomPowerup());
				case LootWheelRewards.WheelReward.CommonPart:
					return new LootWheelReward("common", m_amounts, m_values, LootWheelRewards.RewardType.Part, GetRandomPart(BasePart.PartTier.Common));
				case LootWheelRewards.WheelReward.RarePart:
					return new LootWheelReward("rare", m_amounts, m_values, LootWheelRewards.RewardType.Part, GetRandomPart(BasePart.PartTier.Rare));
				case LootWheelRewards.WheelReward.EpicPart:
					return new LootWheelReward("epic", m_amounts, m_values, LootWheelRewards.RewardType.Part, GetRandomPart(BasePart.PartTier.Epic));
				default:
					throw new ArgumentException("Not a valid argument!");
			}
		}

		private BasePart GetRandomPart(BasePart.PartTier tier)
		{
			BasePart randomCraftablePartFromTier = CustomizationManager.GetRandomCraftablePartFromTier(tier, true);
			if (randomCraftablePartFromTier == null)
			{
				randomCraftablePartFromTier = CustomizationManager.GetRandomCraftablePartFromTier(tier, false);
			}
			return randomCraftablePartFromTier;
		}

		private LootCrateRewards.Powerup GetRandomPowerup()
		{
			switch (UnityEngine.Random.Range(0, PowerupRolls))
			{
				case MagnetRoll:
					return LootCrateRewards.Powerup.Magnet;
				case NightVisionRoll:
					return LootCrateRewards.Powerup.NightVision;
				case SuperglueRoll:
					return LootCrateRewards.Powerup.Superglue;
				case TurboRoll:
					return LootCrateRewards.Powerup.Turbo;
				default:
					return LootCrateRewards.Powerup.None;
			}
		}

		private const string Common = "common";

		private const string Rare = "rare";

		private const string Epic = "epic";

		private bool m_initialized;

		private int m_totalValue;

		private float m_totalInverseValue;

		private float m_rewardValueAvg;

		private float m_spinPriceVariation;

		private float m_spinPriceMultiplier;

		private ConfigData m_amounts;

		private ConfigData m_values;

		public Action OnInitialized;

		public enum RewardType
		{
			None,
			Dessert,
			Scrap,
			Powerup,
			Part
		}

		public enum WheelReward
		{
			None,
			Dessert1,
			Dessert2,
			Dessert3,
			Scrap1,
			Scrap2,
			Powerup,
			CommonPart,
			RarePart,
			EpicPart
		}

		public struct LootWheelReward
		{
			public LootWheelReward(int amount, int value, RewardType type)
			{
				m_amount = amount;
				m_value = value;
				m_type = type;
				m_powerup = LootCrateRewards.Powerup.None;
				m_part = null;
			}

			public LootWheelReward(string key, ConfigData amounts, ConfigData values, RewardType type)
			{
				m_amount = int.Parse(amounts[key]);
				m_value = int.Parse(values[key]);
				m_type = type;
				m_powerup = LootCrateRewards.Powerup.None;
				m_part = null;
			}

			public LootWheelReward(string key, ConfigData amounts, ConfigData values, RewardType type, LootCrateRewards.Powerup powerup)
			{
				m_amount = int.Parse(amounts[key]);
				m_value = int.Parse(values[key]);
				m_type = type;
				m_powerup = powerup;
				m_part = null;
			}

			public LootWheelReward(string key, ConfigData amounts, ConfigData values, RewardType type, BasePart part)
			{
				m_amount = int.Parse(amounts[key]);
				m_value = int.Parse(values[key]);
				m_type = type;
				m_powerup = LootCrateRewards.Powerup.None;
				m_part = part;
			}

			public int Amount
			{
				get
				{
					return m_amount;
				}
			}

			public int SingleValue
			{
				get
				{
					return m_value;
				}
			}

			public int TotalValue
			{
				get
				{
					return m_amount * m_value;
				}
			}

			public RewardType Type
			{
				get
				{
					return m_type;
				}
			}

			public LootCrateRewards.Powerup PowerupReward
			{
				get
				{
					return m_powerup;
				}
			}

			public BasePart PartReward
			{
				get
				{
					return m_part;
				}
			}

			public static LootWheelReward Empty
			{
				get
				{
					return default(LootWheelReward);
				}
			}

			private int m_amount;

			private int m_value;

			private RewardType m_type;

			private LootCrateRewards.Powerup m_powerup;

			private BasePart m_part;
		}
	}
}
