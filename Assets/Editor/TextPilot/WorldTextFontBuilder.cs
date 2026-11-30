using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

public static class WorldTextFontBuilder
{
	private const string FontDirectory = "Assets/TextMesh Pro/Resources/Fonts & Materials/WorldText";
	private const string PresetDirectory = "Assets/TextMesh Pro/Resources/WorldText";
	private const string CatalogPath = "Assets/TextMesh Pro/Resources/WorldTextCatalog.asset";
	private const string LocalizationPath = "Assets/Resources/localization/localization_data.bytes";

	private sealed class FontSpec
	{
		public string Name;
		public string SourcePath;
		public int AtlasSize;
		public string FallbackName;
	}

	private static readonly FontSpec[] Specs =
	{
		new FontSpec { Name = "CCBattleCry-Regular SDF", SourcePath = "Assets/Font/CCBattleCryRegular.otf", AtlasSize = 1024 },
		new FontSpec { Name = "AngryBirds-Regular SDF", SourcePath = "Assets/Resources/localization/fonts/angrybirds-regular.ttf", AtlasSize = 1024 },
		new FontSpec { Name = "CCBattleCry-Regular-zh-CN SDF", SourcePath = "Assets/Resources/localization/fonts/ccbattlecryregular-zh-cn.otf", AtlasSize = 2048, FallbackName = "ZCOOLKuaiLe-Regular SDF" },
		new FontSpec { Name = "CCBattleCry-Regular-zh-TW SDF", SourcePath = "Assets/Resources/localization/fonts/ccbattlecryregular-zh-tw.otf", AtlasSize = 2048, FallbackName = "LXGWMarkerGothic-Regular SDF" },
		new FontSpec { Name = "AngryBirds-Regular-ja-JP SDF", SourcePath = "Assets/Resources/localization/fonts/angrybirds-regular-ja-jp.ttf", AtlasSize = 2048, FallbackName = "MochiyPopOne-Regular SDF" },
		new FontSpec { Name = "ZCOOLKuaiLe-Regular SDF", SourcePath = "Assets/Resources/localization/fonts/zcoolkuaile-regular.ttf", AtlasSize = 2048 },
		new FontSpec { Name = "LXGWMarkerGothic-Regular SDF", SourcePath = "Assets/Resources/localization/fonts/lxgwmarkergothic-regular.ttf", AtlasSize = 2048 },
		new FontSpec { Name = "MochiyPopOne-Regular SDF", SourcePath = "Assets/Resources/localization/fonts/mochiypoppone-regular.ttf", AtlasSize = 2048 },
	};

	[MenuItem("Rise and Swine/World Text/Rebuild Font Presets")]
	public static void Rebuild()
	{
		if (!AssetDatabase.IsValidFolder(FontDirectory))
		{
			Directory.CreateDirectory(FontDirectory);
			AssetDatabase.Refresh();
		}
		if (!AssetDatabase.IsValidFolder(PresetDirectory))
		{
			Directory.CreateDirectory(PresetDirectory);
			AssetDatabase.Refresh();
		}
		var assets = new Dictionary<string, TMP_FontAsset>();
		foreach (FontSpec spec in Specs)
		{
			TMP_FontAsset fontAsset = BuildFont(spec, assets);
			if (fontAsset != null)
			{
				assets[spec.Name] = fontAsset;
			}
		}
		foreach (FontSpec spec in Specs)
		{
			if (string.IsNullOrEmpty(spec.FallbackName) || !assets.TryGetValue(spec.Name, out TMP_FontAsset asset) || !assets.TryGetValue(spec.FallbackName, out TMP_FontAsset fallback))
			{
				continue;
			}
			asset.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback };
			EditorUtility.SetDirty(asset);
		}
		var presets = new List<WorldTextFontPreset>();
		AddPreset(presets, "en-EN", "Assets/Font/CCBattleCryRegular.otf", assets, "CCBattleCry-Regular SDF", null);
		AddPreset(presets, "fr-FR", "Assets/Resources/localization/fonts/angrybirds-regular.ttf", assets, "AngryBirds-Regular SDF", null);
		AddPreset(presets, "it-IT", "Assets/Resources/localization/fonts/angrybirds-regular.ttf", assets, "AngryBirds-Regular SDF", null);
		AddPreset(presets, "de-DE", "Assets/Resources/localization/fonts/angrybirds-regular.ttf", assets, "AngryBirds-Regular SDF", null);
		AddPreset(presets, "es-ES", "Assets/Resources/localization/fonts/angrybirds-regular.ttf", assets, "AngryBirds-Regular SDF", null);
		AddPreset(presets, "zh-CN", "Assets/Resources/localization/fonts/ccbattlecryregular-zh-cn.otf", assets, "CCBattleCry-Regular-zh-CN SDF", "ZCOOLKuaiLe-Regular SDF");
		AddPreset(presets, "zh-TW", "Assets/Resources/localization/fonts/ccbattlecryregular-zh-tw.otf", assets, "CCBattleCry-Regular-zh-TW SDF", "LXGWMarkerGothic-Regular SDF");
		AddPreset(presets, "ja-JP", "Assets/Resources/localization/fonts/angrybirds-regular-ja-jp.ttf", assets, "AngryBirds-Regular-ja-JP SDF", "MochiyPopOne-Regular SDF");
		WorldTextFontCatalog catalog = AssetDatabase.LoadAssetAtPath<WorldTextFontCatalog>(CatalogPath);
		if (catalog == null)
		{
			catalog = ScriptableObject.CreateInstance<WorldTextFontCatalog>();
			AssetDatabase.CreateAsset(catalog, CatalogPath);
		}
		catalog.SetPresets(presets);
		EditorUtility.SetDirty(catalog);
		ConfigureTmpSettings(assets["CCBattleCry-Regular SDF"]);
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
		Debug.Log("World text font presets rebuilt: " + assets.Count + " fonts, " + presets.Count + " locales.");
	}

	private static TMP_FontAsset BuildFont(FontSpec spec, Dictionary<string, TMP_FontAsset> assets)
	{
		Font source = AssetDatabase.LoadAssetAtPath<Font>(spec.SourcePath);
		if (source == null)
		{
			Debug.LogError("World text font source missing: " + spec.SourcePath);
			return null;
		}
		string path = FontDirectory + "/" + spec.Name + ".asset";
		TMP_FontAsset fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
		if (fontAsset == null)
		{
			fontAsset = TMP_FontAsset.CreateFontAsset(source, 90, 9, GlyphRenderMode.SDFAA, spec.AtlasSize, spec.AtlasSize, AtlasPopulationMode.Dynamic, true);
			if (fontAsset == null)
			{
				Debug.LogError("Could not create TMP font asset for " + spec.SourcePath);
				return null;
			}
			fontAsset.name = spec.Name;
			AssetDatabase.CreateAsset(fontAsset, path);
			if (fontAsset.material != null)
			{
				fontAsset.material.name = spec.Name + " Material";
				AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
			}
			for (int i = 0; i < fontAsset.atlasTextures.Length; i++)
			{
				if (fontAsset.atlasTextures[i] != null)
				{
					fontAsset.atlasTextures[i].name = spec.Name + " Atlas " + i;
					AssetDatabase.AddObjectToAsset(fontAsset.atlasTextures[i], fontAsset);
				}
			}
		}
		fontAsset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
		EditorUtility.SetDirty(fontAsset);
		return fontAsset;
	}

	private static void AddPreset(List<WorldTextFontPreset> presets, string locale, string sourcePath, Dictionary<string, TMP_FontAsset> assets, string assetName, string fallbackName)
	{
		Font source = AssetDatabase.LoadAssetAtPath<Font>(sourcePath);
		if (source == null || !assets.TryGetValue(assetName, out TMP_FontAsset fontAsset))
		{
			Debug.LogError("World text preset could not resolve " + locale + " (" + sourcePath + ", " + assetName + ")");
			return;
		}
		string path = PresetDirectory + "/" + locale + ".asset";
		WorldTextFontPreset preset = AssetDatabase.LoadAssetAtPath<WorldTextFontPreset>(path);
		if (preset == null)
		{
			preset = ScriptableObject.CreateInstance<WorldTextFontPreset>();
			AssetDatabase.CreateAsset(preset, path);
		}
		preset.Locale = locale;
		preset.SourceFont = source;
		preset.FontAsset = fontAsset;
		preset.FallbackFontAsset = !string.IsNullOrEmpty(fallbackName) && assets.TryGetValue(fallbackName, out TMP_FontAsset fallback) ? fallback : null;
		preset.FontSizeScale = 1f;
		preset.CharacterSizeScale = 1f;
		preset.LineSpacingScale = 1f;
		preset.BaselineOffset = 0f;
		EditorUtility.SetDirty(preset);
		presets.Add(preset);
	}

	private static void ConfigureTmpSettings(TMP_FontAsset defaultFont)
	{
		TMP_Settings settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>("Assets/TextMesh Pro/Resources/TMP Settings.asset");
		if (settings == null)
		{
			Debug.LogError("TMP Settings asset missing; import TMP Essential Resources first.");
			return;
		}
		var serialized = new SerializedObject(settings);
		SerializedProperty font = serialized.FindProperty("m_defaultFontAsset");
		if (font != null)
		{
			font.objectReferenceValue = defaultFont;
		}
		SerializedProperty path = serialized.FindProperty("m_defaultFontAssetPath");
		if (path != null)
		{
			path.stringValue = "Fonts & Materials/WorldText/";
		}
		SerializedProperty fallbacks = serialized.FindProperty("m_fallbackFontAssets");
		if (fallbacks != null)
		{
			fallbacks.ClearArray();
		}
		serialized.ApplyModifiedPropertiesWithoutUndo();
		EditorUtility.SetDirty(settings);
	}
}
