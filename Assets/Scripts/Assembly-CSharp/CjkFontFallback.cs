using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// The game's fonts (CC Battle Cry, Angry Birds) only contain Latin glyphs, so
// Chinese and Japanese text comes from OS fallback fonts. Unity's own fallback
// list on Apple platforms reaches a Japanese font (Hiragino) first, which draws
// many shared Han characters in their Japanese forms (直, 骨, 写, 角...) and gives
// Chinese text the wrong look. This adds the right OS fonts for the current
// locale, in order, to every dynamic font and to the IMGUI skin (cheats,
// settings panel).
public static class CjkFontFallback
{
	public static string[] OSFontNames(string locale)
	{
		if (locale == "zh-TW")
		{
			return new string[] { "PingFang TC", "Heiti TC", "Microsoft JhengHei", "Noto Sans CJK TC", "Noto Sans TC", "Source Han Sans TC" };
		}
		if (locale == "ja-JP")
		{
			return new string[] { "Hiragino Sans", "Hiragino Kaku Gothic ProN", "Yu Gothic", "Meiryo", "Noto Sans CJK JP", "Noto Sans JP" };
		}
		// Simplified Chinese, and any other locale (language names in the
		// settings panel are the only CJK text there).
		return new string[] { "PingFang SC", "Hiragino Sans GB", "Heiti SC", "Microsoft YaHei", "Noto Sans CJK SC", "Noto Sans SC", "Source Han Sans SC" };
	}

	// Called by Localizer whenever the locale's fonts are (re)loaded.
	public static void ApplyToLoadedFonts(string locale)
	{
		if (string.IsNullOrEmpty(locale))
		{
			return;
		}
		CjkFontFallback.s_locale = locale;
		string[] names = CjkFontFallback.OSFontNames(locale);
		foreach (Font font in Resources.FindObjectsOfTypeAll<Font>())
		{
			if (font == null || !font.dynamic || font == CjkFontFallback.s_guiFont)
			{
				continue;
			}
			string[] original;
			if (!CjkFontFallback.s_originalNames.TryGetValue(font, out original))
			{
				original = font.fontNames ?? new string[0];
				CjkFontFallback.s_originalNames[font] = original;
			}
			List<string> list = new List<string>(original);
			for (int i = 0; i < names.Length; i++)
			{
				if (!list.Contains(names[i]))
				{
					list.Add(names[i]);
				}
			}
			font.fontNames = list.ToArray();
		}
	}

	// Gives the IMGUI skin a font that prefers the locale's CJK font. Styles
	// without a font of their own (all of the built-in ones) use it.
	public static void ApplyToSkin(GUISkin skin)
	{
		if (skin == null)
		{
			return;
		}
		string locale = CjkFontFallback.CurrentLocale();
		if (CjkFontFallback.s_guiFont == null || CjkFontFallback.s_guiFontLocale != locale)
		{
			CjkFontFallback.s_guiFontLocale = locale;
			CjkFontFallback.s_guiFont = Font.CreateDynamicFontFromOSFont(CjkFontFallback.OSFontNames(locale), 16);
		}
		if (skin.font != CjkFontFallback.s_guiFont)
		{
			skin.font = CjkFontFallback.s_guiFont;
		}
	}

	private static string CurrentLocale()
	{
		if (Singleton<Localizer>.IsInstantiated())
		{
			return Singleton<Localizer>.Instance.CurrentLocale;
		}
		return CjkFontFallback.s_locale ?? "zh-CN";
	}

	// Fonts inside asset bundles are only loaded with their scenes.
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void RegisterSceneHook()
	{
		SceneManager.sceneLoaded += delegate(Scene scene, LoadSceneMode mode)
		{
			if (CjkFontFallback.s_locale != null)
			{
				CjkFontFallback.ApplyToLoadedFonts(CjkFontFallback.s_locale);
			}
		};
	}

	private static readonly Dictionary<Font, string[]> s_originalNames = new Dictionary<Font, string[]>();

	private static string s_locale;

	private static Font s_guiFont;

	private static string s_guiFontLocale;
}
