using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

/// <summary>Builds the TextMeshPro font assets of converted world text.</summary>
// Builds the static TextMeshPro font assets that converted world text uses,
// one for every legacy locale font and one for every bundled CJK fallback, from
// the font files the game already ships:
//
//   unity command script eval 'return WorldTextFontBuilder.Build();' --project-path <project>
//   (or Tools > Rise and Swine > World Text > Build Font Assets)
//
// A font asset sits next to its legacy font in Resources/localization/fonts as
// "<font name> SDF", the name Localizer.GetTextFont loads. Its character set is
// everything a player can see in that font: printable ASCII, Latin-1 and every
// translation of the locales that use it (a missing translation falls back to
// English, see Localizer). Characters the legacy font lacks go to the asset of
// the bundled fallback font the legacy font falls back to, as they did.
//
// Layout must not move (see WorldTextLayout), so the assets describe the legacy
// font, not the font file:
// - every glyph advances by the legacy font's integer advance at its import
//   size (Unity rounds advances, TextMeshPro would not), fallback glyphs
//   included, which the legacy font reports through its fallback chain;
// - the ascent line is the face's ascender at that size and the line height
//   the legacy line height (Font.lineHeight), as TextMesh used them;
// - kerning pairs are exactly the ones TextMesh applies. TextMesh kerns with
//   the font's 'kern' table only (AngryBirds has one; CC Battle Cry and the
//   CJK fallbacks do not), in whole pixels, so every pair of the table is
//   measured from TextMesh itself (WorldTextLayoutTests checks every pair of
//   the Latin fonts against TextMesh). WorldTextLayout applies them the way
//   TextMesh did, which TextMeshPro cannot (see there).
// The glyph shapes are the face's own, rendered as signed distance fields at
// SamplingPointSize, and the glyph boxes are the whole-pixel boxes those
// images were drawn in, so ink sits where the legacy bitmap had it.
//
// The atlas is written as a PNG next to the asset and imported as a
// single-channel alpha texture: a PNG is a fraction of the size Unity's YAML
// would give an embedded texture.
public static class WorldTextFontBuilder
{
	public const int SamplingPointSize = 48;

	// The signed distance spread in sampled pixels. Glyph edges only need a
	// few; world text has no outline or underlay.
	public const int Padding = 6;

	public const string FontFolder = "Assets/Resources/localization/fonts";

	// Player names and mod text can carry characters the static atlases do not
	// include. WorldTextFontFallbacks builds a bounded dynamic twin of each
	// static asset from the same source font at startup, in memory, so no
	// asset file is written while the game runs.

	private const string LocalizationPath = "Assets/Resources/localization/localization_data.bytes";

	// Every font gets printable ASCII and Latin-1 whatever the texts use, and
	// the glyph scan tries every code point from the space to the end of plane 2.
	private const int FirstPrintable = 0x20;

	private const int LastAscii = 0x7E;

	private const int Latin1Start = 0xA0;

	private const int Latin1End = 0xFF;

	private const int LastScannedCodePoint = 0x2FFFF;

	// The OpenType layout KernTablePairs reads, all big-endian: numTables at 4,
	// table records of 16 bytes from 12 (a 4-byte tag, then the table's offset
	// at 8); a 'kern' table has a 4-byte header, then subtables whose coverage
	// is at 4 (format in its high byte) and pair count at 6, with 6-byte pairs
	// from 14.
	private const int BitsPerByte = 8;

	private const int NumTablesOffset = 4;

	private const int TableRecordsStart = 12;

	private const int TableRecordSize = 16;

	private const int TagLength = 4;

	private const int TableOffsetField = 8;

	// The last of the offset's four bytes, and the shift of its first.
	private const int TableOffsetLowByte = TableOffsetField + 3;

	private const int HighByteShift = 3 * BitsPerByte;

	private const int KernHeaderSize = 4;

	private const int CoverageField = 4;

	private const int PairCountField = 6;

	private const int PairsStart = 14;

	private const int KernPairSize = 6;

	// A TextMesh with character size 1 draws one font pixel per tenth of a unit.
	private const float FontPixelsPerUnit = 10f;

	private static readonly string[] Locales = { "en-EN", "fr-FR", "it-IT", "de-DE", "es-ES", "zh-CN", "zh-TW", "ja-JP" };

	[MenuItem("Tools/Rise and Swine/World Text/Build Font Assets")]
	private static void BuildFromMenu()
	{
		Debug.Log(Build());
	}

	public static string Build()
	{
		s_glyphs.Clear();
		var report = new StringBuilder();
		XDocument localization = XDocument.Load(LocalizationPath);
		Dictionary<string, string> fontNames = LocaleFontNames(localization);
		var fonts = new List<FontPlan>();
		foreach (string fontName in fontNames.Values.Distinct())
		{
			Font legacy = Resources.Load<Font>("Localization/Fonts/" + fontName);
			if (legacy == null)
			{
				throw new InvalidOperationException("Localization names the font " + fontName + ", which is not in " + FontFolder);
			}
			var plan = new FontPlan { Name = fontName, Legacy = legacy };
			foreach (KeyValuePair<string, string> pair in fontNames)
			{
				if (pair.Value == fontName)
				{
					plan.Characters.UnionWith(VisibleCharacters(localization, pair.Key));
				}
			}
			for (int c = FirstPrintable; c <= LastAscii; c++)
			{
				plan.Characters.Add(c);
			}
			for (int c = Latin1Start; c <= Latin1End; c++)
			{
				plan.Characters.Add(c);
			}
			fonts.Add(plan);
		}

		// Which face draws each character: the legacy font if it has the
		// glyph, otherwise the first bundled fallback that has it.
		var fallbackPlans = new Dictionary<Font, FontPlan>();
		foreach (FontPlan plan in fonts)
		{
			var fallbacks = new List<FontPlan>();
			foreach (Font fallback in Fallbacks(plan.Legacy))
			{
				if (!fallbackPlans.TryGetValue(fallback, out FontPlan fallbackPlan))
				{
					fallbackPlan = new FontPlan { Name = fallback.name, Legacy = fallback, Primary = plan.Legacy };
					fallbackPlans.Add(fallback, fallbackPlan);
				}
				else if (fallbackPlan.Primary != plan.Legacy)
				{
					throw new InvalidOperationException(fallback.name + " is a fallback of two locale fonts; its advances would have to come from both");
				}
				fallbacks.Add(fallbackPlan);
			}
			plan.Fallbacks = fallbacks;
			var characters = new SortedSet<int>(plan.Characters);
			plan.Characters.Clear();
			foreach (int c in characters)
			{
				if (HasGlyph(plan.Legacy, c))
				{
					plan.Characters.Add(c);
					continue;
				}
				FontPlan owner = fallbacks.FirstOrDefault(f => HasGlyph(f.Legacy, c));
				if (owner != null)
				{
					owner.Characters.Add(c);
				}
				else if (!char.IsWhiteSpace((char)c) && !char.IsControl((char)c))
				{
					plan.Missing.Add(c);
				}
			}
		}

		var built = new Dictionary<FontPlan, TMP_FontAsset>();
		foreach (FontPlan plan in fallbackPlans.Values.Concat(fonts))
		{
			FontPlan primary = plan.Primary == null ? plan : fonts.First(f => f.Legacy == plan.Primary);
			built[plan] = BuildAsset(plan, primary.Legacy, report);
		}
		foreach (FontPlan plan in fallbackPlans.Values)
		{
			built[plan].fallbackFontAssetTable = new List<TMP_FontAsset>();
			EditorUtility.SetDirty(built[plan]);
		}
		foreach (FontPlan plan in fonts)
		{
			TMP_FontAsset asset = built[plan];
			// The committed chain holds only the bundled static fallbacks; the
			// runtime adds each font's dynamic twin ahead of them.
			asset.fallbackFontAssetTable = plan.Fallbacks.Select(f => built[f]).ToList();
			EditorUtility.SetDirty(asset);
			if (plan.Missing.Count > 0)
			{
				report.AppendLine("  " + plan.Name + ": no bundled glyph for " + string.Join(" ", plan.Missing.Select(c => "U+" + c.ToString("X4"))));
			}
		}
		WorldTextSettings.Apply(defaultFontAsset: built[fonts.First(f => f.Name == fontNames["en-EN"])]);
		AssetDatabase.SaveAssets();
		return "World text font assets\n" + report;
	}

	// Locale -> the font name localization_data gives it.
	public static Dictionary<string, string> LocaleFontNames(XDocument localization)
	{
		var result = new Dictionary<string, string>();
		foreach (XElement language in localization.Root.Element("languages").Elements())
		{
			result[language.Name.LocalName] = language.Element("font").Value;
		}
		return result;
	}

	// The strings Localizer can hand out for a locale: its translation, or the
	// English one where it has none, or the text id where both are empty.
	public static IEnumerable<int> VisibleCharacters(XDocument localization, string locale)
	{
		foreach (XElement text in localization.Root.Elements("text"))
		{
			XElement element = text.Element(locale) ?? text.Element("en-EN");
			string value = element != null ? element.Value : string.Empty;
			if (string.IsNullOrEmpty(value))
			{
				value = text.Element("text_id").Value;
			}
			for (int i = 0; i < value.Length; i++)
			{
				int c = char.ConvertToUtf32(value, i);
				if (char.IsSurrogatePair(value, i))
				{
					i++;
				}
				if (c >= FirstPrintable)
				{
					yield return c;
				}
			}
		}
	}

	private static IEnumerable<Font> Fallbacks(Font legacy)
	{
		var importer = (TrueTypeFontImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(legacy));
		foreach (Font fallback in importer.fontReferences)
		{
			if (fallback != null && fallback != legacy)
			{
				yield return fallback;
			}
		}
	}

	private static bool HasGlyph(Font font, int c)
	{
		if (!s_glyphs.TryGetValue(font, out HashSet<int> glyphs))
		{
			glyphs = new HashSet<int>();
			FontEngine.LoadFontFace(font, SamplingPointSize);
			for (int candidate = FirstPrintable; candidate <= LastScannedCodePoint; candidate++)
			{
				if (FontEngine.TryGetGlyphIndex((uint)candidate, out uint index) && index != 0)
				{
					glyphs.Add(candidate);
				}
			}
			s_glyphs.Add(font, glyphs);
		}
		return glyphs.Contains(c);
	}

	private static readonly Dictionary<Font, HashSet<int>> s_glyphs = new Dictionary<Font, HashSet<int>>();

	private static TMP_FontAsset BuildAsset(FontPlan plan, Font legacyPrimary, StringBuilder report)
	{
		string characters = string.Concat(plan.Characters.Select(char.ConvertFromUtf32));
		TMP_FontAsset fresh = null;
		Vector2Int size = default;
		// The smallest page that holds every glyph.
		foreach (Vector2Int candidate in AtlasSizes)
		{
			fresh = TMP_FontAsset.CreateFontAsset(plan.Legacy, SamplingPointSize, Padding, GlyphRenderMode.SDFAA, candidate.x, candidate.y, AtlasPopulationMode.Dynamic, false);
			if (fresh.TryAddCharacters(characters, out string notAdded))
			{
				size = candidate;
				break;
			}
			UnityEngine.Object.DestroyImmediate(fresh.atlasTextures[0]);
			UnityEngine.Object.DestroyImmediate(fresh.material);
			UnityEngine.Object.DestroyImmediate(fresh);
			fresh = null;
		}
		if (fresh == null)
		{
			throw new InvalidOperationException(plan.Name + ": " + plan.Characters.Count + " characters do not fit in one 2048x2048 atlas");
		}

		// Advances and face lines of the legacy font (see the class comment).
		float toSampled = (float)SamplingPointSize / legacyPrimary.fontSize;
		legacyPrimary.RequestCharactersInTexture(characters, 0, FontStyle.Normal);
		var advances = new Dictionary<uint, int>();
		foreach (TMP_Character character in fresh.characterTable)
		{
			if (!legacyPrimary.GetCharacterInfo((char)character.unicode, out CharacterInfo info, 0, FontStyle.Normal))
			{
				throw new InvalidOperationException(legacyPrimary.name + " has no metrics for U+" + character.unicode.ToString("X4"));
			}
			if (advances.TryGetValue(character.glyphIndex, out int advance) && advance != info.advance)
			{
				throw new InvalidOperationException(plan.Name + ": glyph " + character.glyphIndex + " has two legacy advances");
			}
			advances[character.glyphIndex] = info.advance;
			// The font engine draws a glyph's distance field into a box of
			// whole pixels around its outline, but reports the outline's own
			// fractional box; TextMeshPro stretches the image over the latter,
			// which drew every glyph about 4% narrow and up to a pixel to the
			// left. The metrics describe the image's box instead, so ink lands
			// where the outline is.
			GlyphMetrics metrics = character.glyph.metrics;
			GlyphRect rect = character.glyph.glyphRect;
			character.glyph.metrics = new GlyphMetrics(rect.width, rect.height, Mathf.Floor(metrics.horizontalBearingX), Mathf.Ceil(metrics.horizontalBearingY), info.advance * toSampled);
		}
		FontEngine.LoadFontFace(legacyPrimary, legacyPrimary.fontSize);
		FaceInfo legacyFace = FontEngine.GetFaceInfo();
		FaceInfo face = fresh.faceInfo;
		face.ascentLine = legacyFace.ascentLine * toSampled;
		face.lineHeight = legacyPrimary.lineHeight * toSampled;
		face.descentLine = face.ascentLine - face.lineHeight;
		fresh.faceInfo = face;
		fresh.fontFeatureTable.glyphPairAdjustmentRecords.Clear();
		int pairs = 0;
		HashSet<(uint, uint)> kernedGlyphs = KernTablePairs(AssetDatabase.GetAssetPath(plan.Legacy));
		foreach (TMP_Character first in fresh.characterTable)
		{
			foreach (TMP_Character second in fresh.characterTable)
			{
				if (!kernedGlyphs.Contains((first.glyphIndex, second.glyphIndex)))
				{
					continue;
				}
				int kerning = LegacyKerning(legacyPrimary, (char)first.unicode, (char)second.unicode);
				if (kerning != 0)
				{
					fresh.fontFeatureTable.glyphPairAdjustmentRecords.Add(new GlyphPairAdjustmentRecord(
						new GlyphAdjustmentRecord(first.glyphIndex, new GlyphValueRecord(0f, 0f, kerning * toSampled, 0f)),
						new GlyphAdjustmentRecord(second.glyphIndex, new GlyphValueRecord())));
					pairs++;
				}
			}
		}
		fresh.atlasPopulationMode = AtlasPopulationMode.Static;

		string assetPath = FontFolder + "/" + plan.Name + " SDF.asset";
		Texture2D atlas = WriteAtlas(fresh.atlasTextures[0], FontFolder + "/" + plan.Name + " SDF Atlas.png");
		fresh.atlasTextures = new[] { atlas };
		Material material = fresh.material;
		material.name = plan.Name + " SDF Material";
		material.SetTexture(ShaderUtilities.ID_MainTex, atlas);

		TMP_FontAsset asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
		if (asset == null)
		{
			fresh.name = plan.Name + " SDF";
			AssetDatabase.CreateAsset(fresh, assetPath);
			AssetDatabase.AddObjectToAsset(material, fresh);
			asset = fresh;
		}
		else
		{
			// Rebuilt in place, so that every reference to the asset and its
			// material stays valid.
			Material kept = asset.material;
			EditorUtility.CopySerialized(fresh, asset);
			asset.name = plan.Name + " SDF";
			EditorUtility.CopySerialized(material, kept);
			asset.material = kept;
		}
		var serialized = new SerializedObject(asset);
		serialized.FindProperty("m_SourceFontFile").objectReferenceValue = null;
		serialized.ApplyModifiedPropertiesWithoutUndo();
		asset.ReadFontAssetDefinition();
		// TextMeshPro writes the material's scale ratios from the shader's
		// gradient settings the first time a text draws (ShaderUtilities
		// .UpdateShaderRatios). Write the same values now, so a play mode or
		// test run finds them unchanged and never dirties the asset.
		if (asset.material != null)
		{
			ShaderUtilities.UpdateShaderRatios(asset.material);
			EditorUtility.SetDirty(asset.material);
		}
		EditorUtility.SetDirty(asset);
		report.AppendLine(string.Format("  {0}: {1} characters, {2} glyphs, {3} kerning pairs, {4}x{5} atlas", plan.Name, plan.Characters.Count, asset.glyphTable.Count, pairs, size.x, size.y));
		return asset;
	}

	// The glyph pairs of a font file's 'kern' table (format 0 subtables, the
	// kind FreeType reads), empty when it has none.
	public static HashSet<(uint, uint)> KernTablePairs(string fontPath)
	{
		var pairs = new HashSet<(uint, uint)>();
		byte[] data = File.ReadAllBytes(fontPath);
		int U16(int offset) => (data[offset] << BitsPerByte) | data[offset + 1];
		int tables = U16(NumTablesOffset);
		for (int i = 0; i < tables; i++)
		{
			int record = TableRecordsStart + TableRecordSize * i;
			if (Encoding.ASCII.GetString(data, record, TagLength) != "kern")
			{
				continue;
			}
			int table = (data[record + TableOffsetField] << HighByteShift) | (data[record + (TableOffsetField + 1)] << 2 * BitsPerByte) | (data[record + (TableOffsetField + 2)] << BitsPerByte) | data[record + TableOffsetLowByte];
			int subtables = U16(table + 2);
			int subtable = table + KernHeaderSize;
			for (int j = 0; j < subtables; j++)
			{
				int length = U16(subtable + 2);
				int coverage = U16(subtable + CoverageField);
				if ((coverage >> BitsPerByte) == 0 && (coverage & 1) == 1)
				{
					int count = U16(subtable + PairCountField);
					for (int k = 0; k < count; k++)
					{
						int pair = subtable + PairsStart + KernPairSize * k;
						pairs.Add(((uint)U16(pair), (uint)U16(pair + 2)));
					}
				}
				subtable += length;
			}
		}
		return pairs;
	}

	// How far TextMesh moves the second character of a pair, in pixels of the
	// font at its import size: the pair's width less the two advances. A
	// fresh TextMesh each time: one that is reused reports stale bounds
	// after some texts.
	public static int LegacyKerning(Font font, char first, char second)
	{
		if (first == '\n' || second == '\n')
		{
			return 0;
		}
		var probe = new GameObject("kerning probe") { hideFlags = HideFlags.HideAndDontSave };
		try
		{
			MeshRenderer renderer = probe.AddComponent<MeshRenderer>();
			TextMesh textMesh = probe.AddComponent<TextMesh>();
			textMesh.characterSize = 1f;
			textMesh.font = font;
			font.RequestCharactersInTexture(string.Concat(first, second), 0, FontStyle.Normal);
			textMesh.text = string.Concat(first, second);
			font.GetCharacterInfo(first, out CharacterInfo a, 0, FontStyle.Normal);
			font.GetCharacterInfo(second, out CharacterInfo b, 0, FontStyle.Normal);
			return Mathf.RoundToInt(renderer.bounds.size.x * FontPixelsPerUnit - a.advance - b.advance);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(probe);
		}
	}

	private static readonly Vector2Int[] AtlasSizes =
	{
		new Vector2Int(256, 256), new Vector2Int(512, 256), new Vector2Int(512, 512), new Vector2Int(1024, 512),
		new Vector2Int(1024, 1024), new Vector2Int(2048, 1024), new Vector2Int(2048, 2048),
	};

	private static Texture2D WriteAtlas(Texture2D source, string path)
	{
		Color32[] alpha = source.GetPixels32();
		var gray = new Texture2D(source.width, source.height, TextureFormat.R8, false);
		var pixels = new byte[alpha.Length];
		for (int i = 0; i < alpha.Length; i++)
		{
			pixels[i] = alpha[i].a;
		}
		gray.SetPixelData(pixels, 0);
		File.WriteAllBytes(path, gray.EncodeToPNG());
		UnityEngine.Object.DestroyImmediate(gray);
		AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
		var importer = (TextureImporter)AssetImporter.GetAtPath(path);
		importer.textureType = TextureImporterType.SingleChannel;
		var settings = new TextureImporterSettings();
		importer.ReadTextureSettings(settings);
		settings.singleChannelComponent = TextureImporterSingleChannelComponent.Alpha;
		importer.SetTextureSettings(settings);
		importer.alphaSource = TextureImporterAlphaSource.FromGrayScale;
		importer.sRGBTexture = false;
		importer.mipmapEnabled = false;
		importer.isReadable = false;
		importer.npotScale = TextureImporterNPOTScale.None;
		importer.wrapMode = TextureWrapMode.Clamp;
		importer.filterMode = FilterMode.Bilinear;
		importer.maxTextureSize = Mathf.Max(source.width, source.height);
		importer.textureCompression = TextureImporterCompression.Uncompressed;
		var platform = importer.GetDefaultPlatformTextureSettings();
		platform.format = TextureImporterFormat.Alpha8;
		importer.SetPlatformTextureSettings(platform);
		importer.SaveAndReimport();
		return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
	}

	private sealed class FontPlan
	{
		public string Name;
		public Font Legacy;
		// The locale font a fallback serves, whose advances it takes.
		public Font Primary;
		public List<FontPlan> Fallbacks = new List<FontPlan>();
		public readonly HashSet<int> Characters = new HashSet<int>();
		public readonly SortedSet<int> Missing = new SortedSet<int>();
	}
}
