using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using Newtonsoft.Json;

namespace RiseAndSwine.Core
{
	/// <summary>Reads JSON into the object graph the game's configuration and replay code expect.</summary>
	// The game's JSON boundary. Read builds the object graph the MiniJSON library
	// (removed in F4 step 3) used to build, and the To* methods turn it into typed
	// collections once, in the order the source table enumerates it. That order is
	// Unity 6.7 Mono's Hashtable order on every runtime: config tables use it to
	// pick the first matching sale or reward, and a replay's collect times are
	// copied in it.
	public static class JsonValue
	{
		// One object read with Read, for CakeRaceReplay: a single pass, so the
		// collect times come in the order Unity 6.7 Mono's Hashtable would
		// enumerate them after filling it in source order, as with MiniJSON.
		// Throws on malformed text; returns null for a value that is not an object.
		public static Dictionary<string, object> DecodeObject(string json)
		{
			return ToDictionary(Read(json));
		}

		// Reads one JSON value into what MiniJSON's decoder made of it: objects as
		// string-keyed dictionaries filled in source order (a duplicate key
		// overwrites the earlier value) but enumerated in Unity 6.7 Mono's
		// Hashtable order on every runtime, arrays as ArrayLists, every number as a
		// double, an explicit null as a null entry. Text after the first value is
		// ignored, as MiniJSON did.
		// Json.NET accepts some things MiniJSON rejected (comments, single quotes,
		// unquoted names, NaN and Infinity, `undefined`, constructors); those throw
		// here so they stay errors. Malformed input throws; MiniJSON returned null,
		// and every caller treats both as "no data".
		public static object Read(string json)
		{
			using (var reader = new JsonTextReader(new StringReader(json)))
			{
				reader.DateParseHandling = DateParseHandling.None;
				if (!Next(reader))
				{
					throw new JsonReaderException("The JSON text is empty.");
				}
				return ReadValue(reader);
			}
		}

		private static bool Next(JsonTextReader reader)
		{
			if (!reader.Read())
			{
				return false;
			}
			if (reader.TokenType == JsonToken.Comment)
			{
				throw new JsonReaderException("Comments are not JSON.");
			}
			return true;
		}

		private static object ReadValue(JsonTextReader reader)
		{
			switch (reader.TokenType)
			{
				case JsonToken.StartObject:
					{
						var table = new MonoOrderedTable();
						while (Next(reader))
						{
							if (reader.TokenType == JsonToken.EndObject)
							{
								return table.ToOrderedDictionary();
							}
							RequireDoubleQuotes(reader);
							string key = (string)reader.Value;
							if (!Next(reader))
							{
								break;
							}
							table.Set(key, ReadValue(reader));
						}
						throw new JsonReaderException("Unexpected end of the JSON text.");
					}
				case JsonToken.StartArray:
					{
						var list = new ArrayList();
						while (Next(reader))
						{
							if (reader.TokenType == JsonToken.EndArray)
							{
								return list;
							}
							list.Add(ReadValue(reader));
						}
						throw new JsonReaderException("Unexpected end of the JSON text.");
					}
				case JsonToken.Integer:
					return reader.Value is BigInteger big ? (double)big : Convert.ToDouble(reader.Value, CultureInfo.InvariantCulture);
				case JsonToken.Float:
					{
						double number = Convert.ToDouble(reader.Value, CultureInfo.InvariantCulture);
						if (double.IsNaN(number) || double.IsInfinity(number))
						{
							throw new JsonReaderException("NaN and Infinity are not JSON numbers.");
						}
						return number;
					}
				case JsonToken.String:
					RequireDoubleQuotes(reader);
					return (string)reader.Value;
				case JsonToken.Boolean:
					return (bool)reader.Value;
				case JsonToken.Null:
					return null;
				default:
					throw new JsonReaderException("Unsupported JSON token: " + reader.TokenType);
			}
		}

		private static void RequireDoubleQuotes(JsonTextReader reader)
		{
			if (reader.QuoteChar != '"')
			{
				throw new JsonReaderException("Strings and names must be in double quotes.");
			}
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
}
