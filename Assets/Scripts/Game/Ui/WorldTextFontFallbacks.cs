using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace RiseAndSwine.Ui
{
	// Player names and mod text can carry characters no vanilla translation uses
	// (a Polish "Ł", a Cyrillic name), which the static world text font atlases do
	// not include. TextMeshPro would draw them from an OS font (another design and
	// advance) or a missing-glyph box. Each static asset gets a bounded dynamic
	// twin built from the same source font, in memory only: it is attached to the
	// asset's fallback list when the game starts, so no asset file is written
	// during play or tests and the static atlases stay the screenshot baseline.
	//
	// The twins used to be committed "<font> Names SDF" assets; TextMeshPro baked
	// every glyph the game showed into them, so playing the game or running the
	// checks left the working tree dirty. Building them at runtime keeps the same
	// layout: a dynamic twin's metrics come from the same font file and the
	// sampling settings the builder uses for the static assets.
	public static class WorldTextFontFallbacks
	{
		public const string PlayerNameSuffix = " Names SDF";

		// Same sampling as WorldTextFontBuilder: a glyph added at runtime should
		// look like the ones in the static atlas.
		public const int SamplingPointSize = 48;

		public const int Padding = 6;

		public const int AtlasSize = 1024;

		private const string FontFolder = "localization/fonts";

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_installed = false;
			s_twins = null;
			s_originalFallbacks = null;
		}

		private static bool s_installed;

		private static Dictionary<TMP_FontAsset, TMP_FontAsset> s_twins;

		private static Dictionary<TMP_FontAsset, List<TMP_FontAsset>> s_originalFallbacks;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void Install()
		{
			if (s_installed)
			{
				return;
			}
			s_installed = true;
			s_twins = new Dictionary<TMP_FontAsset, TMP_FontAsset>();
			s_originalFallbacks = new Dictionary<TMP_FontAsset, List<TMP_FontAsset>>();
			foreach (TMP_FontAsset asset in Resources.LoadAll<TMP_FontAsset>(FontFolder))
			{
				if (asset == null || asset.atlasPopulationMode != AtlasPopulationMode.Static || asset.name.EndsWith(PlayerNameSuffix, StringComparison.Ordinal))
				{
					continue;
				}
				TMP_FontAsset twin = CreateFallback(asset);
				if (twin != null)
				{
					s_twins.Add(asset, twin);
					List<TMP_FontAsset> original = asset.fallbackFontAssetTable;
					s_originalFallbacks.Add(asset, original == null ? null : new List<TMP_FontAsset>(original));
				}
			}
			ApplyCjkFallbacks(CurrentLocale());
			EventManager.Connect(new EventManager.OnEvent<LocalizationReloaded>(OnLocalizationReloaded));
#if UNITY_EDITOR
			// RestoreEditorFallbacks removes itself when Play mode ends; this only
			// keeps a second subscription out if it ever did not.
			UnityEditor.EditorApplication.playModeStateChanged -= RestoreEditorFallbacks;
			UnityEditor.EditorApplication.playModeStateChanged += RestoreEditorFallbacks;
#endif
		}

#if UNITY_EDITOR
		private static void RestoreEditorFallbacks(UnityEditor.PlayModeStateChange state)
		{
			if (state != UnityEditor.PlayModeStateChange.ExitingPlayMode)
			{
				return;
			}
			UnityEditor.EditorApplication.playModeStateChanged -= RestoreEditorFallbacks;
			EventManager.Disconnect(new EventManager.OnEvent<LocalizationReloaded>(OnLocalizationReloaded));
			foreach (var pair in s_originalFallbacks)
			{
				pair.Key.fallbackFontAssetTable = pair.Value;
			}
			TMP_ResourceManager.ClearFontAssetGlyphCache();
			s_installed = false;
		}
#endif

		// The first scene creates the Localizer; install runs before it, so the
		// initial locale is applied once the scene is up.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
		private static void ApplyCurrentLocale()
		{
			if (s_twins != null)
			{
				ApplyCjkFallbacks(CurrentLocale());
			}
		}

		private static void OnLocalizationReloaded(LocalizationReloaded reloaded)
		{
			ApplyCjkFallbacks(reloaded.currentLanguage);
		}

		private static string CurrentLocale()
		{
			return Singleton<Localizer>.IsInstantiated() ? Singleton<Localizer>.Instance.CurrentLocale : null;
		}

		private static void ApplyCjkFallbacks(string locale)
		{
			List<TMP_FontAsset> cjk = CjkFallbacksForLocale(locale);
			foreach (KeyValuePair<TMP_FontAsset, TMP_FontAsset> pair in s_twins)
			{
				pair.Key.fallbackFontAssetTable = WithFallbacks(pair.Key, s_originalFallbacks[pair.Key], s_twins, cjk);
			}
			// TMP looks in its glyph cache before it consults the fallback table.
			TMP_ResourceManager.ClearFontAssetGlyphCache();
			foreach (TMP_Text text in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include))
			{
				text.havePropertiesChanged = true;
			}
		}

		// The legacy fonts rendered Japanese and Chinese through the OS font
		// fallback (CjkFontFallback). TextMeshPro has no OS fallback, so the CJK
		// world text assets cover the characters the Latin and locale atlases do
		// not. The locale's own CJK font comes first: with the Japanese font first
		// every Chinese text drew Japanese glyphs (「解」 in the zh-TW cake race
		// dialog).
		public static List<TMP_FontAsset> CjkFallbacksForLocale(string locale)
		{
			string[] names;
			switch (locale)
			{
				case "ja-JP":
					names = new[] { "mochiypoppone-regular", "zcoolkuaile-regular", "lxgwmarkergothic-regular" };
					break;
				case "zh-CN":
					names = new[] { "zcoolkuaile-regular", "lxgwmarkergothic-regular", "mochiypoppone-regular" };
					break;
				case "zh-TW":
					names = new[] { "lxgwmarkergothic-regular", "zcoolkuaile-regular", "mochiypoppone-regular" };
					break;
				default:
					names = new[] { "mochiypoppone-regular", "zcoolkuaile-regular", "lxgwmarkergothic-regular" };
					break;
			}
			var fonts = new List<TMP_FontAsset>();
			foreach (string name in names)
			{
				TMP_FontAsset asset = Resources.Load<TMP_FontAsset>(FontFolder + "/" + name + " SDF");
				if (asset != null)
				{
					fonts.Add(asset);
				}
				else
				{
					Debug.LogError("WorldTextFontFallbacks: no CJK font asset at Resources/" + FontFolder + "/" + name + " SDF");
				}
			}
			return fonts;
		}

		// A dynamic asset of the static asset's own source font, or null when the
		// font is missing from Resources (logged: a silent null would send names
		// back to the OS font).
		public static TMP_FontAsset CreateFallback(TMP_FontAsset staticAsset)
		{
			if (staticAsset == null || !staticAsset.name.EndsWith(" SDF", StringComparison.Ordinal))
			{
				return null;
			}
			string fontName = staticAsset.name.Substring(0, staticAsset.name.Length - " SDF".Length);
			Font font = Resources.Load<Font>(FontFolder + "/" + fontName);
			if (font == null)
			{
				Debug.LogError("World text font asset " + staticAsset.name + " has no source font at Resources/" + FontFolder + "/" + fontName);
				return null;
			}
			TMP_FontAsset twin = TMP_FontAsset.CreateFontAsset(font, SamplingPointSize, Padding, GlyphRenderMode.SDFAA, AtlasSize, AtlasSize, AtlasPopulationMode.Dynamic, false);
			if (twin == null)
			{
				Debug.LogError("TextMeshPro cannot build a dynamic fallback for " + staticAsset.name + " from " + font.name);
				return null;
			}
			twin.name = fontName + PlayerNameSuffix;
			twin.atlasPopulationMode = AtlasPopulationMode.Dynamic;
			twin.isMultiAtlasTexturesEnabled = false;
			if (twin.material != null)
			{
				twin.material.name = twin.name + " Material";
			}
			return twin;
		}

		// The runtime fallback list: the asset's own twin first, then each static
		// fallback followed by its twin, so a Latin name keeps the locale font's
		// design and a CJK name keeps the bundled CJK font's.
		public static List<TMP_FontAsset> WithFallbacks(TMP_FontAsset asset, IReadOnlyList<TMP_FontAsset> original, IReadOnlyDictionary<TMP_FontAsset, TMP_FontAsset> twins, IReadOnlyList<TMP_FontAsset> cjk)
		{
			var chain = new List<TMP_FontAsset>();
			// Only a font with a dynamic in-memory twin has one to add.
			if (twins.TryGetValue(asset, out TMP_FontAsset twin))
			{
				chain.Add(twin);
			}
			if (original != null)
			{
				foreach (TMP_FontAsset fallback in original)
				{
					if (fallback == null)
					{
						continue;
					}
					chain.Add(fallback);
					// Only a font with a dynamic in-memory twin has one to add.
					if (twins.TryGetValue(fallback, out TMP_FontAsset fallbackTwin))
					{
						chain.Add(fallbackTwin);
					}
				}
			}
			if (cjk != null)
			{
				foreach (TMP_FontAsset cjkFont in cjk)
				{
					if (cjkFont != null && cjkFont != asset && !chain.Contains(cjkFont))
					{
						chain.Add(cjkFont);
					}
				}
			}
			return chain;
		}
	}
}
