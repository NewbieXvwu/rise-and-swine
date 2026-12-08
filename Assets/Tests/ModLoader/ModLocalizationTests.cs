using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using RiseAndSwine.ModLoader;

namespace RiseAndSwine.ModLoaderTests
{
	/// <summary>
	/// EditMode tests for mod localization tables: <see cref="ModLocalizationLoader" />
	/// accepts only flat <c>localization/&lt;locale&gt;.json</c> tables of the mod's own keys
	/// and vanilla overrides, and <see cref="ModLocalizationOverlay" /> lays them over the
	/// vanilla texts with the fallback and load-order rules of the mod loader note.
	/// </summary>
	public sealed class ModLocalizationTests
	{
		private const string ModId = "slice";
		private const string Fallback = "en-EN";
		private static readonly string[] s_locales = { "en-EN", "fr-FR", "de-DE" };
		// key → locale → vanilla text; a locale without an entry falls back to en-EN, as in the game.
		private static readonly Dictionary<string, Dictionary<string, string>> s_vanillaTexts = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal)
		{
			{ "MI_LOADING", new Dictionary<string, string> { { "en-EN", "Loading..." }, { "fr-FR", "Chargement..." } } },
			{ "TEXT_OK", new Dictionary<string, string> { { "en-EN", "OK" } } },
			{ "RESET_IN", new Dictionary<string, string> { { "en-EN", "Resets in {0}" }, { "de-DE", "{0} bis zum Reset" } } },
			{ "BRACE_TEXT", new Dictionary<string, string> { { "en-EN", "a { b" } } },
		};

		private ModLoaderTestTempDir m_temp;

		[SetUp]
		public void SetUp()
		{
			m_temp = new ModLoaderTestTempDir();
		}

		[TearDown]
		public void TearDown()
		{
			if (m_temp != null)
			{
				m_temp.Dispose();
				m_temp = null;
			}
		}

		[Test]
		public void ModWithoutLocalizationFolderLoadsAnEmptyTable()
		{
			string modDir = ModDirectory();
			Directory.CreateDirectory(modDir);

			Assert.That(TryLoad(out ModLocalizationTable table, out string error), Is.True, error);
			Assert.That(table.IsEmpty, Is.True);
			Assert.That(table.ModId, Is.EqualTo(ModId));
		}

		[Test]
		public void ValidTablesLoadNewKeysAndVanillaOverrides()
		{
			WriteTable("en-EN", "{\"slice:greeting\": \"Hello\", \"MI_LOADING\": \"Loading the slice...\"}");
			WriteTable("fr-FR", "{\"slice:greeting\": \"Bonjour\"}");

			Assert.That(TryLoad(out ModLocalizationTable table, out string error), Is.True, error);
			Assert.That(table.TextsByLocale.Keys, Is.EquivalentTo(new[] { "en-EN", "fr-FR" }));
			Assert.That(table.TextsByLocale["en-EN"]["slice:greeting"], Is.EqualTo("Hello"));
			Assert.That(table.TextsByLocale["en-EN"]["MI_LOADING"], Is.EqualTo("Loading the slice..."));
			Assert.That(table.TextsByLocale["fr-FR"]["slice:greeting"], Is.EqualTo("Bonjour"));
			Assert.That(table.OwnsKey("slice:greeting"), Is.True);
			Assert.That(table.OwnsKey("MI_LOADING"), Is.False);
		}

		[Test]
		public void TableWithUtf8BomLoads()
		{
			byte[] bom = { 0xEF, 0xBB, 0xBF };
			byte[] body = Encoding.UTF8.GetBytes("{\"slice:greeting\": \"Hello\"}");
			var bytes = new byte[bom.Length + body.Length];
			bom.CopyTo(bytes, 0);
			body.CopyTo(bytes, bom.Length);
			WriteTableBytes("en-EN", bytes);

			Assert.That(TryLoad(out _, out string error), Is.True, error);
		}

		[TestCase("xx-XX.json", "unsupported locale 'xx-XX'")]
		[TestCase("EN-en.json", "unsupported locale 'EN-en'")]
		[TestCase("readme.txt", "is not a <locale>.json file")]
		public void UnexpectedFileInLocalizationFolderFails(string fileName, string expected)
		{
			m_temp.WriteFile(Path.Combine("mods", ModId, ModLocalizationLoader.FolderName, fileName), "{}");

			AssertLoadFails(expected);
		}

		[Test]
		public void FolderInsideLocalizationFolderFails()
		{
			Directory.CreateDirectory(Path.Combine(ModDirectory(), ModLocalizationLoader.FolderName, "en-EN.json"));

			AssertLoadFails("is a folder");
		}

		[Test]
		public void LocalizationThatIsAFileFails()
		{
			m_temp.WriteFile(Path.Combine("mods", ModId, ModLocalizationLoader.FolderName), "{}");

			AssertLoadFails("must be a folder");
		}

		[TestCase("{\"slice:greeting\": 3}", "must map to a string")]
		[TestCase("{\"slice:greeting\": null}", "must map to a string")]
		[TestCase("{\"slice:greeting\": [\"a\"]}", "must map to a string")]
		[TestCase("{\"slice:greeting\": {\"a\": \"b\"}}", "must map to a string")]
		[TestCase("{\"slice:greeting\": {\"a\": {\"b\": \"c\"}}}", "not a flat JSON object")]
		[TestCase("[\"slice:greeting\"]", "not a flat JSON object")]
		[TestCase("{\"slice:greeting\": \"a\", \"slice:greeting\": \"b\"}", "not a flat JSON object")]
		[TestCase("{\"slice:greeting\": \"\"}", "has empty text")]
		[TestCase("{\"GREETING\": \"a\"}", "neither a vanilla text ID nor prefixed with 'slice:'")]
		[TestCase("{\"mi_loading\": \"a\"}", "neither a vanilla text ID nor prefixed with 'slice:'")]
		[TestCase("{\"other:greeting\": \"a\"}", "belongs to another namespace")]
		[TestCase("{\"slicer:greeting\": \"a\"}", "belongs to another namespace")]
		[TestCase("{\"rs:MI_LOADING\": \"a\"}", "belongs to another namespace")]
		[TestCase("{\"slice:\": \"a\"}", "has no name after 'slice:'")]
		[TestCase("{\"slice:has space\": \"a\"}", "may only use letters")]
		[TestCase("{\"slice:a:b\": \"a\"}", "may only use letters")]
		public void InvalidFallbackTableFails(string json, string expected)
		{
			WriteTable("en-EN", json);

			AssertLoadFails(expected);
		}

		[Test]
		public void OverlongKeyNameFails()
		{
			WriteTable("en-EN", "{\"slice:" + new string('a', ModLocalizationLoader.MaxKeyNameLength + 1) + "\": \"a\"}");

			AssertLoadFails("is longer than");
		}

		[Test]
		public void InvalidUtf8TableFails()
		{
			WriteTableBytes("en-EN", new byte[] { (byte)'{', (byte)'"', 0xC3, 0x28, (byte)'"', (byte)':', (byte)'"', (byte)'a', (byte)'"', (byte)'}' });

			AssertLoadFails("not valid UTF-8");
		}

		[Test]
		public void OversizedTableFails()
		{
			var json = new StringBuilder("{\"slice:big\": \"");
			json.Append('a', ModLocalizationLoader.MaxTableBytes);
			json.Append("\"}");
			WriteTable("en-EN", json.ToString());

			AssertLoadFails("exceeds maximum size");
		}

		[Test]
		public void NewKeyMissingFromFallbackLocaleFails()
		{
			WriteTable("en-EN", "{\"slice:greeting\": \"Hello\"}");
			WriteTable("fr-FR", "{\"slice:greeting\": \"Bonjour\", \"slice:farewell\": \"Au revoir\"}");

			AssertLoadFails("'slice:farewell' in 'localization/fr-FR.json' is missing from 'localization/en-EN.json'");
		}

		[Test]
		public void TranslatedOverrideWithoutFallbackTableLoads()
		{
			// A translation mod only touches vanilla text, so it needs no fallback table.
			WriteTable("fr-FR", "{\"MI_LOADING\": \"Chargement...\"}");

			Assert.That(TryLoad(out ModLocalizationTable table, out string error), Is.True, error);
			Assert.That(table.TextsByLocale.Keys, Is.EquivalentTo(new[] { "fr-FR" }));
		}

		[Test]
		public void FirstErrorDoesNotDependOnFileOrder()
		{
			WriteTable("fr-FR", "{\"slice:x\": 1}");
			WriteTable("de-DE", "{\"slice:x\": 2}");

			AssertLoadFails("localization/de-DE.json");
		}

		[Test]
		public void SymlinkedTableFileFails()
		{
			string outside = m_temp.WriteFile("outside.json", "{\"slice:greeting\": \"Hello\"}");
			Directory.CreateDirectory(Path.Combine(ModDirectory(), ModLocalizationLoader.FolderName));
			m_temp.CreateSymlink(Path.Combine("mods", ModId, ModLocalizationLoader.FolderName, "en-EN.json"), outside, isDirectory: false);

			AssertLoadFails("Symbolic links are not allowed");
		}

		[Test]
		public void SymlinkedLocalizationFolderFails()
		{
			string outsideDir = Path.Combine(m_temp.RootPath, "outside");
			Directory.CreateDirectory(outsideDir);
			File.WriteAllText(Path.Combine(outsideDir, "en-EN.json"), "{\"slice:greeting\": \"Hello\"}");
			Directory.CreateDirectory(ModDirectory());
			m_temp.CreateSymlink(Path.Combine("mods", ModId, ModLocalizationLoader.FolderName), outsideDir, isDirectory: true);

			AssertLoadFails("Symbolic links are not allowed");
		}

		[Test]
		public void OverlayUsesFallbackTextOnlyForTheModsOwnKeys()
		{
			var overlay = new ModLocalizationOverlay(Fallback);
			overlay.Add(Table(ModId,
				("en-EN", "slice:greeting", "Hello"),
				("en-EN", "slice:farewell", "Bye"),
				("en-EN", "MI_LOADING", "Loading the slice..."),
				("fr-FR", "slice:greeting", "Bonjour"),
				("fr-FR", "TEXT_OK", "D'accord")));

			Assert.That(overlay.GetEntries("en-EN"), Is.EquivalentTo(new Dictionary<string, string>
			{
				{ "slice:greeting", "Hello" },
				{ "slice:farewell", "Bye" },
				{ "MI_LOADING", "Loading the slice..." },
			}));
			// fr-FR keeps its vanilla MI_LOADING: the override is not translated.
			Assert.That(overlay.GetEntries("fr-FR"), Is.EquivalentTo(new Dictionary<string, string>
			{
				{ "slice:greeting", "Bonjour" },
				{ "slice:farewell", "Bye" },
				{ "TEXT_OK", "D'accord" },
			}));
			// A locale the game can detect but does not ship still gets the mod's own keys.
			Assert.That(overlay.GetEntries("pl-PL"), Is.EquivalentTo(new Dictionary<string, string>
			{
				{ "slice:greeting", "Hello" },
				{ "slice:farewell", "Bye" },
			}));
			Assert.That(overlay.Warnings, Is.Empty);
		}

		[Test]
		public void LaterModWinsAnOverrideConflictWithAWarning()
		{
			var overlay = new ModLocalizationOverlay(Fallback);
			IReadOnlyList<string> first = overlay.Add(Table("alpha", ("en-EN", "MI_LOADING", "Alpha"), ("fr-FR", "MI_LOADING", "Alpha FR")));
			IReadOnlyList<string> second = overlay.Add(Table("beta", ("en-EN", "MI_LOADING", "Beta")));

			Assert.That(first, Is.Empty);
			Assert.That(second, Has.Count.EqualTo(1));
			Assert.That(second[0], Does.Contain("'alpha' and 'beta' both override 'MI_LOADING' in en-EN"));
			Assert.That(overlay.Warnings, Is.EqualTo(second));
			Assert.That(overlay.GetEntries("en-EN")["MI_LOADING"], Is.EqualTo("Beta"));
			// beta does not translate it, so alpha's French text stays.
			Assert.That(overlay.GetEntries("fr-FR")["MI_LOADING"], Is.EqualTo("Alpha FR"));
		}

		[Test]
		public void EmptyOverlayHasNoEntries()
		{
			var overlay = new ModLocalizationOverlay(Fallback);
			overlay.Add(Table(ModId));

			Assert.That(overlay.IsEmpty, Is.True);
			Assert.That(overlay.GetEntries("en-EN"), Is.Empty);
		}

		[Test]
		public void RulesRejectAFallbackOutsideTheSupportedLocales()
		{
			Assert.Throws<ArgumentException>(() => new ModLocalizationRules(new[] { "fr-FR" }, "en-EN", (key, locale) => null));
		}

		[TestCase("en-EN", "RESET_IN", "{0} left", true)]
		[TestCase("en-EN", "RESET_IN", "Resets {{soon}} in {0}", true)]
		[TestCase("en-EN", "RESET_IN", "Resets in {0,5:mm}", true)]
		[TestCase("en-EN", "RESET_IN", "Resets in {1}", false)]
		[TestCase("en-EN", "RESET_IN", "Resets in {0} {1}", false)]
		[TestCase("en-EN", "RESET_IN", "Resets soon", false)]
		[TestCase("en-EN", "RESET_IN", "Resets in {0", false)]
		[TestCase("en-EN", "RESET_IN", "Resets in {0}}", false)]
		[TestCase("en-EN", "RESET_IN", "Resets in { 0}", false)]
		[TestCase("en-EN", "RESET_IN", "Resets in {0:{x}}", false)]
		[TestCase("en-EN", "MI_LOADING", "Loading {", false)]
		[TestCase("en-EN", "MI_LOADING", "Loading {0}", false)]
		[TestCase("en-EN", "MI_LOADING", "Loading {{", true)]
		[TestCase("en-EN", "BRACE_TEXT", "x { y", true)]
		[TestCase("de-DE", "RESET_IN", "Noch {0}", true)]
		[TestCase("fr-FR", "RESET_IN", "Encore {1}", false)]
		public void VanillaOverrideKeepsTheVanillaFormatPlaceholders(string locale, string key, string text, bool valid)
		{
			// fr-FR has no RESET_IN text, so it is checked against the en-EN text the game falls back to.
			WriteTable(locale, "{\"" + key + "\": \"" + text + "\"}");

			if (valid)
			{
				Assert.That(TryLoad(out _, out string error), Is.True, error);
			}
			else
			{
				AssertLoadFails("must keep the vanilla text's placeholders");
			}
		}

		private static string VanillaText(string key, string locale)
		{
			if (!s_vanillaTexts.TryGetValue(key, out Dictionary<string, string> byLocale))
			{
				return null;
			}
			return byLocale.TryGetValue(locale, out string text) ? text : byLocale["en-EN"];
		}

		private string ModDirectory()
		{
			return Path.Combine(m_temp.ModsPath, ModId);
		}

		private void WriteTable(string locale, string json)
		{
			m_temp.WriteFile(Path.Combine("mods", ModId, ModLocalizationLoader.FolderName, locale + ".json"), json);
		}

		private void WriteTableBytes(string locale, byte[] bytes)
		{
			string folder = Path.Combine(ModDirectory(), ModLocalizationLoader.FolderName);
			Directory.CreateDirectory(folder);
			File.WriteAllBytes(Path.Combine(folder, locale + ".json"), bytes);
		}

		private bool TryLoad(out ModLocalizationTable table, out string error)
		{
			var rules = new ModLocalizationRules(s_locales, Fallback, VanillaText);
			return ModLocalizationLoader.TryLoad(ModId, ModDirectory(), rules, out table, out error);
		}

		private void AssertLoadFails(string expected)
		{
			Assert.That(TryLoad(out ModLocalizationTable table, out string error), Is.False);
			Assert.That(table, Is.Null);
			Assert.That(error, Does.Contain(expected));
		}

		private static ModLocalizationTable Table(string modId, params (string Locale, string Key, string Text)[] entries)
		{
			var texts = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
			foreach ((string locale, string key, string text) in entries)
			{
				if (!texts.TryGetValue(locale, out Dictionary<string, string> localeTexts))
				{
					localeTexts = new Dictionary<string, string>(StringComparer.Ordinal);
					texts.Add(locale, localeTexts);
				}
				localeTexts.Add(key, text);
			}
			var readOnly = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
			foreach (KeyValuePair<string, Dictionary<string, string>> entry in texts)
			{
				readOnly.Add(entry.Key, entry.Value);
			}
			return new ModLocalizationTable(modId, readOnly);
		}
	}
}
