using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using RiseAndSwine.Core;
using RiseAndSwine.ModLoader;
using RiseAndSwine.Saves;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Localization
{
	public class Localizer : Singleton<Localizer>
	{
		public Font LanguageFont
		{
			get
			{
				return languageSpecificFont;
			}
		}

		public Font EnglishFont
		{
			get
			{
				return englishFont;
			}
		}

		public string CurrentLocale
		{
			get
			{
				return currentLocale;
			}
		}

		public static XDocument LoadLocalizationFile()
		{
			TextAsset textAsset = Resources.Load<TextAsset>("Localization/localization_data");
			return XDocument.Parse(textAsset.text);
		}

		private void Awake()
		{
			SetAsPersistant();
			currentLocale = DetectLocale();
			PopulateTranslations(currentLocale);
			localizationDataInitalized = true;
		}

		// Locales the player can choose from in the settings panel.
		public string[] SelectableLocales
		{
			get
			{
				if (m_allowedLocales != null && m_allowedLocales.Length > 0)
				{
					return m_allowedLocales;
				}
				return SupportedLocaleIds();
			}
		}

		// The locale whose text every other locale falls back to.
		public const string FallbackLocale = "en-EN";

		// The locales the game ships text for. A new array each call, as callers may change it.
		public static string[] SupportedLocaleIds()
		{
			return new string[] { "en-EN", "fr-FR", "it-IT", "de-DE", "es-ES", "zh-CN", "zh-TW", "ja-JP" };
		}

		// Every vanilla text by ID and then locale, for checking a mod's localization
		// tables before they are published. Like PopulateTranslations, the first entry
		// of a repeated ID wins.
		public static Dictionary<string, Dictionary<string, string>> ReadVanillaTexts()
		{
			Dictionary<string, Dictionary<string, string>> texts = new Dictionary<string, Dictionary<string, string>>(System.StringComparer.Ordinal);
			foreach (XElement text in LoadLocalizationFile().Element("texts").Elements("text"))
			{
				string textId = text.Element("text_id").Value;
				if (texts.ContainsKey(textId))
				{
					continue;
				}
				Dictionary<string, string> byLocale = new Dictionary<string, string>(System.StringComparer.Ordinal);
				foreach (XElement element in text.Elements())
				{
					byLocale[element.Name.LocalName] = element.Value;
				}
				texts.Add(textId, byLocale);
			}
			return texts;
		}

		// The vanilla text the game shows for a key in a locale, falling back to en-EN as
		// PopulateTranslations does, or null when the key is not a vanilla text ID.
		public static string VanillaText(Dictionary<string, Dictionary<string, string>> texts, string textId, string localeId)
		{
			// Not a vanilla text ID: the caller asks to tell vanilla keys from mod keys.
			if (!texts.TryGetValue(textId, out Dictionary<string, string> byLocale))
			{
				return null;
			}
			// An untranslated locale falls back to en-EN below.
			if (byLocale.TryGetValue(localeId, out string text))
			{
				return text;
			}
			// No en-EN text either: empty, as PopulateTranslations has it.
			return byLocale.TryGetValue(FallbackLocale, out string fallback) ? fallback : string.Empty;
		}

		// Empty string = follow the system language.
		public static string LocaleOverride
		{
			get
			{
				return (!UserSettings.IsReady) ? string.Empty : UserSettings.GetString(SettingsKeys.LocaleOverride, string.Empty);
			}
		}

		// Manual language selection, persisted in UserSettings. Pass an empty string
		// to go back to following the system language.
		public void SetLocaleOverride(string localeId)
		{
			if (UserSettings.IsReady)
			{
				UserSettings.SetString(SettingsKeys.LocaleOverride, localeId ?? string.Empty);
			}
			ApplyLocaleOverride();
		}

		// Called once UserSettings is available (it may load after this singleton).
		public void ApplyLocaleOverride()
		{
			if (localizationDataInitalized && DetectLocale() != currentLocale)
			{
				RefreshLocalization();
			}
		}

		private bool IsSelectableLocale(string localeId)
		{
			foreach (string a in SelectableLocales)
			{
				if (a == localeId)
				{
					return true;
				}
			}
			return false;
		}

		private string DetectLocale()
		{
			string localeOverride = LocaleOverride;
			if (!string.IsNullOrEmpty(localeOverride) && IsSelectableLocale(localeOverride))
			{
				return localeOverride;
			}
			string localeId = "en-EN";
			if (Application.systemLanguage == SystemLanguage.Japanese)
			{
				localeId = "ja-JP";
			}
			SystemLanguage systemLanguage = Application.systemLanguage;
			switch (systemLanguage)
			{
				case SystemLanguage.Polish:
					localeId = "pl-PL";
					break;
				case SystemLanguage.Portuguese:
					localeId = "pt-PT";
					break;
				default:
					if (systemLanguage != SystemLanguage.French)
					{
						if (systemLanguage != SystemLanguage.German)
						{
							if (systemLanguage != SystemLanguage.Italian)
							{
								if (systemLanguage != SystemLanguage.Japanese)
								{
									if (systemLanguage != SystemLanguage.ChineseSimplified && systemLanguage != SystemLanguage.ChineseTraditional)
									{
										if (systemLanguage == SystemLanguage.Arabic)
										{
											localeId = "ar-AR";
											break;
										}
										if (systemLanguage != SystemLanguage.Chinese)
										{
											if (systemLanguage != SystemLanguage.English)
											{
												localeId = "en-EN";
												break;
											}
											localeId = "en-EN";
											break;
										}
									}
									localeId = "zh-CN";
								}
								else
								{
									localeId = "ja-JP";
								}
							}
							else
							{
								localeId = "it-IT";
							}
						}
						else
						{
							localeId = "de-DE";
						}
					}
					else
					{
						localeId = "fr-FR";
					}
					break;
				case SystemLanguage.Russian:
					localeId = "ru-RU";
					break;
				case SystemLanguage.Spanish:
					localeId = "es-ES";
					break;
			}
			if (m_allowedLocales != null && m_allowedLocales.Length > 0)
			{
				foreach (string x in m_allowedLocales)
				{
					if (x == localeId)
					{
						return localeId;
					}
				}
				return "en-EN";
			}
			return localeId;
		}

		public Font GetFont(string localeName)
		{
			return (!(localeName == "en-EN")) ? Singleton<Localizer>.Instance.LanguageFont : Singleton<Localizer>.Instance.EnglishFont;
		}

		// The TextMeshPro version of GetFont's font, for world text that has been
		// converted from TextMesh. It sits next to the legacy font as
		// "<font name> SDF" (see WorldTextFontBuilder) and is loaded on first use.
		public TMP_FontAsset GetTextFont(string localeName)
		{
			if (localeName == "en-EN")
			{
				if (englishTextFont == null && englishFont != null)
				{
					englishTextFont = LoadTextFont(englishFontName);
				}
				return englishTextFont;
			}
			if (languageTextFont == null && languageSpecificFont != null)
			{
				languageTextFont = LoadTextFont(languageFontName);
			}
			return languageTextFont;
		}

		public static string TextFontResourcePath(string fontName)
		{
			return "Localization/Fonts/" + fontName + " SDF";
		}

		private static TMP_FontAsset LoadTextFont(string fontName)
		{
			TMP_FontAsset fontAsset = Resources.Load<TMP_FontAsset>(TextFontResourcePath(fontName));
			if (fontAsset == null)
			{
				Debug.LogError("No TextMeshPro font asset for the locale font " + fontName + " at Resources/" + TextFontResourcePath(fontName));
			}
			return fontAsset;
		}

		public LocaleParameters Resolve(string textId, string localeName = null)
		{
			Dictionary<string, LocaleParameters> dictionary = (!(localeName == "en-EN")) ? activeTranslations : englishTranslations;
			if (!dictionary.ContainsKey(textId) || dictionary[textId].translation == string.Empty)
			{
				LocaleParameters localeParameters = new LocaleParameters();
				localeParameters.translation = textId;
				return localeParameters;
			}
			return dictionary[textId];
		}

		private bool LoadFont(string fontName)
		{
			if (fontName != "default")
			{
				languageSpecificFont = (Font)Resources.Load("Localization/Fonts/" + fontName, typeof(Font));
				languageFontName = fontName;
				languageTextFont = null;
				return languageSpecificFont;
			}
			return true;
		}

		private void PopulateTranslations(string localeId)
		{
			bool fillEnglish = englishTranslations == null;
			if (fillEnglish)
			{
				englishTranslations = new Dictionary<string, LocaleParameters>();
			}
			XDocument xdocument = LoadLocalizationFile();
			XElement xelement = null;
			foreach (XElement lang in xdocument.Element("texts").Elements("languages").Descendants())
			{
				if (lang.Name == localeId)
				{
					xelement = lang;
					break;
				}
			}
			if (xelement != null)
			{
				XElement xelement2 = xelement.Element("font");
				if (xelement2 != null)
				{
					LoadFont(xelement2.Value);
				}
			}
			if (englishFont == null)
			{
				XElement xelement3 = null;
				foreach (XElement lang in xdocument.Element("texts").Elements("languages").Descendants())
				{
					if (lang.Name == "en-EN")
					{
						xelement3 = lang;
						break;
					}
				}
				if (xelement3 != null)
				{
					XElement xelement4 = xelement3.Element("font");
					if (xelement4 != null)
					{
						englishFont = (Font)Resources.Load("Localization/Fonts/" + xelement4.Value, typeof(Font));
						englishFontName = xelement4.Value;
					}
				}
			}
			CjkFontFallback.ApplyToLoadedFonts(localeId);
			foreach (XElement xelement5 in xdocument.Element("texts").Elements("text"))
			{
				string value = xelement5.Element("text_id").Value;
				XElement xelement6 = xelement5.Element(localeId);
				if (xelement6 == null)
				{
					xelement6 = xelement5.Element("en-EN");
				}
				if (!activeTranslations.ContainsKey(value))
				{
					activeTranslations.Add(value, FormulateTranslation(xelement6));
					if (fillEnglish)
					{
						xelement6 = xelement5.Element("en-EN");
						englishTranslations.Add(value, FormulateTranslation(xelement6));
					}
				}
			}
			ApplyModTexts(activeTranslations, localeId);
			if (fillEnglish)
			{
				ApplyModTexts(englishTranslations, FallbackLocale);
			}
		}

		// Mod texts go over the vanilla ones, so a mod can add keys and override vanilla
		// text. An override keeps the vanilla entry's size and spacing factors, which tune
		// the layout the text sits in. Outside a mod session nothing is published.
		private static void ApplyModTexts(Dictionary<string, LocaleParameters> translations, string localeId)
		{
			ModLocalizationOverlay overlay = ModLocalization.Published;
			if (overlay == null)
			{
				return;
			}
			foreach (KeyValuePair<string, string> entry in overlay.GetEntries(localeId))
			{
				LocaleParameters localeParameters = new LocaleParameters();
				localeParameters.translation = entry.Value;
				// A mod's own key has no vanilla entry and keeps the default factors.
				if (translations.TryGetValue(entry.Key, out LocaleParameters vanilla))
				{
					localeParameters.characterSizeFactor = vanilla.characterSizeFactor;
					localeParameters.lineSpacingFactor = vanilla.lineSpacingFactor;
				}
				translations[entry.Key] = localeParameters;
			}
		}

		private LocaleParameters FormulateTranslation(XElement xn)
		{
			LocaleParameters localeParameters = new LocaleParameters();
			localeParameters.translation = xn.Value;
			XAttribute xattribute = xn.Attribute("character_size");
			XAttribute xattribute2 = xn.Attribute("line_spacing");
			if (xattribute != null)
			{
				localeParameters.characterSizeFactor = float.Parse(xattribute.Value, CultureInfo.InvariantCulture);
			}
			if (xattribute2 != null)
			{
				localeParameters.lineSpacingFactor = float.Parse(xattribute2.Value, CultureInfo.InvariantCulture);
			}
			return localeParameters;
		}

		private void OnApplicationPause(bool paused)
		{
			if (!paused)
			{
				string a = DetectLocale();
				if (a != currentLocale)
				{
					RefreshLocalization();
				}
			}
		}

#if UNITY_EDITOR
		// Rebuilds the active texts in the given locale, as a language change does, so a
		// test can check a locale the Editor's system language does not pick.
		internal void UseLocaleForTests(string localeId)
		{
			activeTranslations.Clear();
			currentLocale = localeId;
			PopulateTranslations(localeId);
		}
#endif

		private void RefreshLocalization()
		{
			activeTranslations.Clear();
			languageSpecificFont = null;
			languageTextFont = null;
			currentLocale = DetectLocale();
			PopulateTranslations(currentLocale);
			EventManager.Send(new LocalizationReloaded(currentLocale));
		}

		[FormerlySerializedAs("allowedLocales")]
		[SerializeField]
		private string[] m_allowedLocales;

		private Dictionary<string, LocaleParameters> activeTranslations = new Dictionary<string, LocaleParameters>();

		private Dictionary<string, LocaleParameters> englishTranslations;

		private Font languageSpecificFont;

		private Font englishFont;

		private string languageFontName;

		private string englishFontName;

		private TMP_FontAsset languageTextFont;

		private TMP_FontAsset englishTextFont;

		private bool localizationDataInitalized;

		private string currentLocale = string.Empty;

		public class LocaleParameters
		{
			public string translation = string.Empty;

			public float characterSizeFactor = 1f;

			public float lineSpacingFactor = 1f;
		}
	}
}
