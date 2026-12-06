using System.Collections;

namespace RiseAndSwine.Core
{
	// Decodes Resources/rawAppConfig.bytes the way the old MiniJSON pipeline did,
	// without its text round trip. Both passes use MonoOrderedTable, so they
	// enumerate in Unity 6.7 Mono's Hashtable order on every runtime. The first
	// pass (JsonValue.Read) inserts source-order members into that table. The
	// second pass walks the first pass's enumeration order and inserts the values
	// into a fresh table, which is the order the consumers saw after MiniJSON
	// encoded and re-parsed the selected section.
	internal static class AppConfigJson
	{
		// A section that is present but null still counts as found: the old pipeline
		// handed its consumer the text "null" in that case.
		internal static bool TryReadSection(string json, string section, out object value)
		{
			object root = JsonValue.Read(json);
			IDictionary table = root as IDictionary;
			if (table == null || !table.Contains(section))
			{
				value = null;
				return false;
			}
			value = RebuildInEnumerationOrder(table[section]);
			return true;
		}

		private static object RebuildInEnumerationOrder(object value)
		{
			IDictionary table = value as IDictionary;
			if (table != null)
			{
				var copy = new MonoOrderedTable();
				foreach (DictionaryEntry entry in table)
				{
					copy.Set((string)entry.Key, RebuildInEnumerationOrder(entry.Value));
				}
				return copy.ToOrderedDictionary();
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
}
