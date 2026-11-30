#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

// The EditMode tests cannot reference Assembly-CSharp, so all reads and
// snapshots go through this editor-only helper. OldSection and everything
// ending in Old are removed after the game switches to AppConfigJson; the
// remaining methods then compare the new pipeline against the committed
// snapshots captured from the old one.
public static class AppConfigTestSupport
{
	public static readonly string[] Sections =
	{
		"gameconfiguration",
		"virtualcatalog",
		"lootcraterewards",
		"defaultdailyprogram",
		"specialdays"
	};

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

	public static string SnapshotOld(string section)
	{
		return Canonical(OldSection(section));
	}

	public static string SnapshotNew(string section)
	{
		return Canonical(NewSection(section));
	}

	public static int WheelBitsOld()
	{
		return WheelBits(OldSection("gameconfiguration"));
	}

	public static int WheelBitsNew()
	{
		return WheelBits(NewSection("gameconfiguration"));
	}

	public static string CrateThresholdsOld()
	{
		return CrateThresholds(OldSection("lootcraterewards"));
	}

	public static string CrateThresholdsNew()
	{
		return CrateThresholds(NewSection("lootcraterewards"));
	}

	public static string[] CatalogIdsOld()
	{
		return CatalogIds(OldSection("virtualcatalog"));
	}

	public static string[] CatalogIdsNew()
	{
		return CatalogIds(NewSection("virtualcatalog"));
	}

	public static string SlotRewardsOld()
	{
		return SlotRewards(OldSection("lootcraterewards"));
	}

	public static string SlotRewardsNew()
	{
		return SlotRewards(NewSection("lootcraterewards"));
	}

	// One-off capture used before the switch: the files become the fixtures the
	// tests compare the new pipeline against.
	public static string WriteOldSnapshots(string directory)
	{
		Directory.CreateDirectory(directory);
		foreach (string section in Sections)
		{
			File.WriteAllText(Path.Combine(directory, section + ".txt"), SnapshotOld(section));
		}
		File.WriteAllText(
			Path.Combine(directory, "wheel-inverse-bits.txt"),
			WheelBitsOld().ToString(CultureInfo.InvariantCulture) + "\n");
		File.WriteAllText(Path.Combine(directory, "crate-thresholds.txt"), CrateThresholdsOld());
		File.WriteAllText(Path.Combine(directory, "catalog-ids.txt"), string.Join("\n", CatalogIdsOld()) + "\n");
		File.WriteAllText(Path.Combine(directory, "slot-rewards.txt"), SlotRewardsOld());
		return directory;
	}

	private static Dictionary<string, object> OldSection(string section)
	{
		string json = null;
		new SecureJsonManager(section).Initialize(value => json = value);
		if (json == null)
		{
			return null;
		}
		return JsonValue.DecodeObject(json);
	}

	private static Dictionary<string, object> NewSection(string section)
	{
		return JsonValue.ToDictionary(AppConfigJson.ReadSection(RawConfig(), section));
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
		var text = new StringBuilder();
		Type slotType = SlotType();
		MethodInfo getRewards = slotType.GetMethod(
			"GetRewards", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (getRewards == null)
		{
			throw new InvalidOperationException("LootCrateRewards.Slot.GetRewards was not found.");
		}
		int slotIndex = 0;
		foreach (object slotData in (List<object>)lootCrateRewards["data"])
		{
			object slot = CreateSlot((Dictionary<string, object>)slotData);
			UnityEngine.Random.InitState(20261129 + slotIndex);
			text.Append("slot ").Append(slotIndex).Append(':');
			for (int i = 0; i < 200; i++)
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
#endif
