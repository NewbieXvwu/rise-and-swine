using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace RiseAndSwine.SaveCompatTests
{
	/// <summary>
	/// The save name tables (RiseAndSwine.Saves, H3e-3 of the save DTOs note)
	/// give the text the game wrote with the enums' ToString() and read with
	/// Enum.Parse(type, text, ignoreCase: true). Each Parse case is frozen with
	/// the result Enum.Parse gave when the table replaced it, and is compared
	/// with Enum.Parse again. The tests cannot reference Assembly-CSharp, so the
	/// tables are called by reflection.
	/// </summary>
	public sealed class SaveNameTableTests
	{
		private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;

		// Values no member of a table's enum has.
		private const int Undefined = 99;
		private const int UndefinedNegative = -5;

		// LootCrateSlot.State.Unlocked.
		private const int Unlocked = 3;

		// A snapshot line is "Table value = literal".
		private const string LineSeparator = " = ";

		private static readonly string[] s_tables = { "LootCrateSaveNames", "LootCrateSlotStateSaveNames", "PartTierSaveNames", "ExperienceSaveNames" };

		// Saved crate types as the slots read them: names in any case and with
		// spaces, numbers defined or not, with a sign and leading zeros, and
		// text that is neither. The result is the value as a number or the
		// exception's type.
		private static readonly (string Text, string Result)[] s_crateTypes =
		{
			("Wood", "0"), ("wood", "0"), ("WOOD", "0"), (" Wood ", "0"), ("\tGold\n", "2"), ("marble", "6"), ("None", "-1"), ("none", "-1"),
			("0", "0"), ("-1", "-1"), ("+3", "3"), (" 7 ", "7"), ("007", "7"), ("99", "99"), ("-5", "-5"), ("2147483647", "2147483647"),
			("99999999999", "OverflowException"), ("-", "ArgumentException"), ("1a", "ArgumentException"), ("1 2", "ArgumentException"),
			("0x1", "ArgumentException"), ("+Wood", "ArgumentException"), ("٣", "ArgumentException"), ("Bogus", "ArgumentException"),
			("Woo", "ArgumentException"), ("", "ArgumentException"), ("  ", "ArgumentException"), (null, "ArgumentNullException"),
		};

		// Saved slot states as a slot restores them.
		private static readonly (string Text, string Result)[] s_states =
		{
			("Empty", "0"), ("Inactive", "1"), ("inactive", "1"), (" Locked ", "2"), ("Unlocked", "3"), ("unlocked", "3"), ("UNLOCKED", "3"),
			("3", "3"), ("7", "7"), ("-1", "-1"), ("new", "ArgumentException"), ("Bogus", "ArgumentException"), ("", "ArgumentException"),
			(null, "ArgumentNullException"),
		};

		private static Type Table(string table) => Type.GetType("RiseAndSwine.Saves." + table + ", Assembly-CSharp", throwOnError: true);

		private static Type TableEnum(string table) => Table(table).GetMethod("Of", PublicStatic).GetParameters()[0].ParameterType;

		private static string Of(string table, object value) => Table(table).GetMethod("Of", PublicStatic).Invoke(null, new[] { value }).ToString();

		private static string Outcome(Func<object> parse)
		{
			try
			{
				return Convert.ToInt32(parse(), CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
			}
			catch (TargetInvocationException exception) when (exception.InnerException != null)
			{
				return exception.InnerException.GetType().Name;
			}
			catch (Exception exception)
			{
				return exception.GetType().Name;
			}
		}

		private static void CompareParse(string table, (string Text, string Result)[] cases)
		{
			MethodInfo parse = Table(table).GetMethod("Parse", PublicStatic);
			Type enumType = TableEnum(table);
			foreach ((string text, string result) in cases)
			{
				string label = table + ".Parse(" + (text == null ? "null" : "\"" + text + "\"") + ")";
				Assert.That(Outcome(() => parse.Invoke(null, new object[] { text })), Is.EqualTo(result), label);
				Assert.That(Outcome(() => Enum.Parse(enumType, text, true)), Is.EqualTo(result), label + " against Enum.Parse");
			}
		}

		// Every value, and two undefined ones, which Enum.ToString() writes as
		// numbers (ExperienceType is [Flags], but neither can be made of its
		// members).
		[Test]
		public void OfIsTheMemberNameOfEveryValue()
		{
			foreach (string table in s_tables)
			{
				Type enumType = TableEnum(table);
				foreach (object value in Enum.GetValues(enumType).Cast<object>().Concat(new[] { Enum.ToObject(enumType, Undefined), Enum.ToObject(enumType, UndefinedNegative) }))
				{
					Assert.That(Of(table, value), Is.EqualTo(value.ToString()), table + ".Of(" + Convert.ToInt32(value, CultureInfo.InvariantCulture) + ")");
				}
			}
		}

		[Test]
		public void CrateTypeParseMatchesEnumParse()
		{
			CompareParse("LootCrateSaveNames", s_crateTypes);
		}

		[Test]
		public void SlotStateParseMatchesEnumParse()
		{
			CompareParse("LootCrateSlotStateSaveNames", s_states);
		}

		// The one input Parse does not reproduce: Enum.Parse ORs a comma
		// separated list. A slot's value is split on commas before it is parsed,
		// so a part never has one.
		[Test]
		public void ParseRejectsAList()
		{
			Assert.That(Outcome(() => Table("LootCrateSaveNames").GetMethod("Parse", PublicStatic).Invoke(null, new object[] { "Wood, Gold" })), Is.EqualTo("ArgumentException"));
			Assert.That(Outcome(() => Enum.Parse(TableEnum("LootCrateSaveNames"), "Wood, Gold", true)), Is.EqualTo("2"));
		}

		// The main menu's crate hint compares the saved state exactly.
		[Test]
		public void IsExactlyComparesTheText()
		{
			MethodInfo isExactly = Table("LootCrateSlotStateSaveNames").GetMethod("IsExactly", PublicStatic);
			object unlocked = Enum.ToObject(TableEnum("LootCrateSlotStateSaveNames"), Unlocked);
			foreach ((string text, bool result) in new[] { ("Unlocked", true), ("unlocked", false), ("3", false), (" Unlocked", false), ("Unlocked ", false), ("", false), ((string)null, false) })
			{
				Assert.That(isExactly.Invoke(null, new[] { text, unlocked }), Is.EqualTo(result), "IsExactly(\"" + text + "\", Unlocked)");
			}
		}

		// tools/namecheck snapshots each table as "Table value = literal". The
		// literals are the member names the snapshot of the save keys listed
		// before the tables existed (H3e-3 moved them here), so every line must
		// still be its value's member name today, and every member must have a
		// line.
		[Test]
		public void SnapshotHoldsTheMemberNames()
		{
			string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "tools", "namecheck", "expected", "save-enum-names.txt"));
			var lines = File.ReadAllLines(path).Where(line => line.Length > 0 && !line.StartsWith("#", StringComparison.Ordinal)).ToList();
			var listed = new HashSet<string>();
			foreach (string line in lines)
			{
				int separator = line.IndexOf(LineSeparator, StringComparison.Ordinal);
				string[] tableAndValue = separator < 0 ? new string[0] : line.Substring(0, separator).Split(' ');
				Assert.That(tableAndValue.Length == 2 && s_tables.Contains(tableAndValue[0]), Is.True, "Not a table line: " + line);
				string table = tableAndValue[0];
				string literal = line.Substring(separator + LineSeparator.Length);
				object value = Enum.ToObject(TableEnum(table), int.Parse(tableAndValue[1], CultureInfo.InvariantCulture));
				Assert.That(Enum.IsDefined(value.GetType(), value), Is.True, line + ": no member has this value");
				Assert.That(value.ToString(), Is.EqualTo(literal), line + ": not the member's name");
				Assert.That(Of(table, value), Is.EqualTo(literal), line + ": not the table's text");
				listed.Add(table + " " + tableAndValue[1]);
			}
			foreach (string table in s_tables)
			{
				foreach (object value in Enum.GetValues(TableEnum(table)))
				{
					Assert.That(listed.Contains(table + " " + Convert.ToInt32(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)), Is.True, table + ": no line for " + value);
				}
			}
		}
	}
}
