using System;
using System.Collections;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;

// Decodes Resources/rawAppConfig.bytes the way the old MiniJSON pipeline did,
// without its text round trip. The first pass inserts source-order members into
// a Hashtable. The second pass walks that table's enumeration order and inserts
// the values into a fresh Hashtable, which is the order the consumers saw after
// MiniJSON encoded and re-parsed the selected section.
internal static class AppConfigJson
{
	// A section that is present but null still counts as found: the old pipeline
	// handed its consumer the text "null" in that case.
	internal static bool TryReadSection(string json, string section, out object value)
	{
		object root = Read(json);
		IDictionary table = root as IDictionary;
		if (table == null || !table.Contains(section))
		{
			value = null;
			return false;
		}
		value = RebuildInEnumerationOrder(table[section]);
		return true;
	}

	internal static object Read(string json)
	{
		using (var reader = new JsonTextReader(new StringReader(json)))
		{
			reader.DateParseHandling = DateParseHandling.None;
			if (!reader.Read())
			{
				throw new JsonReaderException("rawAppConfig is empty.");
			}
			return ReadValue(reader);
		}
	}

	private static object ReadValue(JsonTextReader reader)
	{
		switch (reader.TokenType)
		{
			case JsonToken.StartObject:
				{
					var table = new Hashtable();
					while (reader.Read())
					{
						if (reader.TokenType == JsonToken.EndObject)
						{
							return table;
						}
						string key = (string)reader.Value;
						if (!reader.Read())
						{
							throw new JsonReaderException("Unexpected end of rawAppConfig.");
						}
						table[key] = ReadValue(reader);
					}
					throw new JsonReaderException("Unexpected end of rawAppConfig.");
				}
			case JsonToken.StartArray:
				{
					var list = new ArrayList();
					while (reader.Read())
					{
						if (reader.TokenType == JsonToken.EndArray)
						{
							return list;
						}
						list.Add(ReadValue(reader));
					}
					throw new JsonReaderException("Unexpected end of rawAppConfig.");
				}
			case JsonToken.Integer:
			case JsonToken.Float:
				return Convert.ToDouble(reader.Value, CultureInfo.InvariantCulture);
			case JsonToken.String:
				return (string)reader.Value;
			case JsonToken.Boolean:
				return (bool)reader.Value;
			case JsonToken.Null:
				return null;
			default:
				throw new JsonReaderException("Unsupported token in rawAppConfig: " + reader.TokenType);
		}
	}

	private static object RebuildInEnumerationOrder(object value)
	{
		IDictionary table = value as IDictionary;
		if (table != null)
		{
			var copy = new Hashtable();
			foreach (DictionaryEntry entry in table)
			{
				copy[entry.Key] = RebuildInEnumerationOrder(entry.Value);
			}
			return copy;
		}
		IList list = value as IList;
		if (list != null)
		{
			var copy = new ArrayList();
			foreach (object item in list)
			{
				copy.Add(RebuildInEnumerationOrder(item));
			}
			return copy;
		}
		return value;
	}
}
