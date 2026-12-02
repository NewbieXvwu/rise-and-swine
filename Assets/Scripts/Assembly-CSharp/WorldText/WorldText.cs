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
	// Server and user strings are drawn literally by TextMesh; TextMeshPro would
	// read them as rich text ("A<br>B" or a sprite tag).
	public static void DisableRichText(TMP_Text[] labels)
	{
		if (labels == null)
		{
			return;
		}
		foreach (TMP_Text label in labels)
		{
			if (label != null)
			{
				label.richText = false;
			}
		}
	}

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

	// What `textMesh.GetComponent<Renderer>().material.color = color` did:
	// the text's own copy of its material takes the colour, which multiplies
	// the vertex colour. TextMeshPro keeps that copy itself (fontMaterial),
	// and its colour is the face colour.
	public static void SetMaterialColor(TMP_Text text, Color color)
	{
		text.fontMaterial.SetColor(ShaderUtilities.ID_FaceColor, color);
	}

	// TextMesh's characterSize scales the legacy font's import size, which is
	// 64 points for every font the world text uses (WorldTextConverter sets
	// fontSize = font size x characterSize the same way).
	public static float FontSize(float characterSize)
	{
		return WorldText.LegacyFontSize * characterSize;
	}

	public const float LegacyFontSize = 64f;

	private static readonly Dictionary<KeyValuePair<TMP_FontAsset, Color>, Material> s_localeMaterials = new Dictionary<KeyValuePair<TMP_FontAsset, Color>, Material>();
}
