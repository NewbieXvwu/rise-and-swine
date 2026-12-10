using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	// What the TextMesh-era scripts need to drive a converted TextMeshPro text the
	// way they drove the TextMesh.
	public static class WorldText
	{
		// TextMeshPro's line spacing is an offset in hundredths of a line.
		private const float TmpLineSpacingScale = 100f;

		private const float TmpLineSpacingUnit = 0.01f;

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
			return (textMeshLineSpacing - 1f) * TmpLineSpacingScale;
		}

		public static float ToTextMeshLineSpacing(float textMeshProLineSpacing)
		{
			return 1f + textMeshProLineSpacing * TmpLineSpacingUnit;
		}

		// The locale font supplies the new atlas while the current material
		// supplies the label's face color and depth test.
		public static Material LocaleMaterial(TMP_FontAsset font, Material source)
		{
			Color color = source.GetColor(ShaderUtilities.ID_FaceColor);
			float depthTest = source.GetFloat(DepthTestProperty);
			var key = (font, color, depthTest);
			if (!WorldText.s_localeMaterials.TryGetValue(key, out Material material) || material == null)
			{
				material = new Material(font.material);
				// Not DontUnloadUnusedAsset: a domain reload empties the cache, and the
				// material must then be free to unload (PlayModeObjectLeakTests).
				material.hideFlags = HideFlags.HideAndDontSave & ~HideFlags.DontUnloadUnusedAsset;
				material.SetColor(ShaderUtilities.ID_FaceColor, color);
				material.SetFloat(DepthTestProperty, depthTest);
				WorldText.s_localeMaterials[key] = material;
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

		private static readonly int DepthTestProperty = Shader.PropertyToID("_ZTestMode");

		private static readonly Dictionary<(TMP_FontAsset Font, Color Color, float DepthTest), Material> s_localeMaterials = new();
	}
}
