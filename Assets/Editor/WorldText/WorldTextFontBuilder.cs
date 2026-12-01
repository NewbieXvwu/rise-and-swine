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

	// Player names and mod text can carry characters no vanilla translation
	// uses, which the static atlases do not include. Each font gets a bounded
	// dynamic asset built from the same source font, kept out of the static
	// atlas (a vanilla string never reaches it, so the screenshot baseline
	// cannot change).
	public const string PlayerNameSuffix = " Names SDF";

	private const int PlayerNameAtlasSize = 1024;

	private const string LocalizationPath = "Assets/Resources/localization/localization_data.bytes";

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
			for (int c = 0x20; c <= 0x7E; c++)
			{
				plan.Characters.Add(c);
			}
			for (int c = 0xA0; c <= 0xFF; c++)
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
		var playerNames = new Dictionary<FontPlan, TMP_FontAsset>();
		foreach (FontPlan plan in built.Keys)
		{
			playerNames[plan] = BuildPlayerNameAsset(plan, report);
		}
		// A bundled CJK fallback is a static asset too: if a player name uses a
		// character its atlas lacks (and its font has), the dynamic twin fills
		// it in.
		foreach (FontPlan plan in fallbackPlans.Values)
		{
			built[plan].fallbackFontAssetTable = new List<TMP_FontAsset> { playerNames[plan] };
			EditorUtility.SetDirty(built[plan]);
		}
		foreach (FontPlan plan in fonts)
		{
			TMP_FontAsset asset = built[plan];
			// The dynamic twin comes first, so a Latin name keeps the locale
			// font's design; the legacy bundled fallbacks follow, as they did.
			var chain = new List<TMP_FontAsset> { playerNames[plan] };
			foreach (FontPlan fallback in plan.Fallbacks)
			{
				chain.Add(built[fallback]);
				chain.Add(playerNames[fallback]);
			}
			asset.fallbackFontAssetTable = chain;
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

	// A dynamic twin of a static asset: same source font, same sampling, one
	// bounded atlas, no baked characters. TextMeshPro adds a glyph the static
	// atlas lacks (a Polish "Ł", a Cyrillic name, mod text) from this font, so
	// the character keeps the original design instead of an OS font's. The
	// plan's "Font assets" section calls this the bounded dynamic fallback.
	private static TMP_FontAsset BuildPlayerNameAsset(FontPlan plan, StringBuilder report)
	{
		string path = FontFolder + "/" + plan.Name + PlayerNameSuffix + ".asset";
		TMP_FontAsset asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
		bool created = asset == null;
		if (created)
		{
			asset = TMP_FontAsset.CreateFontAsset(plan.Legacy, SamplingPointSize, Padding, GlyphRenderMode.SDFAA, PlayerNameAtlasSize, PlayerNameAtlasSize, AtlasPopulationMode.Dynamic, false);
			if (asset == null)
			{
				throw new InvalidOperationException("TextMeshPro cannot build a dynamic font asset for " + plan.Name);
			}
			asset.name = plan.Name + PlayerNameSuffix;
			AssetDatabase.CreateAsset(asset, path);
			if (asset.material != null)
			{
				asset.material.name = asset.name + " Material";
				AssetDatabase.AddObjectToAsset(asset.material, asset);
			}
			if (asset.atlasTextures != null)
			{
				for (int i = 0; i < asset.atlasTextures.Length; i++)
				{
					if (asset.atlasTextures[i] == null)
					{
						continue;
					}
					asset.atlasTextures[i].name = asset.name + " Atlas " + i;
					AssetDatabase.AddObjectToAsset(asset.atlasTextures[i], asset);
				}
			}
		}
		asset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
		asset.isMultiAtlasTexturesEnabled = false;
		asset.fallbackFontAssetTable = new List<TMP_FontAsset>();
		EditorUtility.SetDirty(asset);
		report.AppendLine("  " + plan.Name + ": " + (created ? "built " : "kept ") + "the dynamic player-name fallback " + path);
		return asset;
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
				if (c >= 0x20)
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
			for (int candidate = 0x20; candidate <= 0x2FFFF; candidate++)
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
		int U16(int offset) => (data[offset] << 8) | data[offset + 1];
		int tables = U16(4);
		for (int i = 0; i < tables; i++)
		{
			int record = 12 + 16 * i;
			if (Encoding.ASCII.GetString(data, record, 4) != "kern")
			{
				continue;
			}
			int table = (data[record + 8] << 24) | (data[record + 9] << 16) | (data[record + 10] << 8) | data[record + 11];
			int subtables = U16(table + 2);
			int subtable = table + 4;
			for (int j = 0; j < subtables; j++)
			{
				int length = U16(subtable + 2);
				int coverage = U16(subtable + 4);
				if ((coverage >> 8) == 0 && (coverage & 1) == 1)
				{
					int count = U16(subtable + 6);
					for (int k = 0; k < count; k++)
					{
						int pair = subtable + 14 + 6 * k;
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
			return Mathf.RoundToInt(renderer.bounds.size.x * 10f - a.advance - b.advance);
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
