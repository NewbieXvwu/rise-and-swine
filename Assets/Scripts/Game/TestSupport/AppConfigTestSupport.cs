#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using RiseAndSwine.Core;
using RiseAndSwine.Rewards;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>The app config tests' entry points into the game code.</summary>
	// The EditMode tests cannot reference Assembly-CSharp, so all reads and
	// snapshots go through this editor-only helper. The committed fixtures are
	// snapshots captured from the old MiniJSON pipeline; these methods expose the
	// new pipeline for comparison.
	public static class AppConfigTestSupport
	{
		// A per-slot seed and a fixed sample count keep the generated reward
		// text stable from run to run.
		private const int SeedBase = 20261129;
		private const int RewardSamples = 200;

		private static readonly string[] SlotFields =
		{
			"chances",
			"noDessertChances",
			"partChances",
			"powerupChances",
			"dessertChances",
			"scrapChances",
			"coinChances"
		};

		public static string Snapshot(string section)
		{
			return Canonical(Section(section));
		}

		public static int WheelBits()
		{
			return WheelBits(Section("gameconfiguration"));
		}

		public static string CrateThresholds()
		{
			return CrateThresholds(Section("lootcraterewards"));
		}

		public static string[] CatalogIds()
		{
			return CatalogIds(Section("virtualcatalog"));
		}

		public static string SlotRewards()
		{
			return SlotRewards(Section("lootcraterewards"));
		}

		// The Mono-order model the app config and replay readers use, exposed for
		// the Mono-only comparison with new Hashtable(): the test assembly cannot
		// reference Assembly-CSharp. Values are the assignment index as a string,
		// so a duplicate assignment is visible in the result.
		public static string[] MonoOrder(string[] keys, bool twice)
		{
			IDictionary table = BuildMonoTable(keys);
			if (twice)
			{
				table = BuildMonoTable(table);
			}
			var pairs = new List<string>(table.Count * 2);
			foreach (DictionaryEntry entry in table)
			{
				pairs.Add((string)entry.Key);
				pairs.Add((string)entry.Value);
			}
			return pairs.ToArray();
		}

		private static IDictionary BuildMonoTable(string[] keys)
		{
			var table = new MonoOrderedTable();
			for (int i = 0; i < keys.Length; i++)
			{
				table.Set(keys[i], i.ToString(CultureInfo.InvariantCulture));
			}
			return table.ToOrderedDictionary();
		}

		private static IDictionary BuildMonoTable(IDictionary source)
		{
			var table = new MonoOrderedTable();
			foreach (DictionaryEntry entry in source)
			{
				table.Set((string)entry.Key, entry.Value);
			}
			return table.ToOrderedDictionary();
		}

		private static Dictionary<string, object> Section(string section)
		{
			AppConfigJson.TryReadSection(RawConfig(), section, out object value);
			return JsonValue.ToDictionary(value);
		}

		private static string RawConfig()
		{
			TextAsset asset = Resources.Load<TextAsset>("rawAppConfig");
			if (asset == null)
			{
				throw new InvalidOperationException("Resources/rawAppConfig.bytes is missing.");
			}
			return asset.text;
		}

		private static string Canonical(object value)
		{
			var text = new StringBuilder();
			AppendCanonical(text, value);
			return text.ToString();
		}

		private static void AppendCanonical(StringBuilder text, object value)
		{
			if (value == null)
			{
				text.Append("null;");
				return;
			}
			string literal = value as string;
			if (literal != null)
			{
				text.Append("string:").Append(JsonConvert.ToString(literal)).Append(';');
				return;
			}
			if (value is bool)
			{
				text.Append("bool:").Append((bool)value ? "true" : "false").Append(';');
				return;
			}
			if (value is double)
			{
				text.Append("double:")
					.Append(BitConverter.DoubleToInt64Bits((double)value).ToString("x16", CultureInfo.InvariantCulture))
					.Append(';');
				return;
			}
			IDictionary table = value as IDictionary;
			if (table != null)
			{
				text.Append("object{");
				foreach (DictionaryEntry entry in table)
				{
					text.Append(JsonConvert.ToString((string)entry.Key)).Append(':');
					AppendCanonical(text, entry.Value);
				}
				text.Append("};");
				return;
			}
			IList list = value as IList;
			if (list != null)
			{
				text.Append("array[");
				foreach (object item in list)
				{
					AppendCanonical(text, item);
				}
				text.Append("];");
				return;
			}
			text.Append(value.GetType().FullName).Append(':')
				.Append(Convert.ToString(value, CultureInfo.InvariantCulture)).Append(';');
		}

		private static int WheelBits(Dictionary<string, object> gameConfiguration)
		{
			var amounts = new ConfigData(
				"loot_wheel_prize_amounts",
				(Dictionary<string, object>)gameConfiguration["loot_wheel_prize_amounts"]);
			var values = new ConfigData(
				"loot_wheel_prize_values",
				(Dictionary<string, object>)gameConfiguration["loot_wheel_prize_values"]);
			int totalValue = 0;
			for (int i = 0; i < values.Keys.Length; i++)
			{
				int amount = int.Parse(amounts[amounts.Keys[i]]);
				int value = int.Parse(values[values.Keys[i]]);
				totalValue += amount * value;
			}
			float totalInverseValue = 0f;
			for (int j = 0; j < values.Keys.Length; j++)
			{
				int amount = int.Parse(amounts[amounts.Keys[j]]);
				int value = int.Parse(values[values.Keys[j]]);
				totalInverseValue += (float)totalValue / ((float)amount * (float)value);
			}
			return BitConverter.SingleToInt32Bits(totalInverseValue);
		}

		private static string CrateThresholds(Dictionary<string, object> lootCrateRewards)
		{
			var text = new StringBuilder();
			foreach (object slotData in (List<object>)lootCrateRewards["data"])
			{
				AppendSlotThresholds(text, CreateSlot((Dictionary<string, object>)slotData));
			}
			return text.ToString();
		}

		private static string[] CatalogIds(Dictionary<string, object> virtualCatalog)
		{
			var ids = new List<string>();
			foreach (object productData in (List<object>)virtualCatalog["catalog"])
			{
				ids.Add((string)((Dictionary<string, object>)productData)["productID"]);
			}
			return ids.ToArray();
		}

		private static string SlotRewards(Dictionary<string, object> lootCrateRewards)
		{
			MethodInfo getRewards = GetRewardsMethod();
			// Seeding changes the global sequence the rest of the Editor session draws
			// from, so put it back afterwards.
			UnityEngine.Random.State savedState = UnityEngine.Random.state;
			try
			{
				return SeededSlotRewards(lootCrateRewards, getRewards);
			}
			finally
			{
				UnityEngine.Random.state = savedState;
			}
		}

		// The seeded fixture draws +6 % but never +18 %. This drives the production
		// reward path with that missing input: the slot gives only scrap and its
		// variation bound is variation + 1, so Random.Range draws from
		// -variation-1 to variation. A seed that draws the wanted variation is
		// found by replaying the type and amount rolls GetRewards makes before the
		// variation roll. Returns -1 if no seed below 1000 draws it.
		public static int ScrapRewardForVariation(int scrap, int variation)
		{
			const int chanceTotal = 100;
			const int seedCount = 1000;
			var scrapChances = new Dictionary<string, object>
			{
				{ scrap.ToString(CultureInfo.InvariantCulture), chanceTotal }
			};
			object slot = CreateSlot(new Dictionary<string, object>
			{
				{ "ScrapChance", chanceTotal },
				{ "ScrapVariation", variation + 1 },
				{ "ScrapChances", scrapChances }
			});
			MethodInfo getRewards = GetRewardsMethod();
			UnityEngine.Random.State savedState = UnityEngine.Random.state;
			try
			{
				for (int seed = 0; seed < seedCount; seed++)
				{
					UnityEngine.Random.InitState(seed);
					UnityEngine.Random.Range(0, chanceTotal);
					UnityEngine.Random.Range(0, chanceTotal);
					if (UnityEngine.Random.Range(-(variation + 1), variation + 1) != variation)
					{
						continue;
					}
					UnityEngine.Random.InitState(seed);
					var reward = (LootCrateRewards.SlotRewards)getRewards.Invoke(slot, null);
					return reward.Scrap;
				}
			}
			finally
			{
				UnityEngine.Random.state = savedState;
			}
			return -1;
		}

		private static MethodInfo GetRewardsMethod()
		{
			MethodInfo getRewards = SlotType().GetMethod(
				"GetRewards", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (getRewards == null)
			{
				throw new InvalidOperationException("LootCrateRewards.Slot.GetRewards was not found.");
			}
			return getRewards;
		}

		private static string SeededSlotRewards(Dictionary<string, object> lootCrateRewards, MethodInfo getRewards)
		{
			var text = new StringBuilder();
			int slotIndex = 0;
			foreach (object slotData in (List<object>)lootCrateRewards["data"])
			{
				object slot = CreateSlot((Dictionary<string, object>)slotData);
				UnityEngine.Random.InitState(SeedBase + slotIndex);
				text.Append("slot ").Append(slotIndex).Append(':');
				for (int i = 0; i < RewardSamples; i++)
				{
					var reward = (LootCrateRewards.SlotRewards)getRewards.Invoke(slot, null);
					text.Append((int)reward.Type).Append(',')
						.Append((int)reward.PartTier).Append(',')
						.Append((int)reward.Powerup).Append(',')
						.Append(reward.Desserts).Append(',')
						.Append(reward.Scrap).Append(',')
						.Append(reward.Coins).Append(',')
						.Append(reward.GoldenCupcake ? '1' : '0').Append(';');
				}
				text.Append("state=").Append(JsonUtility.ToJson(UnityEngine.Random.state)).Append('\n');
				slotIndex++;
			}
			return text.ToString();
		}

		private static void AppendSlotThresholds(StringBuilder text, object slot)
		{
			foreach (string fieldName in SlotFields)
			{
				FieldInfo field = SlotType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
				if (field == null)
				{
					throw new InvalidOperationException("LootCrateRewards.Slot." + fieldName + " was not found.");
				}
				text.Append(fieldName).Append('[');
				IEnumerable values = field.GetValue(slot) as IEnumerable;
				if (values != null)
				{
					foreach (object item in values)
					{
						Type tuple = item.GetType();
						text.Append(tuple.GetProperty("Item1").GetValue(item)).Append('=')
							.Append(tuple.GetProperty("Item2").GetValue(item)).Append(',');
					}
				}
				text.Append("];");
			}
			text.Append('\n');
		}

		private static object CreateSlot(Dictionary<string, object> slotData)
		{
			Type type = SlotType();
			return Activator.CreateInstance(
				type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
				null, new object[] { slotData }, CultureInfo.InvariantCulture);
		}

		private static Type SlotType()
		{
			Type type = typeof(LootCrateRewards).GetNestedType("Slot", BindingFlags.NonPublic);
			if (type == null)
			{
				throw new InvalidOperationException("LootCrateRewards.Slot was not found.");
			}
			return type;
		}
	}
}
#endif
