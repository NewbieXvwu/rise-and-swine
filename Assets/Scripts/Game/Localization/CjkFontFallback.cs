using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Localization
{
	/// <summary>Adds the right OS fonts for the current Chinese or Japanese locale to the game's fonts.</summary>
	// The game's fonts (CC Battle Cry, Angry Birds) only contain Latin glyphs. The
	// Chinese and Japanese locales use copies of them whose fallbacks are bundled
	// CJK fonts (see localization/fonts); OS fonts only fill in characters those
	// lack. Unity's own fallback
	// list on Apple platforms reaches a Japanese font (Hiragino) first, which draws
	// many shared Han characters in their Japanese forms (直, 骨, 写, 角...) and gives
	// Chinese text the wrong look. This adds the right OS fonts for the current
	// locale, in order, to every dynamic font. (The settings screen and the debug
	// menu use UI Toolkit with explicit font fallbacks; see RuntimeUi.)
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
				CjkFontFallback.AddFallbacks(font, names);
			}
		}

		private static void AddFallbacks(Font font, string[] names)
		{
			if (font == null || !font.dynamic)
			{
				return;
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
			SceneManager.sceneLoaded -= CjkFontFallback.OnSceneLoaded;
			SceneManager.sceneLoaded += CjkFontFallback.OnSceneLoaded;
		}

		private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
		{
			if (CjkFontFallback.s_locale != null)
			{
				CjkFontFallback.ApplyToLoadedFonts(CjkFontFallback.s_locale);
			}
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			CjkFontFallback.s_locale = null;
		}

		// The names each font had before this class first added fallbacks. Not
		// reset: a font that stays loaded between Play sessions keeps the
		// names it was given, so only this record knows its original order.
		private static readonly Dictionary<Font, string[]> s_originalNames = new Dictionary<Font, string[]>();

		private static string s_locale;


	}
}
