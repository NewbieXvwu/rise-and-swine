#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using RiseAndSwine.CakeRace;

namespace RiseAndSwine.TestSupport
{
	/// <summary>The replay JSON cases the cake race replay tests read.</summary>
	// The replays the Cake Race replay tests read (F4 step 3, MiniJSON to
	// Newtonsoft). Writer cases are built through the game's own code and
	// written with TrimmedString, the format personal bests are saved in. The
	// edge cases cover each rule of CakeRaceReplay(string). No case comes from
	// the network: online payloads are TrimmedString output from other players.
	public static class CakeRaceReplayCases
	{
		public static List<KeyValuePair<string, string>> Writer()
		{
			return new List<KeyValuePair<string, string>>
			{
				Case("one cake", Build("R-1_0", "guest-3f9a2c", 20, false, (0, 3443))),
				Case("cakes and explosions", Build("R-3_0", "Hogster|228062759078", 20, false, (3, 3221), (2, 1180), (-1, -2), (1, 165))),
				Case("king's favourite part", Build("S-7_2", "guest-3f9a2c", 8, true, (0, 5261), (2, 4066), (-1, 3255))),
				Case("many cakes", Build("R-12_1", "player", 30, false, (9, 900), (0, 100), (7, 700), (-3, 30), (4, 400), (11, 1100), (2, 200), (-1, 10), (6, 600), (10, 1000), (5, 500))),
				Case("level 0 and a large time", Build("R-2_0", "p", 0, false, (0, int.MaxValue))),
				Case("level above the cap", Build("R-2_1", "p", 99, true, (1, 1))),
				Case("spaces, accents and a bar in the name", Build("R-4_0", "Pögg Ü |x| ✓", 5, false, (0, 4000))),
				Case("empty name", Build("R-5_0", string.Empty, 3, false, (0, 1))),
				Case("null name", Build("R-5_1", null, 3, false, (0, 1))),
				Case("no cakes", new CakeRaceReplay("R-6_0", "p", 4, false, new Dictionary<int, int>()).TrimmedString()),
				Case("quote in the name", Build("R-7_0", "a\"b", 4, false, (0, 5))),
				Case("escapable backslash in the name", Build("R-7_1", "a\\nb", 4, false, (0, 5))),
			};
		}

		// What a personal best in Progress.dat (cake_race_track_{0}_pb_replay)
		// looks like, with the player's name replaced.
		public const string PersonalBest =
			"{\"uniqueIdentifier\":\"R-5_1\",\"playerName\":\"guest-0a1b2c\",\"playerLevel\":\"14\",\"kingsFavorite\":\"1\","
			+ "\"collectTimes\":{\"2\":\"9061\",\"0\":\"8214\",\"-2\":\"7120\",\"1\":\"6530\"}}";

		public static List<KeyValuePair<string, string>> Edge()
		{
			const string rest = "\"playerLevel\":\"3\",\"collectTimes\":{\"1\":\"7\"}";
			const string head = "\"uniqueIdentifier\":\"a\",\"playerName\":\"P\",";
			return new List<KeyValuePair<string, string>>
			{
				Case("numeric level fails the string cast", "{" + head + "\"playerLevel\":20,\"collectTimes\":{\"0\":\"1\"}}"),
				Case("unparseable quoted level keeps the default", "{" + head + "\"playerLevel\":\"x\",\"collectTimes\":{\"0\":\"1\"}}"),
				Case("level with spaces", "{" + head + "\"playerLevel\":\" 12 \",\"collectTimes\":{\"1\":\"7\"}}"),
				Case("level with a plus sign", "{" + head + "\"playerLevel\":\"+12\",\"collectTimes\":{\"1\":\"7\"}}"),
				Case("level out of range", "{" + head + "\"playerLevel\":\"99999999999\",\"collectTimes\":{\"1\":\"7\"}}"),
				Case("null level", "{" + head + "\"playerLevel\":null,\"collectTimes\":{\"1\":\"7\"}}"),
				Case("missing identifier", "{\"playerName\":\"P\"," + rest + "}"),
				Case("missing name", "{\"uniqueIdentifier\":\"a\"," + rest + "}"),
				Case("missing level", "{" + head + "\"collectTimes\":{\"1\":\"7\"}}"),
				Case("missing collect times", "{" + head + "\"playerLevel\":\"3\"}"),
				Case("null name survives", "{\"uniqueIdentifier\":\"a\",\"playerName\":null," + rest + "}"),
				Case("null identifier", "{\"uniqueIdentifier\":null,\"playerName\":\"P\"," + rest + "}"),
				Case("boolean name fails the cast", "{\"uniqueIdentifier\":\"a\",\"playerName\":true," + rest + "}"),
				Case("object name fails the cast", "{\"uniqueIdentifier\":\"a\",\"playerName\":{}," + rest + "}"),
				Case("null collect times", "{" + head + "\"playerLevel\":\"3\",\"collectTimes\":null}"),
				Case("collect times as an array", "{" + head + "\"playerLevel\":\"3\",\"collectTimes\":[\"1\"]}"),
				Case("numeric collect time fails the cast", "{" + head + "\"playerLevel\":\"3\",\"collectTimes\":{\"0\":1}}"),
				Case("null collect time is skipped", "{" + head + "\"playerLevel\":\"3\",\"collectTimes\":{\"0\":null,\"1\":\"5\"}}"),
				Case("unparseable collect time is skipped", "{" + head + "\"playerLevel\":\"3\",\"collectTimes\":{\"0\":\"x\",\"1\":\"5\"}}"),
				Case("leading NUL collect-time key is skipped", "{" + head + "\"playerLevel\":\"3\",\"kingsFavorite\":\"0\",\"collectTimes\":{\"0\":\"10\",\"\\u0000x\":\"20\",\"2\":\"30\"}}"),
				Case("non-numeric cake index is skipped", "{" + head + "\"playerLevel\":\"3\",\"collectTimes\":{\"x\":\"7\",\"1\":\"5\"}}"),
				Case("negative cake indices are kept", "{" + head + "\"playerLevel\":\"3\",\"collectTimes\":{\"-1\":\"7\",\"-5\":\"5\",\"3\":\"9\"}}"),
				// Both keys parse as cake 1, so adding the second throws. They carry
				// the same time so the result does not depend on Hashtable order.
				Case("two keys for one cake", "{" + head + "\"playerLevel\":\"3\",\"collectTimes\":{\"1\":\"7\",\"01\":\"7\"}}"),
				Case("duplicate key: the last wins", "{\"uniqueIdentifier\":\"a\",\"playerName\":\"P\",\"playerName\":\"Q\"," + rest + "}"),
				Case("numeric king's favourite fails the cast", "{" + head + "\"playerLevel\":\"3\",\"kingsFavorite\":1,\"collectTimes\":{\"1\":\"7\"}}"),
				Case("unparseable king's favourite", "{" + head + "\"playerLevel\":\"3\",\"kingsFavorite\":\"yes\",\"collectTimes\":{\"1\":\"7\"}}"),
				Case("king's favourite 2", "{" + head + "\"playerLevel\":\"3\",\"kingsFavorite\":\"2\",\"collectTimes\":{\"1\":\"7\"}}"),
				Case("null king's favourite", "{" + head + "\"playerLevel\":\"3\",\"kingsFavorite\":null,\"collectTimes\":{\"1\":\"7\"}}"),
				Case("unknown members of every type", "{" + head + rest + ",\"x\":1.5,\"y\":[1,2,{\"z\":null}],\"w\":true,\"v\":-3,\"u\":1e3}"),
				Case("very large unknown number", "{" + head + rest + ",\"x\":123456789012345678901234567890}"),
				Case("empty text", string.Empty),
				Case("only whitespace", "   "),
				Case("null literal", "null"),
				Case("top-level array", "[{\"uniqueIdentifier\":\"a\"}]"),
				Case("top-level string", "\"abc\""),
				Case("text after the replay is ignored", "{" + head + rest + "} trailing ]["),
				Case("truncated", "{" + head + "\"playerLevel\":\"3\",\"collectTimes\":{\"1\":\"7\""),
				Case("escaped quote in the name", "{\"uniqueIdentifier\":\"a\",\"playerName\":\"P\\\"Q\"," + rest + "}"),
				Case("escaped newline in the name", "{\"uniqueIdentifier\":\"a\",\"playerName\":\"P\\nQ\"," + rest + "}"),
				Case("unicode escape in the name", "{\"uniqueIdentifier\":\"a\",\"playerName\":\"P\\u00e9Q\"," + rest + "}"),
				Case("raw emoji and accents in the name", "{\"uniqueIdentifier\":\"a\",\"playerName\":\"P\U0001F600Q|é\"," + rest + "}"),
				Case("raw newline in the name", "{\"uniqueIdentifier\":\"a\",\"playerName\":\"P\nQ\"," + rest + "}"),
				Case("raw tab in the name", "{\"uniqueIdentifier\":\"a\",\"playerName\":\"P\tQ\"," + rest + "}"),
				Case("raw quote in the name (writer output)", "{\"uniqueIdentifier\":\"a\",\"playerName\":\"P\"Q\"," + rest + "}"),
				Case("trailing backslash in the name (writer output)", "{\"uniqueIdentifier\":\"a\",\"playerName\":\"P\\\"," + rest + "}"),
				Case("trailing comma", "{" + head + "\"playerLevel\":\"3\",\"collectTimes\":{\"1\":\"7\",},}"),
				Case("comment", "{\"uniqueIdentifier\":\"a\",/*c*/\"playerName\":\"P\"," + rest + "}"),
				Case("single quotes", "{'uniqueIdentifier':'a',\"playerName\":\"P\"," + rest + "}"),
				Case("unquoted name", "{uniqueIdentifier:\"a\",\"playerName\":\"P\"," + rest + "}"),
				Case("NaN", "{" + head + rest + ",\"x\":NaN}"),
				Case("octal-looking number", "{" + head + rest + ",\"x\":010}"),
				Case("leading plus", "{" + head + rest + ",\"x\":+1}"),
				Case("ToString format", "{\r\n    \"uniqueIdentifier\":\"a\",\r\n    \"playerName\":\"P\",\r\n    \"playerLevel\":\"3\",\r\n    \"kingsFavorite\":\"0\",\r\n    \"collectTimes\": {\r\n        \"1\":\"7\"\r\n    }\r\n}\r\n"),
			};
		}

		// Malformed text that MiniJSON and Json.NET read differently. MiniJSON
		// skipped any run of commas and did not need one between members, dropped
		// an unknown escape such as `\x` with its backslash, and threw on escaped
		// surrogate halves and on a hexadecimal number. The game's writer escapes
		// nothing, so of these only a name with a backslash can come from it.
		public static List<KeyValuePair<string, string>> KnownDifferences()
		{
			const string rest = "\"playerLevel\":\"3\",\"collectTimes\":{\"1\":\"7\"}";
			return new List<KeyValuePair<string, string>>
			{
				Case("unknown escape in the name", "{\"uniqueIdentifier\":\"a\",\"playerName\":\"P\\xQ\"," + rest + "}"),
				Case("unknown escape in the name (writer output)", Build("R-7_2", "a\\xb", 4, false, (0, 5))),
				Case("missing comma", "{\"uniqueIdentifier\":\"a\" \"playerName\":\"P\"," + rest + "}"),
				Case("two commas", "{\"uniqueIdentifier\":\"a\",,\"playerName\":\"P\"," + rest + "}"),
				Case("escaped surrogate pair in the name", "{\"uniqueIdentifier\":\"a\",\"playerName\":\"P\\ud83d\\ude00Q\"," + rest + "}"),
				Case("hexadecimal unknown number", "{\"uniqueIdentifier\":\"a\",\"playerName\":\"P\"," + rest + ",\"x\":0x1F}"),
			};
		}

		// The replay's state as a stable line: validity, every field, the collect
		// times sorted by cake index, and the derived counts.
		public static string Describe(CakeRaceReplay replay)
		{
			Dictionary<int, int> times = replay.GetAllCakeCollectedTimes();
			string sorted = times == null ? "null" : string.Join(",", times.OrderBy(p => p.Key).Select(p => p.Key + ":" + p.Value));
			return "valid=" + replay.IsValid
				+ " id=" + Show(replay.UniqueIdentifier)
				+ " name=" + Show(replay.PlayerName)
				+ " level=" + replay.PlayerLevel
				+ " kingsFavorite=" + replay.HasKingsFavoritePart
				+ " times=[" + sorted + "]"
				+ " cakes=" + (times == null ? "-" : replay.CakesCollected.ToString())
				+ " collected=" + replay.GetCollectedCakeCount();
		}

		// The collect times in the order the replay enumerates them.
		public static string Order(CakeRaceReplay replay)
		{
			Dictionary<int, int> times = replay.GetAllCakeCollectedTimes();
			return times == null ? "null" : string.Join(",", times.Select(p => p.Key + ":" + p.Value));
		}

		private static string Show(string value)
		{
			return value == null ? "<null>" : "\"" + value.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"";
		}

		private static string Build(string uniqueIdentifier, string playerName, int level, bool kingsFavorite, params (int Index, int Time)[] cakes)
		{
			// As CakeRaceMode builds CurrentReplay: no collect times until a cake is taken.
			CakeRaceReplay replay = new CakeRaceReplay(uniqueIdentifier, playerName, level, kingsFavorite, null);
			foreach ((int index, int time) in cakes)
			{
				replay.SetCollectedCake(index, time);
			}
			return replay.TrimmedString();
		}

		private static KeyValuePair<string, string> Case(string name, string json)
		{
			return new KeyValuePair<string, string>(name, json);
		}
	}
}
#endif
