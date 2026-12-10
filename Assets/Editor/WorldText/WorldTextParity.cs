using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

/// <summary>Measures converted world text against the TextMesh it replaced.</summary>
// Measures converted world text against TextMesh (WorldTextLayoutTests runs
// both, and they print their numbers when run from the command line):
//
//   unity command script eval 'return WorldTextParity.ValidateLegacyModel() + WorldTextParity.CompareLayouts();' --project-path <project>
//
// LegacyLayout is a model of where TextMesh puts every glyph (see
// WorldTextLayout for the rules). ValidateLegacyModel draws TextMesh and a mesh
// built from the model with the same font texture and material and requires
// identical pixels. CompareLayouts then lays the same strings out with
// TextMeshPro, the world text font assets and WorldTextLayout and compares
// every character's pen position and baseline with the model.
public static class WorldTextParity
{
	private static readonly string[] Locales = { "en-EN", "fr-FR", "it-IT", "de-DE", "es-ES", "zh-CN", "zh-TW", "ja-JP" };

	private const int RenderLayer = 31;

	// Length of "<quad", the tag that starts an icon in legacy TextMesh text.
	private const int QuadTagLength = 5;

	// TextAnchor is laid out in rows of three: column = value % 3, row = value / 3.
	private const int AnchorColumns = 3;

	// An anchor moves the block by half its size per column right or row down.
	private const float HalfBlock = 0.5f;

	// Sample strings per locale for the layout comparison and per font for the
	// rendered one.
	private const int LayoutSamplesPerLocale = 12;

	private const int RenderSamplesPerFont = 4;

	// TextMeshPro's line spacing is an offset in hundredths of a line.
	private const float TmpLineSpacingScale = 100f;

	// A TextMesh draws one font unit at a tenth of a world unit per unit of
	// character size.
	private const float TextMeshUnitScale = 0.1f;

	private const int WhiteTextureSize = 4;

	// Line spacing of the rendered comparison.
	private const float RenderLineSpacing = 0.8f;

	// The render cameras sit in front of everything they draw.
	private const float CameraZ = -10f;

	// The rendered comparison draws at PixelsPerUnit with a margin of
	// RenderMargin units, up to MaxRenderSize pixels a side.
	private const float PixelsPerUnit = 100f;

	private const float RenderMargin = 2f;

	private const int MaxRenderSize = 4096;

	private const int DepthBufferBits = 24;

	// Kerning that differs by less than this is the same.
	private const float KerningTolerance = 0.001f;

	// The depth check: a 20-unit blue quad at z = -1, white "WWW" drawn behind it
	// and then in front of it at z = -2.
	private const float DepthCheckOrthographicSize = 5f;

	private const float BackgroundQuadSize = 20f;

	private const float InFrontZ = -2f;

	private const float DepthCheckFontSize = 19.2f;

	private const int VisibilityRenderSize = 200;

	// A pixel with red and green above this is white text, not the blue quad.
	private const int BrightChannel = 128;

	// The fourth corner of a glyph quad (two triangles over corners 0 to 3).
	private const int QuadLastCorner = 3;

	// The results of the last runs, for WorldTextLayoutTests.
	public static int LastLargestPixelDifference;

	public static float LastLargestLayoutDifference;

	/// <summary>One glyph of a legacy TextMesh layout: its pen position, baseline, quad and UVs.</summary>
	public struct Element
	{
		public float Origin;
		public float Baseline;
		// The quad TextMesh draws, relative to the pen and baseline, in font pixels.
		public Rect Box;
		public Vector2[] Uv;
		public bool IsQuad;
		public int Line;
	}

	// TextMesh's layout of text in a font imported at fontSize, for a
	// TextMesh with fontSize 0 at characterSize 1 (every world text unit is
	// characterSize / 10 font pixels). <quad> is the only tag world text uses.
	public static List<Element> LegacyLayout(Font font, string text, TextAnchor anchor, TextAlignment alignment, float lineSpacing)
	{
		font.RequestCharactersInTexture(Regex.Replace(text, "<quad[^>]*>", string.Empty), 0, FontStyle.Normal);
		float ascent = Ascent(font);
		s_kerningPairs = WorldTextFontBuilder.KernTablePairs(AssetDatabase.GetAssetPath(font));
		float lineHeight = font.lineHeight;
		var lines = new List<List<Element>>();
		var widths = new List<float>();
		var line = new List<Element>();
		float pen = 0f;
		// The last character that is not a space, tab or line feed; an icon
		// ends a kerning pair (see WorldTextLayout).
		// The kerning before a line's last character moves the pen but does not
		// count in the width the line is aligned by.
		var alignedWidths = new List<float>();
		float lastKerning = 0f;
		char previous = '\0';
		for (int i = 0; i < text.Length; i++)
		{
			bool isQuad = text[i] == '<' && string.CompareOrdinal(text, i, "<quad", 0, QuadTagLength) == 0;
			if (previous != '\0' && !isQuad && text[i] != '\n')
			{
				float kerning = Kerning(font, previous, text[i]);
				pen += kerning;
				lastKerning = kerning;
			}
			else if (text[i] != '\n')
			{
				lastKerning = 0f;
			}
			if (!isQuad && text[i] != ' ' && text[i] != '\t' && text[i] != '\n')
			{
				previous = text[i];
			}
			if (text[i] == '\n')
			{
				lines.Add(line);
				widths.Add(pen);
				alignedWidths.Add(pen - lastKerning);
				lastKerning = 0f;
				line = new List<Element>();
				pen = 0f;
				continue;
			}
			var element = new Element { Origin = pen, Line = lines.Count };
			if (text[i] == '<' && string.CompareOrdinal(text, i, "<quad", 0, QuadTagLength) == 0)
			{
				int end = text.IndexOf('>', i);
				string tag = text.Substring(i, end - i + 1);
				float size = Attribute(tag, "size");
				float width = size * Attribute(tag, "width") / Attribute(tag, "height");
				var uv = new Rect(Attribute(tag, "x"), Attribute(tag, "y"), Attribute(tag, "width"), Attribute(tag, "height"));
				element.Box = new Rect(0f, 0f, width, size);
				element.Uv = new[] { uv.min, new Vector2(uv.xMin, uv.yMax), uv.max, new Vector2(uv.xMax, uv.yMin) };
				element.IsQuad = true;
				pen += width;
				previous = '\0';
				i = end;
			}
			else
			{
				font.GetCharacterInfo(text[i], out CharacterInfo info, 0, FontStyle.Normal);
				element.Box = Rect.MinMaxRect(info.minX, info.minY, info.maxX, info.maxY);
				element.Uv = new[] { info.uvBottomLeft, info.uvTopLeft, info.uvTopRight, info.uvBottomRight };
				pen += info.advance;
			}
			line.Add(element);
		}
		lines.Add(line);
		widths.Add(pen);
		alignedWidths.Add(pen - lastKerning);
		float blockWidth = widths.Max();
		float blockHeight = lineHeight + (lines.Count - 1) * lineHeight * lineSpacing;
		float left = -HalfBlock * ((int)anchor % AnchorColumns) * blockWidth;
		float top = HalfBlock * ((int)anchor / AnchorColumns) * blockHeight;
		var result = new List<Element>();
		for (int i = 0; i < lines.Count; i++)
		{
			float x = left + 0.5f * (int)alignment * (blockWidth - alignedWidths[i]);
			float baseline = top - ascent - i * lineHeight * lineSpacing;
			foreach (Element element in lines[i])
			{
				Element placed = element;
				placed.Origin += x;
				placed.Baseline = baseline;
				result.Add(placed);
			}
		}
		return result;
	}

	// Only pairs of the font's kern table can kern (see WorldTextFontBuilder);
	// those are measured from TextMesh.
	private static float Kerning(Font font, char first, char second)
	{
		FontEngine.LoadFontFace(font, font.fontSize);
		if (!FontEngine.TryGetGlyphIndex(first, out uint a) || !FontEngine.TryGetGlyphIndex(second, out uint b) || !s_kerningPairs.Contains((a, b)))
		{
			return 0f;
		}
		return WorldTextFontBuilder.LegacyKerning(font, first, second);
	}

	private static HashSet<(uint, uint)> s_kerningPairs;

	public static float Ascent(Font font)
	{
		FontEngine.LoadFontFace(font, font.fontSize);
		return FontEngine.GetFaceInfo().ascentLine;
	}

	private static float Attribute(string tag, string name)
	{
		Match match = Regex.Match(tag, "\\b" + name + "=([0-9.]+)");
		return float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
	}

	// Strings that exercise the layout in a locale: its real translations,
	// including multi-line ones, a number, an icon line and edge cases.
	public static List<string> SampleStrings(string locale, int count)
	{
		XDocument localization = XDocument.Load("Assets/Resources/localization/localization_data.bytes");
		List<string> translations = localization.Root.Elements("text")
			.Select(text => (text.Element(locale) ?? text.Element("en-EN"))?.Value)
			.Where(value => !string.IsNullOrEmpty(value))
			.Distinct()
			.ToList();
		var samples = new List<string>();
		samples.AddRange(translations.Where(t => t.Contains("\n")).OrderBy(t => t.Length).Take(count / 2));
		samples.AddRange(translations.Where(t => !t.Contains("\n")).OrderByDescending(t => t.Length).Take(count / 2));
		samples.Add("1,234,567");
		samples.Add(" 99 ");
		samples.Add("A\n");
		samples.Add("\nA\n\nBB");
		// Kerned pairs next to each other, across spaces and across a line.
		samples.Add("AVATAR TOY\nVALLEY A V\n  YA");
		samples.Add("Y. LT A\nV");
		return samples;
	}

	// The text TextMeshSpriteIcons writes for an icon line, in both forms.
	public static string LegacyIconText(string icon, string text)
	{
		return text.Replace(icon, "<quad material=1 size=64 x=0.658 y=0.697 width=0.043 height=0.045 />");
	}

	public static string CompareLayouts()
	{
		var report = new StringBuilder("World text layout against the TextMesh model\n");
		float worst = 0f;
		XDocument localization = XDocument.Load("Assets/Resources/localization/localization_data.bytes");
		Dictionary<string, string> fontNames = WorldTextFontBuilder.LocaleFontNames(localization);
		var root = new GameObject("world text parity") { hideFlags = HideFlags.HideAndDontSave };
		try
		{
			root.AddComponent<MeshRenderer>();
			TextMeshPro text = root.AddComponent<TextMeshPro>();
			Component layout = root.AddComponent(Type.GetType("RiseAndSwine.Ui.WorldTextLayout, Assembly-CSharp", true));
			text.textWrappingMode = TextWrappingModes.NoWrap;
			text.overflowMode = TextOverflowModes.Overflow;
			text.parseCtrlCharacters = false;
			text.fontFeatures = new List<OTL_FeatureTag>();
			text.rectTransform.sizeDelta = Vector2.zero;
			foreach (string locale in Locales)
			{
				Font font = Resources.Load<Font>("Localization/Fonts/" + fontNames[locale]);
				TMP_FontAsset fontAsset = Resources.Load<TMP_FontAsset>(TextFontPath(fontNames[locale]));
				text.font = fontAsset;
				text.fontSharedMaterial = fontAsset.material;
				float localeWorst = 0f;
				int cases = 0;
				var strings = SampleStrings(locale, LayoutSamplesPerLocale);
				strings.Add(" [snout] 2500 ");
				foreach (string sample in strings)
				{
					string legacyText = LegacyIconText("[snout]", sample);
					string textMeshProText = sample.Replace("[snout]", "<sprite name=\"[snout]\">");
					foreach (TextAnchor anchor in Enum.GetValues(typeof(TextAnchor)))
					{
						foreach (TextAlignment alignment in Enum.GetValues(typeof(TextAlignment)))
						{
							foreach (float lineSpacing in new[] { 1f, 0.8f })
							{
								foreach (float characterSize in new[] { 1f, 0.13f })
								{
									List<Element> expected = LegacyLayout(font, legacyText, anchor, alignment, lineSpacing);
									text.fontSize = font.fontSize * characterSize;
									text.lineSpacing = (lineSpacing - 1f) * TmpLineSpacingScale;
									layout.GetType().GetProperty("Anchor").SetValue(layout, anchor);
									layout.GetType().GetProperty("Alignment").SetValue(layout, alignment);
									text.text = textMeshProText;
									text.ForceMeshUpdate(true, true);
									TMP_TextInfo info = text.textInfo;
									float unit = characterSize * TextMeshUnitScale;
									int next = 0;
									for (int i = 0; i < info.characterCount; i++)
									{
										if (info.characterInfo[i].character == '\n')
										{
											continue;
										}
										if (next >= expected.Count)
										{
											report.AppendLine("  " + locale + ": TextMeshPro has more characters than TextMesh in \"" + sample + "\"");
											localeWorst = float.PositiveInfinity;
											break;
										}
										Element element = expected[next++];
										float error = Mathf.Max(Mathf.Abs(info.characterInfo[i].origin / unit - element.Origin), Mathf.Abs(info.characterInfo[i].baseLine / unit - element.Baseline));
										localeWorst = Mathf.Max(localeWorst, error);
									}
									if (next != expected.Count)
									{
										report.AppendLine("  " + locale + ": " + next + " of " + expected.Count + " TextMesh characters in \"" + sample + "\"");
										localeWorst = float.PositiveInfinity;
									}
									cases++;
								}
							}
						}
					}
				}
				report.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0}: {1} layouts, largest pen or baseline difference {2:0.######} font px", locale, cases, localeWorst));
				worst = Mathf.Max(worst, localeWorst);
			}
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(root);
		}
		report.AppendLine(string.Format(CultureInfo.InvariantCulture, "largest difference {0:0.######} font px", worst));
		LastLargestLayoutDifference = worst;
		return report.ToString();
	}

	public static string TextFontPath(string fontName)
	{
		return "Localization/Fonts/" + fontName + " SDF";
	}

	// Draws TextMesh and the model's mesh at 10 render pixels per font pixel
	// and compares them.
	public static string ValidateLegacyModel()
	{
		var report = new StringBuilder("TextMesh against the layout model, rendered\n");
		XDocument localization = XDocument.Load("Assets/Resources/localization/localization_data.bytes");
		Dictionary<string, string> fontNames = WorldTextFontBuilder.LocaleFontNames(localization);
		var objects = new List<UnityEngine.Object>();
		try
		{
			var cameraObject = new GameObject("camera") { hideFlags = HideFlags.HideAndDontSave };
			objects.Add(cameraObject);
			Camera camera = cameraObject.AddComponent<Camera>();
			camera.orthographic = true;
			camera.clearFlags = CameraClearFlags.SolidColor;
			camera.backgroundColor = Color.black;
			camera.cullingMask = 1 << RenderLayer;
			camera.allowMSAA = false;
			camera.allowHDR = false;
			var textObject = new GameObject("TextMesh") { hideFlags = HideFlags.HideAndDontSave, layer = RenderLayer };
			objects.Add(textObject);
			MeshRenderer textRenderer = textObject.AddComponent<MeshRenderer>();
			TextMesh textMesh = textObject.AddComponent<TextMesh>();
			textMesh.characterSize = 1f;
			var modelObject = new GameObject("model") { hideFlags = HideFlags.HideAndDontSave, layer = RenderLayer };
			objects.Add(modelObject);
			MeshRenderer modelRenderer = modelObject.AddComponent<MeshRenderer>();
			MeshFilter modelFilter = modelObject.AddComponent<MeshFilter>();
			var white = new Texture2D(WhiteTextureSize, WhiteTextureSize) { hideFlags = HideFlags.HideAndDontSave };
			objects.Add(white);
			var quadMaterial = new Material(Shader.Find("Unlit/Texture")) { mainTexture = white, hideFlags = HideFlags.HideAndDontSave };
			objects.Add(quadMaterial);
			int worst = 0;
			foreach (string fontName in fontNames.Values.Distinct().OrderBy(n => n.StartsWith("Angry") ? 0 : 1))
			{
				Font font = Resources.Load<Font>("Localization/Fonts/" + fontName);
				string locale = fontNames.First(pair => pair.Value == fontName).Key;
				textMesh.font = font;
				var strings = SampleStrings(locale, RenderSamplesPerFont);
				strings.Add(LegacyIconText("[snout]", " [snout] 2500 "));
				int fontWorst = 0;
				foreach (string sample in strings)
				{
					foreach (TextAnchor anchor in new[] { TextAnchor.UpperLeft, TextAnchor.MiddleCenter, TextAnchor.LowerRight })
					{
						foreach (TextAlignment alignment in new[] { TextAlignment.Left, TextAlignment.Center, TextAlignment.Right })
						{
							// A renderer draws its last submesh again with every extra
							// material, so the quad material only goes with quads.
							textRenderer.sharedMaterials = sample.Contains("<quad") ? new[] { font.material, quadMaterial } : new[] { font.material };
							modelRenderer.sharedMaterials = textRenderer.sharedMaterials;
							textMesh.text = sample;
							textMesh.anchor = anchor;
							textMesh.alignment = alignment;
							textMesh.lineSpacing = RenderLineSpacing;
							List<Element> layout = LegacyLayout(font, sample, anchor, alignment, RenderLineSpacing);
							Mesh mesh = ModelMesh(layout);
							objects.Add(mesh);
							modelFilter.sharedMesh = mesh;
							Bounds bounds = textRenderer.bounds;
							bounds.Encapsulate(mesh.bounds);
							camera.transform.position = new Vector3(bounds.center.x, bounds.center.y, CameraZ);
							camera.orthographicSize = bounds.extents.y + 1f;
							int width = Mathf.Min(MaxRenderSize, Mathf.CeilToInt((bounds.size.x + RenderMargin) * PixelsPerUnit));
							int height = Mathf.Min(MaxRenderSize, Mathf.CeilToInt((bounds.size.y + RenderMargin) * PixelsPerUnit));
							camera.aspect = (float)width / height;
							camera.orthographicSize = (height / PixelsPerUnit) * 0.5f;
							modelObject.SetActive(false);
							textObject.SetActive(true);
							Color32[] legacy = Render(camera, width, height);
							textObject.SetActive(false);
							modelObject.SetActive(true);
							Color32[] model = Render(camera, width, height);
							int caseWorst = LargestChannelDifference(legacy, model);
							if (caseWorst > 1)
							{
								report.AppendLine("    " + caseWorst + " " + anchor + " " + alignment + " \"" + sample.Replace("\n", "\\n") + "\"");
							}
							fontWorst = Mathf.Max(fontWorst, caseWorst);
						}
					}
				}
				report.AppendLine("  " + fontName + ": largest pixel difference " + fontWorst);
				worst = Mathf.Max(worst, fontWorst);
			}
			report.AppendLine("largest pixel difference " + worst);
			LastLargestPixelDifference = worst;
		}
		finally
		{
			foreach (UnityEngine.Object created in objects)
			{
				UnityEngine.Object.DestroyImmediate(created);
			}
		}
		return report.ToString();
	}

	// The largest difference of a red, green or blue value between two
	// renders of the same size. Written out without Mathf.Max: its
	// four-argument overload takes a params array, one allocation per pixel
	// of every render compared, which was most of the time of
	// WorldTextLayoutTests.TextMeshMatchesTheLayoutModel (12-09: 90 s with it,
	// 15 s without).
	private static int LargestChannelDifference(Color32[] first, Color32[] second)
	{
		int largest = 0;
		for (int i = 0; i < first.Length; i++)
		{
			Color32 a = first[i];
			Color32 b = second[i];
			int red = a.r > b.r ? a.r - b.r : b.r - a.r;
			int green = a.g > b.g ? a.g - b.g : b.g - a.g;
			int blue = a.b > b.b ? a.b - b.b : b.b - a.b;
			if (red > largest)
			{
				largest = red;
			}
			if (green > largest)
			{
				largest = green;
			}
			if (blue > largest)
			{
				largest = blue;
			}
		}
		return largest;
	}

	// Every pair of letters, digits and common punctuation: the kerning
	// TextMesh applies and the font asset's pair, in font pixels.
	public static string CompareKerning()
	{
		var report = new StringBuilder("Kerning: TextMesh against the font assets\n");
		XDocument localization = XDocument.Load("Assets/Resources/localization/localization_data.bytes");
		const string characters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .,'!?-:";
		foreach (string fontName in WorldTextFontBuilder.LocaleFontNames(localization).Values.Distinct())
		{
			Font font = Resources.Load<Font>("Localization/Fonts/" + fontName);
			TMP_FontAsset fontAsset = Resources.Load<TMP_FontAsset>(TextFontPath(fontName));
			float toLegacy = (float)font.fontSize / fontAsset.faceInfo.pointSize;
			var pairs = new Dictionary<(uint, uint), float>();
			foreach (UnityEngine.TextCore.LowLevel.GlyphPairAdjustmentRecord record in fontAsset.fontFeatureTable.glyphPairAdjustmentRecords)
			{
				pairs[(record.firstAdjustmentRecord.glyphIndex, record.secondAdjustmentRecord.glyphIndex)] = record.firstAdjustmentRecord.glyphValueRecord.xAdvance * toLegacy;
			}
			int kerned = 0;
			int compared = 0;
			foreach (char first in characters)
			{
				foreach (char second in characters)
				{
					if (!fontAsset.characterLookupTable.TryGetValue(first, out TMP_Character a) || !fontAsset.characterLookupTable.TryGetValue(second, out TMP_Character b))
					{
						continue;
					}
					int legacy = WorldTextFontBuilder.LegacyKerning(font, first, second);
					pairs.TryGetValue((a.glyphIndex, b.glyphIndex), out float asset);
					compared++;
					if (legacy != 0)
					{
						kerned++;
					}
					if (Mathf.Abs(legacy - asset) > KerningTolerance)
					{
						report.AppendLine("  " + fontName + ": \"" + first + second + "\" differs: TextMesh " + legacy + ", font asset " + asset);
					}
				}
			}
			report.AppendLine("  " + fontName + ": " + compared + " pairs, " + kerned + " kerned by TextMesh");
		}
		return report.ToString();
	}

	// The overlay preset draws over a nearer opaque quad. The depth-tested
	// presets draw text in front of it and are occluded behind it.
	public static string CompareDepth()
	{
		var report = new StringBuilder("Depth test of the world text presets\n");
		var objects = new List<UnityEngine.Object>();
		try
		{
			var cameraObject = new GameObject("camera") { hideFlags = HideFlags.HideAndDontSave };
			objects.Add(cameraObject);
			Camera camera = cameraObject.AddComponent<Camera>();
			camera.orthographic = true;
			camera.orthographicSize = DepthCheckOrthographicSize;
			camera.transform.position = new Vector3(0f, 0f, CameraZ);
			camera.clearFlags = CameraClearFlags.SolidColor;
			camera.backgroundColor = Color.black;
			camera.cullingMask = 1 << RenderLayer;
			camera.allowMSAA = false;
			GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
			quad.hideFlags = HideFlags.HideAndDontSave;
			quad.layer = RenderLayer;
			objects.Add(quad);
			UnityEngine.Object.DestroyImmediate(quad.GetComponent<Collider>());
			quad.transform.position = new Vector3(0f, 0f, -1f);
			quad.transform.localScale = new Vector3(BackgroundQuadSize, BackgroundQuadSize, 1f);
			var opaque = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Color.blue, hideFlags = HideFlags.HideAndDontSave };
			objects.Add(opaque);
			quad.GetComponent<MeshRenderer>().sharedMaterial = opaque;
			TMP_FontAsset fontAsset = Resources.Load<TMP_FontAsset>(TextFontPath("CCBattleCryRegular"));
			foreach (var (materialName, visibleBehind) in new[]
			{
				("Font Material", true), ("PartCounterText", false), ("LeaderboardFontWhite", false),
			})
			{
				var tmpObject = new GameObject("TextMeshPro") { hideFlags = HideFlags.HideAndDontSave, layer = RenderLayer };
				objects.Add(tmpObject);
				tmpObject.AddComponent<MeshRenderer>();
				TextMeshPro text = tmpObject.AddComponent<TextMeshPro>();
				text.font = fontAsset;
				Material preset = AssetDatabase.LoadAssetAtPath<Material>(WorldTextConverter.PresetFolder + "/" + materialName + " (" + fontAsset.name + ").mat");
				if (preset == null)
				{
					report.AppendLine("  " + materialName + " is missing - differs");
					tmpObject.SetActive(false);
					continue;
				}
				text.fontSharedMaterial = preset;
				text.text = "WWW";
				text.fontSize = DepthCheckFontSize;
				text.alignment = TextAlignmentOptions.Center;
				text.rectTransform.sizeDelta = Vector2.zero;
				text.color = Color.white;
				text.ForceMeshUpdate(true, true);
				bool drawnBehind = Visible(camera) > 0;
				tmpObject.transform.position = new Vector3(0f, 0f, InFrontZ);
				bool drawnInFront = Visible(camera) > 0;
				tmpObject.SetActive(false);
				bool same = drawnBehind == visibleBehind && drawnInFront;
				report.AppendLine("  " + materialName + ": " + (same ? "expected depth behavior" : "differs"));
			}
		}
		finally
		{
			foreach (UnityEngine.Object created in objects)
			{
				UnityEngine.Object.DestroyImmediate(created);
			}
		}
		return report.ToString();
	}

	// Pixels of white text over the blue quad.
	private static int Visible(Camera camera)
	{
		int visible = 0;
		foreach (Color32 pixel in Render(camera, VisibilityRenderSize, VisibilityRenderSize))
		{
			if (pixel.r > BrightChannel && pixel.g > BrightChannel)
			{
				visible++;
			}
		}
		return visible;
	}

	private static Mesh ModelMesh(List<Element> layout)
	{
		var vertices = new List<Vector3>();
		var uvs = new List<Vector2>();
		var glyphs = new List<int>();
		var quads = new List<int>();
		foreach (Element element in layout)
		{
			int first = vertices.Count;
			Rect box = element.Box;
			vertices.Add(new Vector3(element.Origin + box.xMin, element.Baseline + box.yMin) * TextMeshUnitScale);
			vertices.Add(new Vector3(element.Origin + box.xMin, element.Baseline + box.yMax) * TextMeshUnitScale);
			vertices.Add(new Vector3(element.Origin + box.xMax, element.Baseline + box.yMax) * TextMeshUnitScale);
			vertices.Add(new Vector3(element.Origin + box.xMax, element.Baseline + box.yMin) * TextMeshUnitScale);
			uvs.AddRange(element.Uv);
			(element.IsQuad ? quads : glyphs).AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + QuadLastCorner });
		}
		var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, subMeshCount = quads.Count > 0 ? 2 : 1 };
		mesh.SetVertices(vertices);
		mesh.SetUVs(0, uvs);
		mesh.SetColors(Enumerable.Repeat(Color.white, vertices.Count).ToList());
		mesh.SetTriangles(glyphs, 0);
		if (quads.Count > 0)
		{
			mesh.SetTriangles(quads, 1);
		}
		return mesh;
	}

	private static Color32[] Render(Camera camera, int width, int height)
	{
		RenderTexture target = RenderTexture.GetTemporary(width, height, DepthBufferBits, RenderTextureFormat.ARGB32);
		camera.targetTexture = target;
		camera.Render();
		RenderTexture active = RenderTexture.active;
		RenderTexture.active = target;
		var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
		image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
		RenderTexture.active = active;
		camera.targetTexture = null;
		RenderTexture.ReleaseTemporary(target);
		Color32[] pixels = image.GetPixels32();
		UnityEngine.Object.DestroyImmediate(image);
		return pixels;
	}
}
