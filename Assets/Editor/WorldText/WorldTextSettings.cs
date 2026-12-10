using TMPro;
using UnityEditor;

/// <summary>The TextMeshPro settings that make world text behave like TextMesh.</summary>
// TMP Settings for world text. The asset comes from TMP Essential Resources;
// these are the values that differ from Unity's, so that a TextMeshPro text
// behaves like the TextMesh it replaces unless it says otherwise:
// - no font features: TextMeshPro kerns neighbours only, while TextMesh
//   kerned across spaces and line breaks, so WorldTextLayout applies the font
//   assets' kerning pairs itself;
// - no wrapping: TextMesh only broke lines at line feeds;
// - the default font and sprite assets are the world text ones, and there is
//   no default fallback (Unity's points at LiberationSans, which the project
//   does not ship).
public static class WorldTextSettings
{
	public const string Path = "Assets/TextMesh Pro/Resources/TMP Settings.asset";

	public static void Apply(TMP_FontAsset defaultFontAsset = null, TMP_SpriteAsset defaultSpriteAsset = null)
	{
		var settings = new SerializedObject(AssetDatabase.LoadAssetAtPath<TMP_Settings>(Path));
		settings.FindProperty("m_GetFontFeaturesAtRuntime").boolValue = false;
		settings.FindProperty("m_ActiveFontFeatures").ClearArray();
		settings.FindProperty("m_TextWrappingMode").intValue = (int)TextWrappingModes.NoWrap;
		settings.FindProperty("m_fallbackFontAssets").ClearArray();
		settings.FindProperty("m_enableEmojiSupport").boolValue = false;
		if (defaultFontAsset != null)
		{
			settings.FindProperty("m_defaultFontAsset").objectReferenceValue = defaultFontAsset;
		}
		if (defaultSpriteAsset != null)
		{
			settings.FindProperty("m_defaultSpriteAsset").objectReferenceValue = defaultSpriteAsset;
		}
		settings.ApplyModifiedPropertiesWithoutUndo();
	}
}
