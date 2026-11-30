#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CakeRace;
using Newtonsoft.Json;
using UnityEditor;

// The EditMode test assembly cannot reference Assembly-CSharp, so the Cake
// Race replay tests reach the readers and the cases through this helper.
// Until MiniJSON is deleted it reads every case with both readers.
public static class CakeRaceReplayTestSupport
{
	private const string CakeRaceDataPath = "Assets/ScriptableObject/CakeRaceData.asset";
	private const string ProgressKey = "56SA%FG42Dv5#4aG67f2";

	// Every case as "group: name" and its JSON: the default replays shipped in
	// CakeRaceData, the writer's output, a personal best, the edge cases.
	public static string[][] Cases()
	{
		var cases = new List<string[]>();
		List<string> shipped = ShippedReplays();
		for (int i = 0; i < shipped.Count; i++)
		{
			cases.Add(new[] { "shipped: " + i, shipped[i] });
		}
		cases.AddRange(CakeRaceReplayCases.Writer().Select(c => new[] { "writer: " + c.Key, c.Value }));
		cases.Add(new[] { "personal best", CakeRaceReplayCases.PersonalBest });
		cases.AddRange(CakeRaceReplayCases.Edge().Select(c => new[] { "edge: " + c.Key, c.Value }));
		return cases.ToArray();
	}

	public static string[][] KnownDifferences()
	{
		return CakeRaceReplayCases.KnownDifferences().Select(c => new[] { "known difference: " + c.Key, c.Value }).ToArray();
	}

	public static string DescribeOld(string json)
	{
		return CakeRaceReplayCases.Describe(new CakeRaceReplay(json, JsonValue.DecodeObject));
	}

	public static string DescribeNew(string json)
	{
		return CakeRaceReplayCases.Describe(new CakeRaceReplay(json, JsonValue.DecodeObjectWithNewtonsoft));
	}

	public static string OrderOld(string json)
	{
		return CakeRaceReplayCases.Order(new CakeRaceReplay(json, JsonValue.DecodeObject));
	}

	public static string OrderNew(string json)
	{
		return CakeRaceReplayCases.Order(new CakeRaceReplay(json, JsonValue.DecodeObjectWithNewtonsoft));
	}

	// The order the old reader gave collect times in: keys inserted into one
	// Hashtable in source order, enumerated, kept when both parse as ints.
	// Null when the text is not an object with an object of collect times.
	public static string SinglePassOrder(string json)
	{
		var table = new Hashtable();
		using (var reader = new JsonTextReader(new StringReader(json)))
		{
			reader.DateParseHandling = DateParseHandling.None;
			if (!reader.Read() || reader.TokenType != JsonToken.StartObject)
			{
				return null;
			}
			while (reader.Read() && reader.TokenType == JsonToken.PropertyName)
			{
				bool times = (string)reader.Value == "collectTimes";
				reader.Read();
				if (!times)
				{
					reader.Skip();
					continue;
				}
				if (reader.TokenType != JsonToken.StartObject)
				{
					return null;
				}
				while (reader.Read() && reader.TokenType == JsonToken.PropertyName)
				{
					string key = (string)reader.Value;
					reader.Read();
					table[key] = reader.Value as string;
				}
				var order = new List<string>();
				foreach (DictionaryEntry entry in table)
				{
					if (int.TryParse((string)entry.Key, out int index) && int.TryParse((string)entry.Value, out int time))
					{
						order.Add(index + ":" + time);
					}
				}
				return string.Join(",", order);
			}
		}
		return null;
	}

	// Saves the replay text as a personal best in an encrypted settings file,
	// loads it again and returns what was read back.
	public static string SaveAndLoadPersonalBest(string replay, string path)
	{
		const string key = "cake_race_track_3_pb_replay";
		var data = new SettingsData(path, true, ProgressKey);
		data.SetString(key, replay);
		if (!data.Save())
		{
			throw new IOException("Could not save " + path);
		}
		var loaded = new SettingsData(path, true, ProgressKey);
		loaded.Load();
		return loaded.GetString(key, null);
	}

	private static List<string> ShippedReplays()
	{
		CakeRaceData data = AssetDatabase.LoadAssetAtPath<CakeRaceData>(CakeRaceDataPath);
		if (data == null)
		{
			throw new InvalidOperationException(CakeRaceDataPath + " is missing.");
		}
		FieldInfo field = typeof(CakeRaceData).GetField("data", BindingFlags.Instance | BindingFlags.NonPublic)
			?? throw new MissingFieldException(typeof(CakeRaceData).FullName, "data");
		return ((List<CakeRaceInfo>)field.GetValue(data)).Select(info => info.Replay).ToList();
	}
}
#endif
