using System;
using System.Collections.Generic;
using System.Text;
using RiseAndSwine.Core;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public static class LootCrateRewards
	{
		static LootCrateRewards()
		{
			SecureJsonManager secureJsonManager = LootCrateRewards.s_secureJson;
			secureJsonManager.Initialize(new Action<object>(LootCrateRewards.Initialize));
		}

		public static bool Initialized
		{
			get
			{
				return LootCrateRewards.s_initialized;
			}
		}

		private static Dictionary<LootCrateType, List<Slot>> Slots
		{
			get
			{
				if (LootCrateRewards.s_slots == null)
				{
					LootCrateRewards.s_slots = new Dictionary<LootCrateType, List<Slot>>();
					int crateTypeCount = Enum.GetNames(typeof(LootCrateType)).Length - 1;
					for (int i = 0; i < crateTypeCount; i++)
					{
						LootCrateType key = (LootCrateType)i;
						LootCrateRewards.s_slots.Add(key, new List<Slot>());
					}
				}
				return LootCrateRewards.s_slots;
			}
			set
			{
				LootCrateRewards.s_slots = value;
			}
		}

		private static void Initialize(object rawData)
		{
			Dictionary<string, object> rootData = JsonValue.ToDictionary(rawData);
			List<object> slotEntries = GetValue(rootData, "data") as List<object>;
			int crateTypeCount = Enum.GetNames(typeof(LootCrateType)).Length - 1;
			foreach (object slotEntry in slotEntries)
			{
				Dictionary<string, object> slotData = (Dictionary<string, object>)slotEntry;
				Slot slot = new Slot(slotData);
				for (int i = 0; i < crateTypeCount; i++)
				{
					LootCrateType crateType = (LootCrateType)i;
					if (slot.ForLootCrate(crateType))
					{
						LootCrateRewards.Slots[crateType].Add(slot);
					}
				}
			}
			LootCrateRewards.s_initialized = true;
		}

		private static object GetValue(Dictionary<string, object> data, string key)
		{
			object storedValue;
			return data.TryGetValue(key, out storedValue) ? storedValue : null;
		}

		public static SlotRewards[] GetRandomRewards(LootCrateType type)
		{
			if (type == LootCrateType.None)
			{
				return null;
			}
			SlotRewards[] rewards = new SlotRewards[LootCrateRewards.Slots[type].Count];
			for (int i = 0; i < LootCrateRewards.Slots[type].Count; i++)
			{
				rewards[i] = LootCrateRewards.Slots[type][i].GetRewards();
			}
			return rewards;
		}

		public static List<RiseAndSwine.Core.Tuple<Reward, BasePart.PartTier>> MinimumRewards(LootCrateType type)
		{
			List<RiseAndSwine.Core.Tuple<Reward, BasePart.PartTier>> minimumRewards = new List<RiseAndSwine.Core.Tuple<Reward, BasePart.PartTier>>();
			if (!LootCrateRewards.s_initialized)
			{
				return minimumRewards;
			}
			List<Slot> crateSlots = LootCrateRewards.s_slots[type];
			for (int i = 0; i < crateSlots.Count; i++)
			{
				minimumRewards.Add(crateSlots[i].MinimumReward());
			}
			minimumRewards.Sort(new RewardSorter<RiseAndSwine.Core.Tuple<Reward, BasePart.PartTier>>());
			return minimumRewards;
		}

		private static bool s_initialized;

		private static Dictionary<LootCrateType, List<Slot>> s_slots;

		private static SecureJsonManager s_secureJson = new SecureJsonManager("lootcraterewards");

		public enum Powerup
		{
			None,
			Magnet,
			Superglue,
			Turbo,
			Supermechanic,
			NightVision
		}

		public enum Reward
		{
			None,
			Part,
			Powerup,
			Dessert,
			Scrap,
			Coin
		}

		private class RewardSorter<T> : IComparer<T> where T : RiseAndSwine.Core.Tuple<Reward, BasePart.PartTier>
		{
			public int Compare(T x, T y)
			{
				if (x.Item1 == LootCrateRewards.Reward.Part && y.Item1 != LootCrateRewards.Reward.Part)
				{
					return -1;
				}
				if (y.Item1 == LootCrateRewards.Reward.Part && x.Item1 != LootCrateRewards.Reward.Part)
				{
					return 1;
				}
				if (x.Item1 == y.Item1 && x.Item1 == LootCrateRewards.Reward.Part)
				{
					return y.Item2 - x.Item2;
				}
				return 0;
			}
		}

		public struct SlotRewards
		{
			public SlotRewards(Reward type, int value)
			{
				this.type = type;
				this.value = value;
			}

			public Reward Type
			{
				get
				{
					return type;
				}
			}

			public BasePart.PartTier PartTier
			{
				get
				{
					return (BasePart.PartTier)((type != LootCrateRewards.Reward.Part) ? 0 : value);
				}
			}

			public Powerup Powerup
			{
				get
				{
					return (Powerup)((type != LootCrateRewards.Reward.Powerup) ? 0 : value);
				}
			}

			public int Desserts
			{
				get
				{
					return (type != LootCrateRewards.Reward.Dessert) ? 0 : value;
				}
			}

			public int Scrap
			{
				get
				{
					return (type != LootCrateRewards.Reward.Scrap) ? 0 : value;
				}
			}

			public int Coins
			{
				get
				{
					return (type != LootCrateRewards.Reward.Coin) ? 0 : value;
				}
			}

			public bool GoldenCupcake
			{
				get
				{
					return type == LootCrateRewards.Reward.Dessert && value == 0;
				}
			}

			public override string ToString()
			{
				StringBuilder stringBuilder = new StringBuilder();
				stringBuilder.Append("Reward type: ");
				stringBuilder.Append(type);
				stringBuilder.Append("\n");
				switch (type)
				{
					case LootCrateRewards.Reward.Part:
						stringBuilder.Append("Part tier: ");
						stringBuilder.Append(PartTier);
						break;
					case LootCrateRewards.Reward.Powerup:
						stringBuilder.Append("Powerup type: ");
						stringBuilder.Append(Powerup);
						break;
					case LootCrateRewards.Reward.Dessert:
						stringBuilder.Append("Dessert count: ");
						stringBuilder.Append(Desserts);
						break;
					case LootCrateRewards.Reward.Scrap:
						stringBuilder.Append("Scrap count: ");
						stringBuilder.Append(Scrap);
						break;
					case LootCrateRewards.Reward.Coin:
						stringBuilder.Append("Coin amount: ");
						stringBuilder.Append(Coins);
						break;
				}
				return stringBuilder.ToString();
			}

			private Reward type;

			private int value;
		}

		private class Slot
		{
			public Slot(Dictionary<string, object> data)
			{
				chances = new List<RiseAndSwine.Core.Tuple<Reward, int>>();
				noDessertChances = new List<RiseAndSwine.Core.Tuple<Reward, int>>();
				int partChance = Convert.ToInt32(LootCrateRewards.GetValue(data, "PartChance"));
				int powerupChance = Convert.ToInt32(LootCrateRewards.GetValue(data, "PowerupChance"));
				int dessertChance = Convert.ToInt32(LootCrateRewards.GetValue(data, "DessertChance"));
				int scrapChance = Convert.ToInt32(LootCrateRewards.GetValue(data, "ScrapChance"));
				int coinChance = Convert.ToInt32(LootCrateRewards.GetValue(data, "CoinChance"));
				int goldenCupcakeChance = Convert.ToInt32(LootCrateRewards.GetValue(data, "GoldenCupCakeChance"));
				m_scrapVariation = Convert.ToInt32(LootCrateRewards.GetValue(data, "ScrapVariation"));
				m_lootBoxMask = Convert.ToInt32(LootCrateRewards.GetValue(data, "LootBoxMask"));
				if (partChance > 0)
				{
					partChances = FromDictionary<BasePart.PartTier, int>(LootCrateRewards.GetValue(data, "PartChances") as Dictionary<string, object>);
					chances.Add(new RiseAndSwine.Core.Tuple<Reward, int>(LootCrateRewards.Reward.Part, partChance));
					noDessertChances.Add(new RiseAndSwine.Core.Tuple<Reward, int>(LootCrateRewards.Reward.Part, partChance));
				}
				if (powerupChance > 0)
				{
					powerupChances = FromDictionary<Powerup, int>(LootCrateRewards.GetValue(data, "PowerupChances") as Dictionary<string, object>);
					int powerupThreshold = (chances.Count <= 0) ? 0 : chances[chances.Count - 1].Item2;
					chances.Add(new RiseAndSwine.Core.Tuple<Reward, int>(LootCrateRewards.Reward.Powerup, powerupChance + powerupThreshold));
					noDessertChances.Add(new RiseAndSwine.Core.Tuple<Reward, int>(LootCrateRewards.Reward.Powerup, powerupChance + powerupThreshold));
				}
				if (dessertChance > 0)
				{
					dessertChances = FromDictionary<int, int>(LootCrateRewards.GetValue(data, "DessertChances") as Dictionary<string, object>);
					int dessertThreshold = (chances.Count <= 0) ? 0 : chances[chances.Count - 1].Item2;
					chances.Add(new RiseAndSwine.Core.Tuple<Reward, int>(LootCrateRewards.Reward.Dessert, dessertChance + dessertThreshold));
				}
				if (scrapChance > 0)
				{
					scrapChances = FromDictionary<int, int>(LootCrateRewards.GetValue(data, "ScrapChances") as Dictionary<string, object>);
					int scrapThreshold = (chances.Count <= 0) ? 0 : chances[chances.Count - 1].Item2;
					chances.Add(new RiseAndSwine.Core.Tuple<Reward, int>(LootCrateRewards.Reward.Scrap, scrapChance + scrapThreshold));
					scrapThreshold = ((noDessertChances.Count <= 0) ? 0 : noDessertChances[noDessertChances.Count - 1].Item2);
					noDessertChances.Add(new RiseAndSwine.Core.Tuple<Reward, int>(LootCrateRewards.Reward.Scrap, scrapChance + scrapThreshold));
				}
				if (coinChance > 0)
				{
					coinChances = FromDictionary<int, int>(LootCrateRewards.GetValue(data, "CoinChances") as Dictionary<string, object>);
					int coinThreshold = (chances.Count <= 0) ? 0 : chances[chances.Count - 1].Item2;
					chances.Add(new RiseAndSwine.Core.Tuple<Reward, int>(LootCrateRewards.Reward.Coin, coinChance + coinThreshold));
					coinThreshold = ((noDessertChances.Count <= 0) ? 0 : noDessertChances[noDessertChances.Count - 1].Item2);
					noDessertChances.Add(new RiseAndSwine.Core.Tuple<Reward, int>(LootCrateRewards.Reward.Coin, coinChance + coinThreshold));
				}
				if (goldenCupcakeChance > 0)
				{
					if (dessertChances == null)
					{
						dessertChances = new List<RiseAndSwine.Core.Tuple<int, int>>();
					}
					int goldenCupcakeThreshold = (dessertChances.Count <= 0) ? 0 : dessertChances[dessertChances.Count - 1].Item2;
					dessertChances.Add(new RiseAndSwine.Core.Tuple<int, int>(0, goldenCupcakeChance + goldenCupcakeThreshold));
				}
			}

			private List<RiseAndSwine.Core.Tuple<Reward, int>> CurrentChances
			{
				get
				{
					if (Application.isPlaying)
					{
						return (!GameProgress.GetBool(ProgressKeys.ChiefPigExploded, false, GameProgress.Location.Local, null)) ? noDessertChances : chances;
					}
					return chances;
				}
			}

			private int ChanceMax
			{
				get
				{
					return MaxChance(LootCrateRewards.Reward.Part) + MaxChance(LootCrateRewards.Reward.Powerup) + MaxChance(LootCrateRewards.Reward.Scrap) + MaxChance(LootCrateRewards.Reward.Coin) + MaxChance(LootCrateRewards.Reward.Dessert);
				}
			}

			private List<RiseAndSwine.Core.Tuple<T1, T2>> FromDictionary<T1, T2>(Dictionary<string, object> data)
			{
				List<RiseAndSwine.Core.Tuple<T1, T2>> converted = new List<RiseAndSwine.Core.Tuple<T1, T2>>();
				int chanceTotal = 0;
				foreach (KeyValuePair<string, object> pair in data)
				{
					int chance = (int)Convert.ChangeType(pair.Value, typeof(int));
					if (chance > 0)
					{
						string keyText = pair.Key;
						T1 convertedKey;
						if (typeof(T1).IsEnum)
						{
							convertedKey = (T1)((object)Enum.Parse(typeof(T1), keyText));
						}
						else
						{
							convertedKey = (T1)((object)Convert.ChangeType(int.Parse(keyText), typeof(T1)));
						}
						converted.Add(new RiseAndSwine.Core.Tuple<T1, T2>(convertedKey, (T2)((object)Convert.ChangeType(chance + chanceTotal, typeof(T2)))));
						chanceTotal += chance;
					}
				}
				return converted;
			}

			public SlotRewards GetRewards()
			{
				List<RiseAndSwine.Core.Tuple<Reward, int>> currentChances = CurrentChances;
				Reward rewardType = LootCrateRewards.Reward.None;
				int rewardValue = 0;
				int roll = UnityEngine.Random.Range(0, currentChances[currentChances.Count - 1].Item2);
				for (int i = 0; i < currentChances.Count; i++)
				{
					if (roll < currentChances[i].Item2)
					{
						rewardType = currentChances[i].Item1;
						break;
					}
				}
				switch (rewardType)
				{
					case LootCrateRewards.Reward.Part:
						roll = UnityEngine.Random.Range(0, partChances[partChances.Count - 1].Item2);
						rewardValue = (int)partChances[GetRewardIndex(partChances, roll)].Item1;
						break;
					case LootCrateRewards.Reward.Powerup:
						roll = UnityEngine.Random.Range(0, powerupChances[powerupChances.Count - 1].Item2);
						rewardValue = (int)powerupChances[GetRewardIndex(powerupChances, roll)].Item1;
						break;
					case LootCrateRewards.Reward.Dessert:
						roll = UnityEngine.Random.Range(0, dessertChances[dessertChances.Count - 1].Item2);
						rewardValue = dessertChances[GetRewardIndex(dessertChances, roll)].Item1;
						break;
					case LootCrateRewards.Reward.Scrap:
						{
							const float percentScale = 100f;
							roll = UnityEngine.Random.Range(0, scrapChances[scrapChances.Count - 1].Item2);
							rewardValue = scrapChances[GetRewardIndex(scrapChances, roll)].Item1;
							float variationPercent = (float)UnityEngine.Random.Range(-m_scrapVariation, m_scrapVariation);
							// The shipped IL2CPP game rounds every step to float: 75 scrap at +6 %
							// is 75 * 1.0599999f = 79.49999f, so 79. Mono, the Editor's runtime,
							// keeps float steps in double: 75 * 1.06 = 79.5, which rounds to even, 80.
							// Each cast (conv.r4) makes Mono round that step to float as IL2CPP does;
							// on IL2CPP and CoreCLR the value is already a float, so they change nothing.
							rewardValue = Mathf.RoundToInt((float)((float)rewardValue * (float)(1f + (float)(variationPercent / percentScale))));
							break;
						}
					case LootCrateRewards.Reward.Coin:
						roll = UnityEngine.Random.Range(0, coinChances[coinChances.Count - 1].Item2);
						rewardValue = coinChances[GetRewardIndex(coinChances, roll)].Item1;
						break;
				}
				return new SlotRewards(rewardType, rewardValue);
			}

			public RiseAndSwine.Core.Tuple<Reward, BasePart.PartTier> MinimumReward()
			{
				if (MaxChance(LootCrateRewards.Reward.Part) == ChanceMax)
				{
					if (PartChance(BasePart.PartTier.Common) > 0)
					{
						return new RiseAndSwine.Core.Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Part, BasePart.PartTier.Common);
					}
					if (PartChance(BasePart.PartTier.Rare) > 0)
					{
						return new RiseAndSwine.Core.Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Part, BasePart.PartTier.Rare);
					}
					return new RiseAndSwine.Core.Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Part, BasePart.PartTier.Epic);
				}
				else
				{
					if (MaxChance(LootCrateRewards.Reward.Dessert) > 0)
					{
						return new RiseAndSwine.Core.Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Dessert, BasePart.PartTier.Regular);
					}
					if (MaxChance(LootCrateRewards.Reward.Scrap) > 0)
					{
						return new RiseAndSwine.Core.Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Scrap, BasePart.PartTier.Regular);
					}
					if (MaxChance(LootCrateRewards.Reward.Powerup) > 0)
					{
						return new RiseAndSwine.Core.Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Powerup, BasePart.PartTier.Regular);
					}
					if (MaxChance(LootCrateRewards.Reward.Coin) > 0)
					{
						return new RiseAndSwine.Core.Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Coin, BasePart.PartTier.Regular);
					}
					return null;
				}
			}

			private int MaxChance(Reward type)
			{
				switch (type)
				{
					case LootCrateRewards.Reward.Part:
						return (partChances == null) ? 0 : partChances[partChances.Count - 1].Item2;
					case LootCrateRewards.Reward.Powerup:
						return (powerupChances == null) ? 0 : powerupChances[powerupChances.Count - 1].Item2;
					case LootCrateRewards.Reward.Dessert:
						return (dessertChances == null) ? 0 : dessertChances[dessertChances.Count - 1].Item2;
					case LootCrateRewards.Reward.Scrap:
						return (scrapChances == null) ? 0 : scrapChances[scrapChances.Count - 1].Item2;
					case LootCrateRewards.Reward.Coin:
						return (coinChances == null) ? 0 : coinChances[coinChances.Count - 1].Item2;
				}
				return 0;
			}

			private int PartChance(BasePart.PartTier tier)
			{
				int chance = 0;
				for (int i = 0; i < partChances.Count; i++)
				{
					if (partChances[i].Item1 == tier)
					{
						chance = partChances[i].Item2;
						break;
					}
				}
				return chance;
			}

			private int GetRewardIndex<T1, T2>(List<RiseAndSwine.Core.Tuple<T1, T2>> list, int value)
			{
				for (int i = 0; i < list.Count; i++)
				{
					int upperBound = Convert.ToInt32(list[i].Item2);
					if (value < upperBound)
					{
						return i;
					}
				}
				return 0;
			}

			public bool ForLootCrate(LootCrateType type)
			{
				int crateBit = 1 << (int)type;
				return (crateBit & m_lootBoxMask) == crateBit;
			}

			private List<RiseAndSwine.Core.Tuple<BasePart.PartTier, int>> partChances;

			private List<RiseAndSwine.Core.Tuple<Powerup, int>> powerupChances;

			private List<RiseAndSwine.Core.Tuple<int, int>> dessertChances;

			private List<RiseAndSwine.Core.Tuple<int, int>> scrapChances;

			private List<RiseAndSwine.Core.Tuple<int, int>> coinChances;

			private List<RiseAndSwine.Core.Tuple<Reward, int>> chances;

			private List<RiseAndSwine.Core.Tuple<Reward, int>> noDessertChances;

			private int m_scrapVariation;

			private int m_lootBoxMask;
		}
	}
}
