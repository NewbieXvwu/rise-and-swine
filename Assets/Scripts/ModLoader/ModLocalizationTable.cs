using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// What a mod's localization tables are checked against: the locales the game ships,
	/// the locale every new key must have, and the vanilla texts a mod may override.
	/// The game supplies them, so this assembly does not need to know the vanilla tables.
	/// </summary>
	public sealed class ModLocalizationRules
	{
		/// <param name="vanillaText">
		/// The vanilla text of a key in a locale, as the game shows it (falling back the
		/// way the game does), or null when the key is not a vanilla text ID.
		/// </param>
		public ModLocalizationRules(
			IReadOnlyCollection<string> supportedLocales,
			string fallbackLocale,
			Func<string, string, string> vanillaText)
		{
			if (supportedLocales == null)
			{
				throw new ArgumentNullException(nameof(supportedLocales));
			}
			if (string.IsNullOrEmpty(fallbackLocale))
			{
				throw new ArgumentException("A fallback locale is required.", nameof(fallbackLocale));
			}
			m_supportedLocales = new HashSet<string>(supportedLocales, StringComparer.Ordinal);
			if (!m_supportedLocales.Contains(fallbackLocale))
			{
				throw new ArgumentException("The fallback locale must be a supported locale.", nameof(fallbackLocale));
			}
			FallbackLocale = fallbackLocale;
			VanillaText = vanillaText ?? throw new ArgumentNullException(nameof(vanillaText));
		}

		private readonly HashSet<string> m_supportedLocales;

		/// <summary>Locale IDs a table file may be named after (<c>localization/&lt;locale&gt;.json</c>).</summary>
		public IReadOnlyCollection<string> SupportedLocales => m_supportedLocales;

		/// <summary>Locale whose text stands in for a new key in a locale the mod does not translate.</summary>
		public string FallbackLocale { get; }

		/// <summary>(key, locale) → the vanilla text the game shows, or null for a key that is not vanilla.</summary>
		public Func<string, string, string> VanillaText { get; }

		/// <summary>True when the key is a vanilla text ID, which a mod overrides by naming it.</summary>
		public bool IsVanillaKey(string key)
		{
			return VanillaText(key, FallbackLocale) != null;
		}

		/// <summary>True when <paramref name="locale" /> is one of <see cref="SupportedLocales" />.</summary>
		public bool IsSupportedLocale(string locale)
		{
			return m_supportedLocales.Contains(locale);
		}
	}

	/// <summary>
	/// One mod's validated localization tables: per locale, text IDs and their text.
	/// Keys that start with <c>&lt;mod id&gt;:</c> are the mod's own; any other key is a
	/// vanilla text ID the mod overrides.
	/// </summary>
	public sealed class ModLocalizationTable
	{
		internal ModLocalizationTable(
			string modId,
			IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> textsByLocale)
		{
			ModId = modId;
			TextsByLocale = textsByLocale;
		}

		/// <summary>The owning mod's ID.</summary>
		public string ModId { get; }

		/// <summary>Locale → (text ID → text), only for the locales the mod ships a file for.</summary>
		public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> TextsByLocale { get; }

		/// <summary>True when the mod ships no localization file.</summary>
		public bool IsEmpty => TextsByLocale.Count == 0;

		/// <summary>True when <paramref name="key" /> is one of this mod's own (prefixed) keys.</summary>
		public bool OwnsKey(string key)
		{
			return ModLocalizationLoader.HasModPrefix(key, ModId);
		}
	}

	/// <summary>
	/// Reads and validates <c>localization/&lt;locale&gt;.json</c> in a mod folder. Read-only:
	/// it runs in stage 1, before the session's save directory is decided.
	/// </summary>
	public static class ModLocalizationLoader
	{
		/// <summary>Folder inside the mod that holds the tables.</summary>
		public const string FolderName = "localization";

		/// <summary>Extension of a table file.</summary>
		public const string FileExtension = ".json";

		/// <summary>Maximum size of one table file in bytes (1 MiB).</summary>
		public const int MaxTableBytes = 1024 * 1024;

		/// <summary>Maximum length of the part of a mod key after <c>&lt;mod id&gt;:</c>.</summary>
		public const int MaxKeyNameLength = 128;

		// Tables are flat; the type check below rejects a nested value, this only bounds the parse.
		private const int MaxJsonDepth = 2;

		/// <summary>
		/// Loads the tables of <paramref name="modId" /> from <paramref name="modDirectoryPath" />.
		/// A mod without a <c>localization</c> folder gets an empty table. Every file is
		/// re-resolved inside the mod folder just before it is opened, so a folder swapped
		/// for a symbolic link after discovery is still refused.
		/// </summary>
		public static bool TryLoad(
			string modId,
			string modDirectoryPath,
			ModLocalizationRules rules,
			out ModLocalizationTable table,
			out string error)
		{
			table = null;
			if (rules == null)
			{
				throw new ArgumentNullException(nameof(rules));
			}

			if (!ModPathSafety.TryResolveInsideMod(modDirectoryPath, FolderName, out string folderPath, out _, out error))
			{
				return false;
			}
			if (File.Exists(folderPath))
			{
				error = "'" + FolderName + "' must be a folder of <locale>" + FileExtension + " files, not a file.";
				return false;
			}

			var texts = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
			if (!Directory.Exists(folderPath))
			{
				table = new ModLocalizationTable(modId, texts);
				error = null;
				return true;
			}

			string[] entries;
			try
			{
				entries = Directory.GetFileSystemEntries(folderPath);
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				error = "Cannot list '" + FolderName + "': " + ex.Message;
				return false;
			}
			// Sorted so the first error reported does not depend on the file system's order.
			Array.Sort(entries, StringComparer.Ordinal);

			for (int index = 0; index < entries.Length; index++)
			{
				string fileName = Path.GetFileName(entries[index]);
				string relativePath = FolderName + "/" + fileName;
				if (Directory.Exists(entries[index]))
				{
					error = "'" + relativePath + "' is a folder; '" + FolderName + "' may only hold <locale>" + FileExtension + " files.";
					return false;
				}
				if (!fileName.EndsWith(FileExtension, StringComparison.Ordinal))
				{
					error = "'" + relativePath + "' is not a <locale>" + FileExtension + " file.";
					return false;
				}
				string locale = fileName.Substring(0, fileName.Length - FileExtension.Length);
				if (!rules.IsSupportedLocale(locale))
				{
					error = "'" + relativePath + "' names an unsupported locale '" + locale + "' (supported: "
						+ string.Join(", ", SortedLocales(rules)) + ").";
					return false;
				}

				if (!ModPathSafety.TryResolveInsideMod(modDirectoryPath, relativePath, out string filePath, out _, out error))
				{
					return false;
				}
				if (!TryReadTableFile(modId, locale, filePath, relativePath, rules, out Dictionary<string, string> localeTexts, out error))
				{
					return false;
				}
				texts.Add(locale, localeTexts);
			}

			// A new key needs fallback text, or a locale the mod does not translate would show the raw ID.
			texts.TryGetValue(rules.FallbackLocale, out IReadOnlyDictionary<string, string> fallbackTexts);
			var loadedLocales = new List<string>(texts.Keys);
			loadedLocales.Sort(StringComparer.Ordinal);
			foreach (string locale in loadedLocales)
			{
				if (locale == rules.FallbackLocale)
				{
					continue;
				}
				foreach (string key in SortedKeys(texts[locale]))
				{
					if (HasModPrefix(key, modId) && (fallbackTexts == null || !fallbackTexts.ContainsKey(key)))
					{
						error = "Key '" + key + "' in '" + FolderName + "/" + locale + FileExtension
							+ "' is missing from '" + FolderName + "/" + rules.FallbackLocale + FileExtension
							+ "', which every new key needs.";
						return false;
					}
				}
			}

			table = new ModLocalizationTable(modId, texts);
			error = null;
			return true;
		}

		internal static bool HasModPrefix(string key, string modId)
		{
			return key != null
				&& key.Length > modId.Length + 1
				&& key[modId.Length] == ':'
				&& key.StartsWith(modId, StringComparison.Ordinal);
		}

		private static bool TryReadTableFile(
			string modId,
			string locale,
			string filePath,
			string relativePath,
			ModLocalizationRules rules,
			out Dictionary<string, string> texts,
			out string error)
		{
			texts = null;
			if (!ModJsonReader.TryReadBoundedUtf8File(filePath, MaxTableBytes, "Localization table", out string json, out _, out error))
			{
				return false;
			}
			if (!ModJsonReader.TryParseBoundedObject(json, MaxTableBytes, MaxJsonDepth, "Localization table", out JObject root, out _, out string parseError))
			{
				error = "'" + relativePath + "' is not a flat JSON object of strings: " + parseError;
				return false;
			}

			texts = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (JProperty property in root.Properties())
			{
				string key = property.Name;
				if (property.Value.Type != JTokenType.String)
				{
					error = "Key '" + key + "' in '" + relativePath + "' must map to a string, not " + property.Value.Type + ".";
					return false;
				}
				string text = (string)property.Value;
				if (string.IsNullOrEmpty(text))
				{
					// The game shows the raw ID for empty text, so an empty entry is always a mistake.
					error = "Key '" + key + "' in '" + relativePath + "' has empty text.";
					return false;
				}
				if (!TryValidateKey(modId, key, rules, out string keyError))
				{
					error = keyError + " (in '" + relativePath + "')";
					return false;
				}
				if (!HasModPrefix(key, modId) && !TryValidateOverrideFormat(key, text, rules.VanillaText(key, locale), out string formatError))
				{
					error = formatError + " (in '" + relativePath + "')";
					return false;
				}
				texts.Add(key, text);
			}
			error = null;
			return true;
		}

		// The game passes some vanilla texts to string.Format (RefreshLocalizer gets its
		// text ID from prefab data, so code alone cannot say which). Any vanilla text that
		// is a well-formed format string is treated as one: its override must be well formed
		// too and use exactly the same argument indices, or a countdown or price label
		// would throw where vanilla does not. A vanilla text that is not well formed can
		// never be a format string, so its override is free.
		private static bool TryValidateOverrideFormat(string key, string text, string vanillaText, out string error)
		{
			if (vanillaText == null || !ModCompositeFormat.TryGetIndices(vanillaText, out SortedSet<int> vanillaIndices))
			{
				error = null;
				return true;
			}
			if (ModCompositeFormat.TryGetIndices(text, out SortedSet<int> indices) && indices.SetEquals(vanillaIndices))
			{
				error = null;
				return true;
			}
			error = "Key '" + key + "' must keep the vanilla text's placeholders ("
				+ (vanillaIndices.Count == 0 ? "none" : "{" + string.Join("}, {", vanillaIndices) + "}")
				+ ") and be a valid format string, writing a literal brace as '{{' or '}}': the game may pass it to string.Format";
			return false;
		}

		private static bool TryValidateKey(string modId, string key, ModLocalizationRules rules, out string error)
		{
			if (key.IndexOf(':') < 0)
			{
				if (rules.IsVanillaKey(key))
				{
					error = null;
					return true;
				}
				error = "Key '" + key + "' is neither a vanilla text ID nor prefixed with '" + modId + ":'";
				return false;
			}
			if (key == modId + ":")
			{
				error = "Key '" + key + "' has no name after '" + modId + ":'";
				return false;
			}
			if (!HasModPrefix(key, modId))
			{
				error = "Key '" + key + "' belongs to another namespace; a mod may only add keys prefixed with '" + modId + ":'";
				return false;
			}
			string name = key.Substring(modId.Length + 1);
			if (name.Length > MaxKeyNameLength)
			{
				error = "Key '" + key + "' is longer than " + MaxKeyNameLength + " characters after '" + modId + ":'";
				return false;
			}
			for (int index = 0; index < name.Length; index++)
			{
				char c = name[index];
				bool allowed = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '-';
				if (!allowed)
				{
					error = "Key '" + key + "' may only use letters, digits, '_', '.' and '-' after '" + modId + ":'";
					return false;
				}
			}
			error = null;
			return true;
		}

		private static List<string> SortedLocales(ModLocalizationRules rules)
		{
			var locales = new List<string>(rules.SupportedLocales);
			locales.Sort(StringComparer.Ordinal);
			return locales;
		}

		private static List<string> SortedKeys(IReadOnlyDictionary<string, string> texts)
		{
			var keys = new List<string>(texts.Keys);
			keys.Sort(StringComparer.Ordinal);
			return keys;
		}
	}
}
