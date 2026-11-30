using TMPro;
using UnityEngine;

// One locale's source Font and the TMP font asset built from it. The scales
// keep TMP's face metrics in the same world units as the legacy TextMesh.
[CreateAssetMenu(menuName = "Rise and Swine/World Text Font Preset", fileName = "WorldTextFontPreset")]
public sealed class WorldTextFontPreset : ScriptableObject
{
	public string Locale;
	public Font SourceFont;
	public TMP_FontAsset FontAsset;
	public TMP_FontAsset FallbackFontAsset;
	public float FontSizeScale = 1f;
	public float CharacterSizeScale = 1f;
	public float LineSpacingScale = 1f;
	public float BaselineOffset;
}
