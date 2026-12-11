using System;
using System.Collections.Generic;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// The published mod localization tables of one session, in load order. The game lays
	/// <see cref="GetEntries" /> over its vanilla texts each time it builds a locale.
	/// </summary>
	public sealed class ModLocalizationOverlay
	{
		private readonly List<ModLocalizationTable> m_tables = new List<ModLocalizationTable>();
		private readonly Dictionary<string, string> m_overrideOwners = new Dictionary<string, string>(StringComparer.Ordinal);
		private readonly List<string> m_warnings = new List<string>();

		public ModLocalizationOverlay(string fallbackLocale)
		{
			if (string.IsNullOrEmpty(fallbackLocale))
			{
				throw new ArgumentException("A fallback locale is required.", nameof(fallbackLocale));
			}
			FallbackLocale = fallbackLocale;
		}

		/// <summary>Locale whose text stands in for a new key the active locale lacks.</summary>
		public string FallbackLocale { get; }

		/// <summary>True when no published table has any text.</summary>
		public bool IsEmpty => m_tables.Count == 0;

		/// <summary>One warning per vanilla text that two mods override in the same locale.</summary>
		public IReadOnlyList<string> Warnings => m_warnings;

		/// <summary>
		/// Appends <paramref name="table" />; call in load order. When an earlier mod already
		/// overrides the same vanilla text in the same locale, this one wins and a warning
		/// is returned (and kept in <see cref="Warnings" />).
		/// </summary>
		public IReadOnlyList<string> Add(ModLocalizationTable table)
		{
			if (table == null)
			{
				throw new ArgumentNullException(nameof(table));
			}
			var added = new List<string>();
			if (table.IsEmpty)
			{
				return added;
			}

			var locales = new List<string>(table.TextsByLocale.Keys);
			locales.Sort(StringComparer.Ordinal);
			foreach (string locale in locales)
			{
				var keys = new List<string>(table.TextsByLocale[locale].Keys);
				keys.Sort(StringComparer.Ordinal);
				foreach (string key in keys)
				{
					if (table.OwnsKey(key))
					{
						continue;
					}
					string ownerKey = locale + "\n" + key;
					// The first mod to override a key has no earlier owner.
					if (m_overrideOwners.TryGetValue(ownerKey, out string previousOwner) && previousOwner != table.ModId)
					{
						added.Add("Mods '" + previousOwner + "' and '" + table.ModId + "' both override '" + key + "' in "
							+ locale + "; '" + table.ModId + "' loads later and wins.");
					}
					m_overrideOwners[ownerKey] = table.ModId;
				}
			}
			m_tables.Add(table);
			m_warnings.AddRange(added);
			return added;
		}

		/// <summary>
		/// The text IDs and texts to lay over the vanilla texts of <paramref name="locale" />.
		/// A mod's own key uses its text in that locale, or else its fallback-locale text.
		/// A vanilla override applies only in the locales the mod translates: falling back
		/// would replace a vanilla translation with the mod's fallback-locale text.
		/// </summary>
		public IReadOnlyDictionary<string, string> GetEntries(string locale)
		{
			var entries = new Dictionary<string, string>(StringComparer.Ordinal);
			for (int index = 0; index < m_tables.Count; index++)
			{
				ModLocalizationTable table = m_tables[index];
				// A mod need not translate every locale, nor have fallback-locale texts.
				table.TextsByLocale.TryGetValue(locale ?? string.Empty, out IReadOnlyDictionary<string, string> localeTexts);
				// A mod without fallback-locale texts has no own keys to add here.
				if (locale != FallbackLocale && table.TextsByLocale.TryGetValue(FallbackLocale, out IReadOnlyDictionary<string, string> fallbackTexts))
				{
					foreach (KeyValuePair<string, string> entry in fallbackTexts)
					{
						if (table.OwnsKey(entry.Key))
						{
							entries[entry.Key] = entry.Value;
						}
					}
				}
				if (localeTexts != null)
				{
					foreach (KeyValuePair<string, string> entry in localeTexts)
					{
						entries[entry.Key] = entry.Value;
					}
				}
			}
			return entries;
		}
	}
}
