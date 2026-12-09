using System;
using System.Collections.Generic;
using System.Text;
using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Localization
{
	public class TextMeshHelper : MonoBehaviour, ITextObjectUpdatedReceiver
	{
		// Length of "<sprite", the opening of a TextMesh Pro sprite tag.
		private const int SpriteTagOpeningLength = 7;

		// Default row widths, in characters, for Latin-script and for kanji text.
		private const int DefaultMaxCharacters = 24;

		private const int DefaultMaxKanjiCharacters = 20;

		public void TextUpdated(GameObject go)
		{
			if (go != null && go == gameObject)
			{
				int maxCharactersOnRow = (!TextMeshHelper.UsesKanjiCharacters()) ? maxCharacters : maxKanjiCharacters;
				TextMeshHelper.Wrap(go.GetComponent<TMP_Text>(), maxCharactersOnRow, splitHyphen);
			}
		}

		public static bool UsesKanjiCharacters()
		{
			// zh-TW too: it was missing here, so Traditional Chinese text was wrapped
			// on spaces (i.e. not at all) and "Day {0}" was not formatted.
			string currentLocale = Singleton<Localizer>.Instance.CurrentLocale;
			return currentLocale.StartsWith("zh") || currentLocale.Equals("ja-JP");
		}

		public static void Wrap(TMP_Text[] texts, int maxCharactersOnRow)
		{
			if (texts == null || texts.Length == 0)
			{
				return;
			}
			for (int textIndex = 0; textIndex < texts.Length; textIndex++)
			{
				if (texts[textIndex] != null)
				{
					TextMeshHelper.Wrap(texts[textIndex], maxCharactersOnRow, false);
				}
			}
		}

		public static void Wrap(TMP_Text text, int maxCharactersOnRow, bool splitHyphen = false)
		{
			if (text == null || maxCharactersOnRow <= 0)
			{
				return;
			}
			text.text = TextMeshHelper.Wrap(text.text, maxCharactersOnRow, splitHyphen);
		}

		private static string Wrap(string text, int maxCharactersOnRow, bool splitHyphen)
		{
			// Chinese and Japanese do not separate words with spaces, so a manual
			// line break there must not turn into a stray space.
			bool kanji = TextMeshHelper.UsesKanjiCharacters();
			string spaceReplacement = (!kanji) ? " " : string.Empty;
			text = text.Replace("\r\n", "\n");
			text = text.Replace("\n", spaceReplacement);
			text = text.Replace("\r", spaceReplacement);
			if (kanji)
			{
				StringBuilder cjkBuilder = new StringBuilder();
				TextMeshHelper.WrapCjk(text, maxCharactersOnRow, cjkBuilder);
				return cjkBuilder.ToString();
			}
			return TextMeshHelper.WrapLatin(text, maxCharactersOnRow, splitHyphen);
		}

		private static string WrapLatin(string text, int maxCharactersOnRow, bool splitHyphen)
		{
			// A TextMeshPro icon is written as <sprite name="[tag]">, which the
			// word split below would break a line inside of, so TextMeshPro would
			// draw the tag itself. Wrap a quad of the same shape instead, and put
			// the tags back afterwards (ProtectSpriteTags).
			List<string> spriteTags = new List<string>();
			text = TextMeshHelper.ProtectSpriteTags(text, spriteTags);
			StringBuilder builder = new StringBuilder();
			int lineLength = 0;
			bool inSpriteTag = false;
			char[] separatorCharacters;
			if (splitHyphen)
			{
				char[] hyphenSeparatorCharacters = new char[2];
				hyphenSeparatorCharacters[0] = ' ';
				separatorCharacters = hyphenSeparatorCharacters;
				hyphenSeparatorCharacters[1] = '-';
			}
			else
			{
				(separatorCharacters = new char[1])[0] = ' ';
			}
			char[] separators = separatorCharacters;
			string[] words = text.Split(separators);
			int wordIndex = 0;
			foreach (string word in words)
			{
				bool breakAfterWord = false;
				if (!inSpriteTag && word.Contains("<quad"))
				{
					inSpriteTag = true;
				}
				if (!inSpriteTag)
				{
					wordIndex++;
					lineLength += word.Length;
					if (wordIndex > 1 && lineLength >= maxCharactersOnRow)
					{
						lineLength = word.Length;
						builder.Append('\n');
					}
				}
				else if (word.Contains("/>"))
				{
					lineLength++;
					if (wordIndex > 1 && lineLength >= maxCharactersOnRow)
					{
						lineLength = 1;
						breakAfterWord = true;
					}
					if (!word.Contains("/><quad"))
					{
						inSpriteTag = false;
					}
				}
				if (word.Contains("/><quad") && breakAfterWord)
				{
					builder.Append(word.Replace("><", ">\n<"));
					breakAfterWord = false;
				}
				else
				{
					builder.Append(word);
				}
				if (breakAfterWord)
				{
					builder.Append('\n');
				}
				if (wordIndex < words.Length)
				{
					builder.Append(' ');
				}
			}
			return TextMeshHelper.RestoreSpriteTags(builder.ToString(), spriteTags);
		}

		// The <quad> an icon used to be was one word of one character. TextMeshPro
		// writes the same icon as <sprite name="[tag]">, whose space the wrap
		// would break a line at and whose length it would count; every such tag is
		// swapped for a quad of the same shape while the text is wrapped, and
		// swapped back in RestoreSpriteTags. TextMeshSpriteIcons is the only code
		// that writes markup into a text.
		private const string SpritePlaceholder = "<quad material=0 size=0 x=0 y=0 width=0 height=0 />";

		private static string ProtectSpriteTags(string text, List<string> spriteTags)
		{
			if (text.IndexOf("<sprite", StringComparison.Ordinal) < 0)
			{
				return text;
			}
			StringBuilder builder = new StringBuilder(text.Length);
			for (int textIndex = 0; textIndex < text.Length; textIndex++)
			{
				if (string.CompareOrdinal(text, textIndex, "<sprite", 0, SpriteTagOpeningLength) == 0)
				{
					int tagEnd = text.IndexOf('>', textIndex);
					if (tagEnd > textIndex)
					{
						spriteTags.Add(text.Substring(textIndex, tagEnd - textIndex + 1));
						builder.Append(TextMeshHelper.SpritePlaceholder);
						textIndex = tagEnd;
						continue;
					}
				}
				builder.Append(text[textIndex]);
			}
			return builder.ToString();
		}

		private static string RestoreSpriteTags(string text, List<string> spriteTags)
		{
			if (spriteTags.Count == 0)
			{
				return text;
			}
			StringBuilder builder = new StringBuilder(text.Length);
			int tagIndex = 0;
			for (int textIndex = 0; textIndex < text.Length; )
			{
				if (tagIndex < spriteTags.Count && string.CompareOrdinal(text, textIndex, TextMeshHelper.SpritePlaceholder, 0, TextMeshHelper.SpritePlaceholder.Length) == 0)
				{
					builder.Append(spriteTags[tagIndex]);
					tagIndex++;
					textIndex += TextMeshHelper.SpritePlaceholder.Length;
					continue;
				}
				builder.Append(text[textIndex]);
				textIndex++;
			}
			return builder.ToString();
		}

		// Chinese / Japanese line breaking. Instead of cutting after every N
		// characters it follows the usual typesetting rules: closing punctuation
		// never starts a line and opening punctuation never ends one, runs of Latin
		// letters / digits ("1000", "TNT", "{0}") are not split, half-width
		// characters count as half a column, spaces at a line start are dropped and
		// rich-text tags take no room.
		private static void WrapCjk(string text, int maxColumns, StringBuilder output)
		{
			List<string> segments = new List<string>();
			int segmentStart = 0;
			while (segmentStart < text.Length)
			{
				char character = text[segmentStart];
				int segmentEnd = segmentStart + 1;
				if (character == '<')
				{
					int tagEnd = text.IndexOf('>', segmentStart);
					segmentEnd = ((tagEnd >= 0) ? (tagEnd + 1) : text.Length);
				}
				else if (TextMeshHelper.IsWordChar(character))
				{
					while (segmentEnd < text.Length && TextMeshHelper.IsWordChar(text[segmentEnd]))
					{
						segmentEnd++;
					}
				}
				segments.Add(text.Substring(segmentStart, segmentEnd - segmentStart));
				segmentStart = segmentEnd;
			}
			float lineWidth = 0f;
			bool atLineStart = true;
			for (int segmentIndex = 0; segmentIndex < segments.Count; segmentIndex++)
			{
				string segment = segments[segmentIndex];
				float segmentWidth = TextMeshHelper.CjkWidth(segment);
				if (segment == " " && atLineStart)
				{
					continue;
				}
				bool cannotStartLine = segment.Length == 1 && TextMeshHelper.NoLineStart.IndexOf(segment[0]) >= 0;
				// Keep an opening bracket together with what follows it.
				float requiredWidth = segmentWidth;
				if (segment.Length == 1 && TextMeshHelper.NoLineEnd.IndexOf(segment[0]) >= 0 && segmentIndex + 1 < segments.Count)
				{
					requiredWidth += TextMeshHelper.CjkWidth(segments[segmentIndex + 1]);
				}
				if (!atLineStart && !cannotStartLine && lineWidth + requiredWidth > (float)maxColumns)
				{
					while (output.Length > 0 && output[output.Length - 1] == ' ')
					{
						output.Length--;
					}
					output.Append('\n');
					lineWidth = 0f;
					atLineStart = true;
					if (segment == " ")
					{
						continue;
					}
				}
				output.Append(segment);
				lineWidth += segmentWidth;
				if (segmentWidth > 0f)
				{
					atLineStart = false;
				}
			}
		}

		private static bool IsWordChar(char c)
		{
			return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '{' || c == '}' || c == '[' || c == ']' || c == '_' || c == '.' || c == ',' || c == '%' || c == '+' || c == '-' || c == '\'' || c == '&';
		}

		private static float CjkWidth(string token)
		{
			if (token.Length > 0 && token[0] == '<')
			{
				return 0f;
			}
			float width = 0f;
			for (int characterIndex = 0; characterIndex < token.Length; characterIndex++)
			{
				width += ((token[characterIndex] >= '\u2e80') ? 1f : 0.5f);
			}
			return width;
		}

		private const string NoLineStart = "，。、！？；：）」』》〉】〕…—·%,.!?;:)]}ー々～";

		private const string NoLineEnd = "（「『《〈【〔([{";

		// Some runtime labels are cloned or authored without TextMeshLocale. Adding
		// it here is enough for UpdateTextMeshes to translate the new text and to
		// switch to the locale font (CJK labels would otherwise keep the Latin one).
		public static void EnsureTextMeshLocale(TMP_Text[] texts)
		{
			if (texts == null)
			{
				return;
			}
			for (int textIndex = 0; textIndex < texts.Length; textIndex++)
			{
				if (texts[textIndex] != null && texts[textIndex].GetComponent<TextMeshLocale>() == null)
				{
					texts[textIndex].gameObject.AddComponent<TextMeshLocale>();
				}
			}
		}

		public static void UpdateTextMeshes(TMP_Text[] texts, string text, bool refreshTranslations = false)
		{
			if (texts == null || texts.Length == 0)
			{
				return;
			}
			for (int textIndex = 0; textIndex < texts.Length; textIndex++)
			{
				if (texts[textIndex] != null)
				{
					texts[textIndex].text = ((!string.IsNullOrEmpty(text)) ? text : string.Empty);
				}
				if (refreshTranslations)
				{
					TextMeshLocale textMeshLocale = texts[textIndex].GetComponent<TextMeshLocale>();
					if (textMeshLocale != null)
					{
						textMeshLocale.RefreshTranslation(null);
					}
				}
			}
		}

		public static void ForceWrapText(TMP_Text[] texts, string text, int linebreak)
		{
			string wrapped = TextMeshHelper.ForceWrap(text, linebreak);
			for (int textIndex = 0; textIndex < texts.Length; textIndex++)
			{
				texts[textIndex].text = wrapped;
			}
		}

		private static string ForceWrap(string text, int linebreak)
		{
			List<char> characters = new List<char>();
			for (int characterIndex = 0; characterIndex < text.Length; characterIndex++)
			{
				if (characterIndex != 0 && characterIndex % linebreak == 0)
				{
					characters.Add('\n');
				}
				characters.Add(text[characterIndex]);
			}
			return new string(characters.ToArray());
		}

		[SerializeField]
		private int maxCharacters = DefaultMaxCharacters;

		[SerializeField]
		private int maxKanjiCharacters = DefaultMaxKanjiCharacters;

		[SerializeField]
		private bool splitHyphen;
	}
}
