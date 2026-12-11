#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Edit mode checks of the frozen part table (LegacyPartIds) and PartIds
	/// for LegacyPartIdsTests and GameDataPartsTests, which live in an asmdef
	/// and call these through reflection. Each check returns what went wrong,
	/// or null. They only call the table: no asset is loaded, no object made.
	/// </summary>
	public static class LegacyPartIdsTestSupport
	{
		// The 48 part integers 1 to 48; Unknown (0) and MAX (49) are not parts.
		private const int RowCount = 48;
		private const string GameNamespace = "rs:";

		/// <summary>
		/// Every row maps both ways: integer, enum value, name and ID each lead
		/// to the same row, and every enum member but Unknown and MAX has one.
		/// </summary>
		public static string CheckRows()
		{
			List<string> errors = new List<string>();
			IReadOnlyList<LegacyPartIds.Row> rows = LegacyPartIds.InLegacyOrder;
			if (rows.Count != RowCount)
			{
				errors.Add($"{rows.Count} rows, expected {RowCount}");
			}
			HashSet<ResourceId> ids = new HashSet<ResourceId>();
			int previous = 0;
			foreach (LegacyPartIds.Row row in rows)
			{
				string where = $"row {row.Integer} {row.SaveName} {row.Id}";
				if (row.Integer <= previous)
				{
					errors.Add($"{where}: not in ascending order");
				}
				previous = row.Integer;
				if (Enum.GetName(typeof(BasePart.PartType), row.Integer) != row.SaveName || (int)row.LegacyType != row.Integer)
				{
					errors.Add($"{where}: BasePart.PartType {row.Integer} is {Enum.GetName(typeof(BasePart.PartType), row.Integer)}");
				}
				if (!row.Id.IsValid || !row.Id.ToString().StartsWith(GameNamespace, StringComparison.Ordinal) || !ids.Add(row.Id))
				{
					errors.Add($"{where}: the ID is invalid, outside {GameNamespace} or repeated");
				}
				if (LegacyPartIds.ToId(row.Integer) != row.Id || LegacyPartIds.ToId(row.LegacyType) != row.Id)
				{
					errors.Add($"{where}: ToId gives {LegacyPartIds.ToId(row.Integer)}");
				}
				if (!LegacyPartIds.TryToLegacy(row.Id, out BasePart.PartType type) || type != row.LegacyType)
				{
					errors.Add($"{where}: TryToLegacy gives {type}");
				}
				if (LegacyPartIds.ToInteger(row.Id) != row.Integer)
				{
					errors.Add($"{where}: ToInteger gives {LegacyPartIds.ToInteger(row.Id)}");
				}
				if (LegacyPartIds.SaveName(row.Id).ToString() != row.SaveName)
				{
					errors.Add($"{where}: SaveName gives {LegacyPartIds.SaveName(row.Id)}");
				}
				if (LegacyPartIds.SaveName(row.LegacyType).ToString() != row.SaveName)
				{
					errors.Add($"{where}: SaveName of the enum value gives {LegacyPartIds.SaveName(row.LegacyType)}");
				}
				if (LegacyPartIds.FromSaveName(row.SaveName) != row.Id)
				{
					errors.Add($"{where}: FromSaveName gives {LegacyPartIds.FromSaveName(row.SaveName)}");
				}
			}
			foreach (BasePart.PartType member in Enum.GetValues(typeof(BasePart.PartType)))
			{
				if (member != BasePart.PartType.Unknown && member != BasePart.PartType.MAX && !rows.Any(row => row.LegacyType == member))
				{
					errors.Add($"BasePart.PartType.{member} has no row");
				}
			}
			return Report(errors);
		}

		// A part number no member of the enum has.
		private const int UndefinedPart = 99;

		/// <summary>Unknown (0) is ResourceId.None in both directions, without an error.</summary>
		public static string CheckUnknown()
		{
			List<string> errors = new List<string>();
			if (LegacyPartIds.ToId(0) != ResourceId.None || LegacyPartIds.ToId(BasePart.PartType.Unknown) != ResourceId.None)
			{
				errors.Add("ToId(Unknown) is not None");
			}
			if (!LegacyPartIds.TryToLegacy(ResourceId.None, out BasePart.PartType type) || type != BasePart.PartType.Unknown)
			{
				errors.Add($"TryToLegacy(None) gives {type}");
			}
			if (LegacyPartIds.ToInteger(ResourceId.None) != (int)BasePart.PartType.Unknown)
			{
				errors.Add($"ToInteger(None) gives {LegacyPartIds.ToInteger(ResourceId.None)}");
			}
			if (LegacyPartIds.SaveName(ResourceId.None).ToString() != BasePart.PartType.Unknown.ToString())
			{
				errors.Add($"SaveName(None) gives {LegacyPartIds.SaveName(ResourceId.None)}");
			}
			if (LegacyPartIds.FromSaveName(BasePart.PartType.Unknown.ToString()) != ResourceId.None)
			{
				errors.Add("FromSaveName(Unknown) is not None");
			}
			return Report(errors);
		}

		/// <summary>
		/// Integers and names without a row give None and an empty name; each
		/// lookup logs one error, which the test expects. An ID without a row
		/// has no save name and stores 0, each with an error, and is not
		/// legacy, without one.
		/// </summary>
		public static string CheckUndefined()
		{
			List<string> errors = new List<string>();
			// Both ends of the table's integer range and beyond it.
			foreach (int integer in new[] { (int)BasePart.PartType.MAX, (int)BasePart.PartType.MAX + 1, -1, int.MaxValue, int.MinValue })
			{
				if (LegacyPartIds.ToId(integer) != ResourceId.None)
				{
					errors.Add($"ToId({integer}) is not None");
				}
			}
			// Numbers are not names: callers that accept them parse them.
			foreach (string name in new[] { BasePart.PartType.MAX.ToString(), "1", "balloon", null })
			{
				if (LegacyPartIds.FromSaveName(name) != ResourceId.None)
				{
					errors.Add($"FromSaveName({name ?? "null"}) is not None");
				}
			}
			// The enum overload, for the keys of MAX (part_MAX), gives the text
			// ToString() gave, without an error.
			foreach (BasePart.PartType value in new[] { BasePart.PartType.Unknown, BasePart.PartType.MAX, (BasePart.PartType)(-1), (BasePart.PartType)UndefinedPart })
			{
				if (LegacyPartIds.SaveName(value).ToString() != value.ToString())
				{
					errors.Add($"SaveName of the enum value {value} gives {LegacyPartIds.SaveName(value)}");
				}
			}
			ResourceId modPart = ResourceId.Parse("mod:part");
			if (LegacyPartIds.SaveName(modPart).ToString() != string.Empty)
			{
				errors.Add($"SaveName(mod:part) gives {LegacyPartIds.SaveName(modPart)}");
			}
			if (LegacyPartIds.ToInteger(modPart) != (int)BasePart.PartType.Unknown)
			{
				errors.Add($"ToInteger(mod:part) gives {LegacyPartIds.ToInteger(modPart)}");
			}
			if (LegacyPartIds.TryToLegacy(modPart, out BasePart.PartType type) || type != BasePart.PartType.Unknown)
			{
				errors.Add($"TryToLegacy(mod:part) gives {type}");
			}
			return Report(errors);
		}

		/// <summary>
		/// Every BasePart.PartType value, Unknown and MAX included, gives
		/// through both ToId overloads the ID of the row with its integer, found
		/// by a plain search of the rows, or None without one. MAX has no row,
		/// so it logs one error per overload, which the test expects.
		/// </summary>
		public static string CheckEveryPartType()
		{
			List<string> errors = new List<string>();
			foreach (BasePart.PartType member in Enum.GetValues(typeof(BasePart.PartType)))
			{
				ResourceId expected = ResourceId.None;
				foreach (LegacyPartIds.Row row in LegacyPartIds.InLegacyOrder)
				{
					if (row.Integer == (int)member)
					{
						expected = row.Id;
					}
				}
				if (LegacyPartIds.ToId(member) != expected || LegacyPartIds.ToId((int)member) != expected)
				{
					errors.Add($"ToId({member}) gives {LegacyPartIds.ToId(member)}, expected '{expected}'");
				}
			}
			return Report(errors);
		}

		/// <summary>
		/// PartIds has one field per row, named after the row's enum member
		/// (TNT is Tnt by the code style), holding the row's ID.
		/// </summary>
		public static string CheckPartIds()
		{
			List<string> errors = new List<string>();
			FieldInfo[] fields = typeof(PartIds).GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
			if (fields.Length != LegacyPartIds.InLegacyOrder.Count)
			{
				errors.Add($"PartIds has {fields.Length} fields, the table {LegacyPartIds.InLegacyOrder.Count} rows");
			}
			foreach (LegacyPartIds.Row row in LegacyPartIds.InLegacyOrder)
			{
				FieldInfo field = fields.FirstOrDefault(f => string.Equals(f.Name, row.SaveName, StringComparison.OrdinalIgnoreCase));
				if (field == null)
				{
					errors.Add($"PartIds has no field for {row.SaveName}");
				}
				else if (!(field.GetValue(null) is ResourceId id) || id != row.Id)
				{
					errors.Add($"PartIds.{field.Name} is {field.GetValue(null)}, the table says {row.Id}");
				}
			}
			return Report(errors);
		}

		/// <summary>The ID of a stored part integer, or an empty string (and an error) without one.</summary>
		public static string IdOf(int integer)
		{
			return LegacyPartIds.ToId(integer).ToString();
		}

		/// <summary>
		/// The legacy integer and save name of a part ID as a prefab stores it
		/// (BasePart.m_partId since I2-7a; empty is None), for tests that read
		/// it through the AssetDatabase.
		/// </summary>
		public static int IntegerOfId(string id)
		{
			return LegacyPartIds.ToInteger(StoredId(id));
		}

		public static string SaveNameOfId(string id)
		{
			return LegacyPartIds.SaveName(StoredId(id)).ToString();
		}

		private static ResourceId StoredId(string id)
		{
			return string.IsNullOrEmpty(id) ? ResourceId.None : ResourceId.Parse(id);
		}

		private static string Report(List<string> errors)
		{
			return errors.Count == 0 ? null : string.Join("\n", errors);
		}
	}
}
#endif
