using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

public class TextMeshHelper : MonoBehaviour, ITextObjectUpdatedReceiver
{
	public void TextUpdated(GameObject go)
	{
		if (go != null && go == gameObject)
		{
			int maxCharactersOnRow = (!TextMeshHelper.UsesKanjiCharacters()) ? maxCharacters : maxKanjiCharacters;
			TextMesh textMesh = go.GetComponent<TextMesh>();
			if (textMesh == null && go.GetComponent<TMP_Text>() != null)
			{
				TextMeshHelper.Wrap(go.GetComponent<TMP_Text>(), maxCharactersOnRow, splitHyphen);
				return;
			}
			TextMeshHelper.Wrap(textMesh, maxCharactersOnRow, splitHyphen);
		}
	}

	public static bool UsesKanjiCharacters()
	{
		// zh-TW too: it was missing here, so Traditional Chinese text was wrapped
		// on spaces (i.e. not at all) and "Day {0}" was not formatted.
		string currentLocale = Singleton<Localizer>.Instance.CurrentLocale;
		return currentLocale.StartsWith("zh") || currentLocale.Equals("ja-JP");
	}

	public static void Wrap(TextMesh[] textMesh, int maxCharactersOnRow)
	{
		if (textMesh == null || textMesh.Length == 0)
		{
			return;
		}
		for (int i = 0; i < textMesh.Length; i++)
		{
			if (textMesh[i] != null)
			{
				TextMeshHelper.Wrap(textMesh[i], maxCharactersOnRow, false);
			}
		}
	}

	public static void Wrap(TMP_Text[] texts, int maxCharactersOnRow)
	{
		if (texts == null || texts.Length == 0)
		{
			return;
		}
		for (int i = 0; i < texts.Length; i++)
		{
			if (texts[i] != null)
			{
				TextMeshHelper.Wrap(texts[i], maxCharactersOnRow, false);
			}
		}
	}

	public static void Wrap(TextMesh textMesh, int maxCharactersOnRow, bool splitHyphen = false)
	{
		if (textMesh == null || maxCharactersOnRow <= 0)
		{
			return;
		}
		textMesh.text = TextMeshHelper.Wrap(textMesh.text, maxCharactersOnRow, splitHyphen);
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
		string newValue = (!TextMeshHelper.UsesKanjiCharacters()) ? " " : string.Empty;
		text = text.Replace("\r\n", "\n");
		text = text.Replace("\n", newValue);
		text = text.Replace("\r", newValue);
		StringBuilder stringBuilder = new StringBuilder();
		int num = 0;
		bool flag = false;
		if (TextMeshHelper.UsesKanjiCharacters())
		{
			TextMeshHelper.WrapCjk(text, maxCharactersOnRow, stringBuilder);
		}
		else
		{
			char[] array2;
			if (splitHyphen)
			{
				char[] array = new char[2];
				array[0] = ' ';
				array2 = array;
				array[1] = '-';
			}
			else
			{
				(array2 = new char[1])[0] = ' ';
			}
			char[] separator = array2;
			string[] array3 = text.Split(separator);
			int num2 = 0;
			foreach (string text2 in array3)
			{
				bool flag2 = false;
				if (!flag && text2.Contains("<quad"))
				{
					flag = true;
				}
				if (!flag)
				{
					num2++;
					num += text2.Length;
					if (num2 > 1 && num >= maxCharactersOnRow)
					{
						num = text2.Length;
						stringBuilder.Append('\n');
					}
				}
				else if (text2.Contains("/>"))
				{
					num++;
					if (num2 > 1 && num >= maxCharactersOnRow)
					{
						num = 1;
						flag2 = true;
					}
					if (!text2.Contains("/><quad"))
					{
						flag = false;
					}
				}
				if (text2.Contains("/><quad") && flag2)
				{
					stringBuilder.Append(text2.Replace("><", ">\n<"));
					flag2 = false;
				}
				else
				{
					stringBuilder.Append(text2);
				}
				if (flag2)
				{
					stringBuilder.Append('\n');
				}
				if (num2 < array3.Length)
				{
					stringBuilder.Append(' ');
				}
			}
		}
		return stringBuilder.ToString();
	}

	// Chinese / Japanese line breaking. Instead of cutting after every N
	// characters it follows the usual typesetting rules: closing punctuation
	// never starts a line and opening punctuation never ends one, runs of Latin
	// letters / digits ("1000", "TNT", "{0}") are not split, half-width
	// characters count as half a column, spaces at a line start are dropped and
	// rich-text tags take no room.
	private static void WrapCjk(string text, int maxColumns, StringBuilder output)
	{
		List<string> list = new List<string>();
		int i = 0;
		while (i < text.Length)
		{
			char c = text[i];
			int num = i + 1;
			if (c == '<')
			{
				int num2 = text.IndexOf('>', i);
				num = ((num2 >= 0) ? (num2 + 1) : text.Length);
			}
			else if (TextMeshHelper.IsWordChar(c))
			{
				while (num < text.Length && TextMeshHelper.IsWordChar(text[num]))
				{
					num++;
				}
			}
			list.Add(text.Substring(i, num - i));
			i = num;
		}
		float num3 = 0f;
		bool flag = true;
		for (int j = 0; j < list.Count; j++)
		{
			string text2 = list[j];
			float num4 = TextMeshHelper.CjkWidth(text2);
			if (text2 == " " && flag)
			{
				continue;
			}
			bool flag2 = text2.Length == 1 && TextMeshHelper.NoLineStart.IndexOf(text2[0]) >= 0;
			// Keep an opening bracket together with what follows it.
			float num5 = num4;
			if (text2.Length == 1 && TextMeshHelper.NoLineEnd.IndexOf(text2[0]) >= 0 && j + 1 < list.Count)
			{
				num5 += TextMeshHelper.CjkWidth(list[j + 1]);
			}
			if (!flag && !flag2 && num3 + num5 > (float)maxColumns)
			{
				while (output.Length > 0 && output[output.Length - 1] == ' ')
				{
					output.Length--;
				}
				output.Append('\n');
				num3 = 0f;
				flag = true;
				if (text2 == " ")
				{
					continue;
				}
			}
			output.Append(text2);
			num3 += num4;
			if (num4 > 0f)
			{
				flag = false;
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
		float num = 0f;
		for (int i = 0; i < token.Length; i++)
		{
			num += ((token[i] >= '\u2e80') ? 1f : 0.5f);
		}
		return num;
	}

	private const string NoLineStart = "，。、！？；：）」』》〉】〕…—·%,.!?;:)]}ー々～";

	private const string NoLineEnd = "（「『《〈【〔([{";

	// Some runtime labels are cloned or authored without TextMeshLocale. Adding
	// it here is enough for UpdateTextMeshes to translate the new text and to
	// switch to the locale font (CJK labels would otherwise keep the Latin one).
	public static void EnsureTextMeshLocale(TextMesh[] textMeshes)
	{
		if (textMeshes == null)
		{
			return;
		}
		for (int i = 0; i < textMeshes.Length; i++)
		{
			if (textMeshes[i] != null && textMeshes[i].GetComponent<TextMeshLocale>() == null)
			{
				textMeshes[i].gameObject.AddComponent<TextMeshLocale>();
			}
		}
	}

	public static void EnsureTextMeshLocale(TMP_Text[] texts)
	{
		if (texts == null)
		{
			return;
		}
		for (int i = 0; i < texts.Length; i++)
		{
			if (texts[i] != null && texts[i].GetComponent<TextMeshLocale>() == null)
			{
				texts[i].gameObject.AddComponent<TextMeshLocale>();
			}
		}
	}

	public static void UpdateTextMeshes(TMP_Text[] texts, string text, bool refreshTranslations = false)
	{
		if (texts == null || texts.Length == 0)
		{
			return;
		}
		for (int i = 0; i < texts.Length; i++)
		{
			if (texts[i] != null)
			{
				texts[i].text = ((!string.IsNullOrEmpty(text)) ? text : string.Empty);
			}
			if (refreshTranslations)
			{
				TextMeshLocale component = texts[i].GetComponent<TextMeshLocale>();
				if (component != null)
				{
					component.RefreshTranslation(null);
				}
			}
		}
	}

	public static void UpdateTextMeshes(TextMesh[] textMeshes, string text, bool refreshTranslations = false)
	{
		if (textMeshes == null || textMeshes.Length == 0)
		{
			return;
		}
		for (int i = 0; i < textMeshes.Length; i++)
		{
			if (textMeshes[i] != null)
			{
				textMeshes[i].text = ((!string.IsNullOrEmpty(text)) ? text : string.Empty);
			}
			if (refreshTranslations)
			{
				TextMeshLocale component = textMeshes[i].GetComponent<TextMeshLocale>();
				if (component != null)
				{
					component.RefreshTranslation(null);
				}
			}
		}
	}

	public static void ForceWrapText(TMP_Text[] texts, string text, int linebreak)
	{
		string wrapped = TextMeshHelper.ForceWrap(text, linebreak);
		for (int j = 0; j < texts.Length; j++)
		{
			texts[j].text = wrapped;
		}
	}

	private static string ForceWrap(string text, int linebreak)
	{
		List<char> list = new List<char>();
		for (int i = 0; i < text.Length; i++)
		{
			if (i != 0 && i % linebreak == 0)
			{
				list.Add('\n');
			}
			list.Add(text[i]);
		}
		return new string(list.ToArray());
	}

	public static void ForceWrapText(TextMesh[] textMeshes, string text, int linebreak)
	{
		string wrapped = TextMeshHelper.ForceWrap(text, linebreak);
		for (int j = 0; j < textMeshes.Length; j++)
		{
			textMeshes[j].text = wrapped;
		}
	}

	[SerializeField]
	private int maxCharacters = 24;

	[SerializeField]
	private int maxKanjiCharacters = 20;

	[SerializeField]
	private bool splitHyphen;
}
