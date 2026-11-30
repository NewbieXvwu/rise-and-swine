using System.Collections;
using System.Collections.Generic;

// MiniJSON returns a non-generic object graph. Keep that library boundary,
// but turn it into typed collections once, in the order the source table
// enumerates it: config tables use that order to pick the first matching sale
// or reward.
public static class JsonValue
{
	// The MiniJSON path for CakeRaceReplay (F4 step 3). App-config consumers use
	// ToDictionary on the object graph AppConfigJson already produced.
	public static Dictionary<string, object> DecodeObject(string json)
	{
		return ToDictionary(MiniJSON.jsonDecode(json));
	}

	public static Dictionary<string, object> ToDictionary(object value)
	{
		IDictionary source = value as IDictionary;
		if (source == null)
		{
			return null;
		}
		Dictionary<string, object> dictionary = new Dictionary<string, object>(source.Count);
		foreach (DictionaryEntry entry in source)
		{
			dictionary.Add((string)entry.Key, ToValue(entry.Value));
		}
		return dictionary;
	}

	public static List<object> ToList(object value)
	{
		IList source = value as IList;
		if (source == null)
		{
			return null;
		}
		List<object> list = new List<object>(source.Count);
		foreach (object item in source)
		{
			list.Add(ToValue(item));
		}
		return list;
	}

	private static object ToValue(object value)
	{
		if (value is IDictionary)
		{
			return ToDictionary(value);
		}
		if (value is IList)
		{
			return ToList(value);
		}
		return value;
	}
}
