using System.Collections.Generic;
using TMPro;
using UnityEngine;

// What the TextMesh-era scripts need to drive a converted TextMeshPro text the
// way they drove the TextMesh.
public static class WorldText
{
	// TextMesh multiplies the line height by lineSpacing; TextMeshPro adds
	// lineSpacing hundredths of the font size to it. The two agree because a
	// world-text font's line height is its size (see WorldTextFontBuilder).
	public static float ToTextMeshProLineSpacing(float textMeshLineSpacing)
	{
		return (textMeshLineSpacing - 1f) * 100f;
	}

	public static float ToTextMeshLineSpacing(float textMeshProLineSpacing)
	{
		return 1f + textMeshProLineSpacing * 0.01f;
	}

	// TextMeshLocale replaced a TextMesh's material with its locale font's own
	// material (GUI/Text Shader, no depth test, queue 3000) and kept only the
	// colour. This is the same for a TextMeshPro text: the locale font's
	// material in the colour the text's material had.
	public static Material LocaleMaterial(TMP_FontAsset font, Color color)
	{
		Material material;
		if (!WorldText.s_localeMaterials.TryGetValue(new KeyValuePair<TMP_FontAsset, Color>(font, color), out material) || material == null)
		{
			material = new Material(font.material);
			material.hideFlags = HideFlags.HideAndDontSave;
			material.SetColor(ShaderUtilities.ID_FaceColor, color);
			WorldText.s_localeMaterials[new KeyValuePair<TMP_FontAsset, Color>(font, color)] = material;
		}
		return material;
	}

	private static readonly Dictionary<KeyValuePair<TMP_FontAsset, Color>, Material> s_localeMaterials = new Dictionary<KeyValuePair<TMP_FontAsset, Color>, Material>();
}
