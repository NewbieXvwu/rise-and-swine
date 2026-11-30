using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public static class LootCrateRewards
{
	static LootCrateRewards()
	{
		SecureJsonManager secureJsonManager = LootCrateRewards.secureJson;
		secureJsonManager.Initialize(new Action<string>(LootCrateRewards.Initialize));
	}

	public static bool Initialized
	{
		get
		{
			return LootCrateRewards.initialized;
		}
	}

	private static Dictionary<LootCrateType, List<Slot>> Slots
	{
		get
		{
			if (LootCrateRewards.slots == null)
			{
				LootCrateRewards.slots = new Dictionary<LootCrateType, List<Slot>>();
				int num = Enum.GetNames(typeof(LootCrateType)).Length - 1;
				for (int i = 0; i < num; i++)
				{
					LootCrateType key = (LootCrateType)i;
					LootCrateRewards.slots.Add(key, new List<Slot>());
				}
			}
			return LootCrateRewards.slots;
		}
		set
		{
			LootCrateRewards.slots = value;
		}
	}

	private static void Initialize(string rawData)
	{
		Dictionary<string, object> data = JsonValue.DecodeObject(rawData);
		List<object> slotList = GetValue(data, "data") as List<object>;
		int num = Enum.GetNames(typeof(LootCrateType)).Length - 1;
		foreach (object obj in slotList)
		{
			Dictionary<string, object> slotData = (Dictionary<string, object>)obj;
			Slot slot = new Slot(slotData);
			for (int i = 0; i < num; i++)
			{
				LootCrateType lootCrateType = (LootCrateType)i;
				if (slot.ForLootCrate(lootCrateType))
				{
					LootCrateRewards.Slots[lootCrateType].Add(slot);
				}
			}
		}
		LootCrateRewards.initialized = true;
	}

	private static object GetValue(Dictionary<string, object> data, string key)
	{
		object value;
		return data.TryGetValue(key, out value) ? value : null;
	}

	public static SlotRewards[] GetRandomRewards(LootCrateType type)
	{
		if (type == LootCrateType.None)
		{
			return null;
		}
		SlotRewards[] array = new SlotRewards[LootCrateRewards.Slots[type].Count];
		for (int i = 0; i < LootCrateRewards.Slots[type].Count; i++)
		{
			array[i] = LootCrateRewards.Slots[type][i].GetRewards();
		}
		return array;
	}

	public static List<Tuple<Reward, BasePart.PartTier>> MinimumRewards(LootCrateType type)
	{
		List<Tuple<Reward, BasePart.PartTier>> list = new List<Tuple<Reward, BasePart.PartTier>>();
		if (!LootCrateRewards.initialized)
		{
			return list;
		}
		List<Slot> list2 = LootCrateRewards.slots[type];
		for (int i = 0; i < list2.Count; i++)
		{
			list.Add(list2[i].MinimumReward());
		}
		list.Sort(new RewardSorter<Tuple<Reward, BasePart.PartTier>>());
		return list;
	}

	private static bool initialized;

	private static Dictionary<LootCrateType, List<Slot>> slots;

	private static SecureJsonManager secureJson = new SecureJsonManager("lootcraterewards");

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

	private class RewardSorter<T> : IComparer<T> where T : Tuple<Reward, BasePart.PartTier>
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
			chances = new List<Tuple<Reward, int>>();
			noDessertChances = new List<Tuple<Reward, int>>();
			int num = Convert.ToInt32(LootCrateRewards.GetValue(data, "PartChance"));
			int num2 = Convert.ToInt32(LootCrateRewards.GetValue(data, "PowerupChance"));
			int num3 = Convert.ToInt32(LootCrateRewards.GetValue(data, "DessertChance"));
			int num4 = Convert.ToInt32(LootCrateRewards.GetValue(data, "ScrapChance"));
			int num5 = Convert.ToInt32(LootCrateRewards.GetValue(data, "CoinChance"));
			int num6 = Convert.ToInt32(LootCrateRewards.GetValue(data, "GoldenCupCakeChance"));
			scrapVariation = Convert.ToInt32(LootCrateRewards.GetValue(data, "ScrapVariation"));
			lootBoxMask = Convert.ToInt32(LootCrateRewards.GetValue(data, "LootBoxMask"));
			if (num > 0)
			{
				partChances = FromDictionary<BasePart.PartTier, int>(LootCrateRewards.GetValue(data, "PartChances") as Dictionary<string, object>);
				chances.Add(new Tuple<Reward, int>(LootCrateRewards.Reward.Part, num));
				noDessertChances.Add(new Tuple<Reward, int>(LootCrateRewards.Reward.Part, num));
			}
			if (num2 > 0)
			{
				powerupChances = FromDictionary<Powerup, int>(LootCrateRewards.GetValue(data, "PowerupChances") as Dictionary<string, object>);
				int num7 = (chances.Count <= 0) ? 0 : chances[chances.Count - 1].Item2;
				chances.Add(new Tuple<Reward, int>(LootCrateRewards.Reward.Powerup, num2 + num7));
				noDessertChances.Add(new Tuple<Reward, int>(LootCrateRewards.Reward.Powerup, num2 + num7));
			}
			if (num3 > 0)
			{
				dessertChances = FromDictionary<int, int>(LootCrateRewards.GetValue(data, "DessertChances") as Dictionary<string, object>);
				int num8 = (chances.Count <= 0) ? 0 : chances[chances.Count - 1].Item2;
				chances.Add(new Tuple<Reward, int>(LootCrateRewards.Reward.Dessert, num3 + num8));
			}
			if (num4 > 0)
			{
				scrapChances = FromDictionary<int, int>(LootCrateRewards.GetValue(data, "ScrapChances") as Dictionary<string, object>);
				int num9 = (chances.Count <= 0) ? 0 : chances[chances.Count - 1].Item2;
				chances.Add(new Tuple<Reward, int>(LootCrateRewards.Reward.Scrap, num4 + num9));
				num9 = ((noDessertChances.Count <= 0) ? 0 : noDessertChances[noDessertChances.Count - 1].Item2);
				noDessertChances.Add(new Tuple<Reward, int>(LootCrateRewards.Reward.Scrap, num4 + num9));
			}
			if (num5 > 0)
			{
				coinChances = FromDictionary<int, int>(LootCrateRewards.GetValue(data, "CoinChances") as Dictionary<string, object>);
				int num10 = (chances.Count <= 0) ? 0 : chances[chances.Count - 1].Item2;
				chances.Add(new Tuple<Reward, int>(LootCrateRewards.Reward.Coin, num5 + num10));
				num10 = ((noDessertChances.Count <= 0) ? 0 : noDessertChances[noDessertChances.Count - 1].Item2);
				noDessertChances.Add(new Tuple<Reward, int>(LootCrateRewards.Reward.Coin, num5 + num10));
			}
			if (num6 > 0)
			{
				if (dessertChances == null)
				{
					dessertChances = new List<Tuple<int, int>>();
				}
				int num11 = (dessertChances.Count <= 0) ? 0 : dessertChances[dessertChances.Count - 1].Item2;
				dessertChances.Add(new Tuple<int, int>(0, num6 + num11));
			}
		}

		private List<Tuple<Reward, int>> CurrentChances
		{
			get
			{
				if (Application.isPlaying)
				{
					return (!GameProgress.GetBool("ChiefPigExploded", false, GameProgress.Location.Local, null)) ? noDessertChances : chances;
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

		private List<Tuple<T1, T2>> FromDictionary<T1, T2>(Dictionary<string, object> data)
		{
			List<Tuple<T1, T2>> list = new List<Tuple<T1, T2>>();
			int num = 0;
			foreach (KeyValuePair<string, object> pair in data)
			{
				int num2 = (int)Convert.ChangeType(pair.Value, typeof(int));
				if (num2 > 0)
				{
					string text = pair.Key;
					T1 item;
					if (typeof(T1).IsEnum)
					{
						item = (T1)((object)Enum.Parse(typeof(T1), text));
					}
					else
					{
						item = (T1)((object)Convert.ChangeType(int.Parse(text), typeof(T1)));
					}
					list.Add(new Tuple<T1, T2>(item, (T2)((object)Convert.ChangeType(num2 + num, typeof(T2)))));
					num += num2;
				}
			}
			return list;
		}

		public SlotRewards GetRewards()
		{
			List<Tuple<Reward, int>> currentChances = CurrentChances;
			Reward type = LootCrateRewards.Reward.None;
			int num = 0;
			int num2 = UnityEngine.Random.Range(0, currentChances[currentChances.Count - 1].Item2);
			for (int i = 0; i < currentChances.Count; i++)
			{
				if (num2 < currentChances[i].Item2)
				{
					type = currentChances[i].Item1;
					break;
				}
			}
			switch (type)
			{
				case LootCrateRewards.Reward.Part:
					num2 = UnityEngine.Random.Range(0, partChances[partChances.Count - 1].Item2);
					num = (int)partChances[GetRewardIndex(partChances, num2)].Item1;
					break;
				case LootCrateRewards.Reward.Powerup:
					num2 = UnityEngine.Random.Range(0, powerupChances[powerupChances.Count - 1].Item2);
					num = (int)powerupChances[GetRewardIndex(powerupChances, num2)].Item1;
					break;
				case LootCrateRewards.Reward.Dessert:
					num2 = UnityEngine.Random.Range(0, dessertChances[dessertChances.Count - 1].Item2);
					num = dessertChances[GetRewardIndex(dessertChances, num2)].Item1;
					break;
				case LootCrateRewards.Reward.Scrap:
					{
						num2 = UnityEngine.Random.Range(0, scrapChances[scrapChances.Count - 1].Item2);
						num = scrapChances[GetRewardIndex(scrapChances, num2)].Item1;
						float num3 = (float)UnityEngine.Random.Range(-scrapVariation, scrapVariation);
						num = Mathf.RoundToInt((float)num * (1f + num3 / 100f));
						break;
					}
				case LootCrateRewards.Reward.Coin:
					num2 = UnityEngine.Random.Range(0, coinChances[coinChances.Count - 1].Item2);
					num = coinChances[GetRewardIndex(coinChances, num2)].Item1;
					break;
			}
			return new SlotRewards(type, num);
		}

		public Tuple<Reward, BasePart.PartTier> MinimumReward()
		{
			if (MaxChance(LootCrateRewards.Reward.Part) == ChanceMax)
			{
				if (PartChance(BasePart.PartTier.Common) > 0)
				{
					return new Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Part, BasePart.PartTier.Common);
				}
				if (PartChance(BasePart.PartTier.Rare) > 0)
				{
					return new Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Part, BasePart.PartTier.Rare);
				}
				return new Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Part, BasePart.PartTier.Epic);
			}
			else
			{
				if (MaxChance(LootCrateRewards.Reward.Dessert) > 0)
				{
					return new Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Dessert, BasePart.PartTier.Regular);
				}
				if (MaxChance(LootCrateRewards.Reward.Scrap) > 0)
				{
					return new Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Scrap, BasePart.PartTier.Regular);
				}
				if (MaxChance(LootCrateRewards.Reward.Powerup) > 0)
				{
					return new Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Powerup, BasePart.PartTier.Regular);
				}
				if (MaxChance(LootCrateRewards.Reward.Coin) > 0)
				{
					return new Tuple<Reward, BasePart.PartTier>(LootCrateRewards.Reward.Coin, BasePart.PartTier.Regular);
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
			int result = 0;
			for (int i = 0; i < partChances.Count; i++)
			{
				if (partChances[i].Item1 == tier)
				{
					result = partChances[i].Item2;
					break;
				}
			}
			return result;
		}

		private int GetRewardIndex<T1, T2>(List<Tuple<T1, T2>> list, int value)
		{
			for (int i = 0; i < list.Count; i++)
			{
				int num = Convert.ToInt32(list[i].Item2);
				if (value < num)
				{
					return i;
				}
			}
			return 0;
		}

		public bool ForLootCrate(LootCrateType type)
		{
			int num = 1 << (int)type;
			return (num & lootBoxMask) == num;
		}

		private const string PART_CHANCES = "PartChances";

		private const string POWERUP_CHANCES = "PowerupChances";

		private const string DESSERT_CHANCES = "DessertChances";

		private const string SCRAP_VARIATION = "ScrapVariation";

		private const string SCRAP_CHANCES = "ScrapChances";

		private const string COIN_CHANCES = "CoinChances";

		private const string PART_CHANCE = "PartChance";

		private const string POWERUP_CHANCE = "PowerupChance";

		private const string DESSERT_CHANCE = "DessertChance";

		private const string SCRAP_CHANCE = "ScrapChance";

		private const string COIN_CHANCE = "CoinChance";

		private const string LOOT_BOX_MASK = "LootBoxMask";

		private const string GOLDEN_CUPCAKE_CHANCE = "GoldenCupCakeChance";

		private List<Tuple<BasePart.PartTier, int>> partChances;

		private List<Tuple<Powerup, int>> powerupChances;

		private List<Tuple<int, int>> dessertChances;

		private List<Tuple<int, int>> scrapChances;

		private List<Tuple<int, int>> coinChances;

		private List<Tuple<Reward, int>> chances;

		private List<Tuple<Reward, int>> noDessertChances;

		private int scrapVariation;

		private int lootBoxMask;
	}
}
