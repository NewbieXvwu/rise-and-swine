using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace RiseAndSwine.Ui
{
	// Puts every character of a TextMeshPro text where the legacy TextMesh it
	// replaced put it, so that converting a text moves nothing.
	//
	// TextMesh lays out a block of lines:
	// - the pen advances by each character's advance (the font assets carry
	//   TextMesh's integer advances, see WorldTextFontBuilder), and before a
	//   character by the font's kerning with the previous character that is not
	//   a space, tab or line feed. So a kerned pair kerns across spaces and across
	//   a line break ("A V", "A\nV"), and an inline icon ends the pair;
	// - a line is as wide as its pen, spaces at either end included, but it is
	//   aligned as if it were wider by the kerning before its last character;
	// - the block is as wide as its widest line and as tall as one line height
	//   plus one line advance (line height x lineSpacing) per further line, an
	//   empty last line included;
	// - the anchor picks a point of that block, the alignment places every line
	//   inside it, and the first baseline sits one ascent below the block's top.
	// TextMesh's output was measured against this model pixel for pixel
	// (WorldTextLayoutTests). TextMeshPro aligns on the visible characters of a
	// line and on each font's ascender, and kerns only neighbours, so once it has
	// laid the text out, and before the mesh is uploaded, every character is moved
	// to its TextMesh position. Converted texts leave TextMeshPro's own kerning
	// off; this applies the font asset's pairs instead.
	//
	// The renderer's bounds are TextMesh's too: the block, not the glyph quads.
	// Code that reads a text's renderer bounds gets what it got before, and
	// renderers that tie on sorting layer, order and depth (a text and its
	// shadow) are drawn in the same order.
	//
	// TextMesh's offsetZ moves the glyphs (and the bounds) along the local z
	// axis, at any character size; here too.
	//
	// TextMesh draws nothing for control characters other than the line feed
	// (C0, DEL and C1: two French translations start with U+0090) and gives them
	// no width (DEL only until something has put the AngryBirds font's DEL glyph
	// in its texture; no game text has one); TextMeshPro would draw its
	// missing-glyph box. They are left out of what TextMeshPro lays out, and the
	// text itself keeps them.
	//
	// The font asset's face describes the legacy font: its ascent line is the
	// legacy ascent and its line height the legacy line height (the font size).
	[ExecuteAlways]
	[DisallowMultipleComponent]
	[RequireComponent(typeof(TextMeshPro))]
	public class WorldTextLayout : MonoBehaviour, ITextPreprocessor
	{
		// A perspective camera scales the font by a tenth of an orthographic one.
		private const float PerspectiveScale = 0.1f;

		// TextMeshPro keeps line spacing in hundredths of the font size.
		private const float LineSpacingPercent = 0.01f;

		// The anchor is a 3x3 grid: its column and row pick the block's corner.
		private const float AnchorHalf = 0.5f;
		private const int AnchorColumns = 3;

		// A glyph quad is four vertices; the last one is index 3.
		private const int LastVertex = 3;

		// A kerning pair packs two 32-bit glyph indices into one long.
		private const int BitsPerGlyphIndex = 32;

		public TextAnchor Anchor
		{
			get { return anchor; }
			set
			{
				if (anchor != value)
				{
					anchor = value;
					Refresh();
				}
			}
		}

		public TextAlignment Alignment
		{
			get { return alignment; }
			set
			{
				if (alignment != value)
				{
					alignment = value;
					Refresh();
				}
			}
		}

		public float OffsetZ
		{
			get { return offsetZ; }
			set
			{
				if (offsetZ != value)
				{
					offsetZ = value;
					Refresh();
				}
			}
		}

		private void OnEnable()
		{
			text = GetComponent<TextMeshPro>();
			text.OnPreRenderText += PlaceCharacters;
			if (text.textPreprocessor == null)
			{
				text.textPreprocessor = this;
			}
			Refresh();
		}

		private void OnDisable()
		{
			text.OnPreRenderText -= PlaceCharacters;
			if (ReferenceEquals(text.textPreprocessor, this))
			{
				text.textPreprocessor = null;
			}
			text.renderer.ResetLocalBounds();
			Refresh();
		}

#if UNITY_EDITOR
		private void OnValidate()
		{
			if (text != null)
			{
				Refresh();
			}
		}
#endif

		private void Refresh()
		{
			if (text != null && text.isActiveAndEnabled)
			{
				text.havePropertiesChanged = true;
			}
		}

		public string PreprocessText(string source)
		{
			if (string.IsNullOrEmpty(source))
			{
				return source;
			}
			int first = 0;
			while (first < source.Length && !WorldTextLayout.IsDropped(source[first]))
			{
				first++;
			}
			if (first == source.Length)
			{
				return source;
			}
			var kept = new System.Text.StringBuilder(source.Length);
			kept.Append(source, 0, first);
			for (int i = first; i < source.Length; i++)
			{
				if (!WorldTextLayout.IsDropped(source[i]))
				{
					kept.Append(source[i]);
				}
			}
			return kept.ToString();
		}

		private static bool IsDropped(char character)
		{
			return (character < ' ' && character != '\n' && character != '\t') || (character >= '\u007f' && character <= '\u009f');
		}

		private void PlaceCharacters(TMP_TextInfo info)
		{
			int characterCount = info.characterCount;
			if (characterCount == 0)
			{
				SetBounds(new Bounds(new Vector3(0f, 0f, offsetZ), Vector3.zero));
				return;
			}
			TMP_FontAsset font = text.font;
			float unit = text.fontSize / font.faceInfo.pointSize * font.faceInfo.scale * (text.isOrthographic ? 1f : PerspectiveScale);
			float ascent = font.faceInfo.ascentLine * unit;
			float lineHeight = font.faceInfo.lineHeight * unit;
			// TextMeshPro adds lineSpacing in hundredths of the font size; the
			// converter stores TextMesh's lineSpacing - 1 there, so this is
			// line height x lineSpacing for a font whose line height is its size.
			float lineAdvance = lineHeight + text.lineSpacing * text.fontSize * LineSpacingPercent * (text.isOrthographic ? 1f : PerspectiveScale);
			Dictionary<long, float> kerning = WorldTextLayout.Kerning(font);
			TMP_CharacterInfo[] characters = info.characterInfo;
			if (pens == null || pens.Length < characterCount)
			{
				pens = new float[Mathf.NextPowerOfTwo(characterCount)];
				lines = new int[pens.Length];
			}
			widths.Clear();
			alignedWidths.Clear();

			// Pens per line, as TextMesh advanced them.
			int line = 0;
			float pen = 0f;
			uint previous = 0;
			bool hasPrevious = false;
			float lastKerning = 0f;
			for (int i = 0; i < characterCount; i++)
			{
				char character = characters[i].character;
				bool isCharacter = characters[i].elementType == TMP_TextElementType.Character;
				if (character != '\n')
				{
					lastKerning = 0f;
				}
				// Most glyph pairs have no kerning.
				if (isCharacter && hasPrevious && characters[i].fontAsset == font && kerning.TryGetValue(WorldTextLayout.PairKey(previous, characters[i].textElement.glyphIndex), out float adjustment))
				{
					lastKerning = adjustment * unit;
					pen += lastKerning;
				}
				pens[i] = pen;
				lines[i] = line;
				pen += characters[i].xAdvance - characters[i].origin;
				if (character == '\n')
				{
					widths.Add(pen);
					alignedWidths.Add(pen - lastKerning);
					lastKerning = 0f;
					line++;
					pen = 0f;
				}
				else if (character != ' ' && character != '\t')
				{
					hasPrevious = isCharacter && characters[i].fontAsset == font;
					previous = hasPrevious ? characters[i].textElement.glyphIndex : 0;
				}
			}
			widths.Add(pen);
			alignedWidths.Add(pen - lastKerning);

			float blockWidth = 0f;
			for (int i = 0; i < widths.Count; i++)
			{
				blockWidth = Mathf.Max(blockWidth, widths[i]);
			}
			float blockHeight = lineHeight + (widths.Count - 1) * lineAdvance;
			float left = -AnchorHalf * ((int)anchor % AnchorColumns) * blockWidth;
			float top = 0.5f * ((int)anchor / AnchorColumns) * blockHeight;
			SetBounds(new Bounds(new Vector3(left + 0.5f * blockWidth, top - 0.5f * blockHeight, offsetZ), new Vector3(blockWidth, blockHeight, 0f)));
			float alignmentFactor = 0.5f * (int)alignment;
			for (int i = 0; i < characterCount; i++)
			{
				int characterLine = lines[i];
				float x = left + alignmentFactor * (blockWidth - alignedWidths[characterLine]) + pens[i];
				float baseline = top - ascent - characterLine * lineAdvance;
				var offset = new Vector3(x - characters[i].origin, baseline - characters[i].baseLine, offsetZ);
				if (offset.x != 0f || offset.y != 0f || offset.z != 0f)
				{
					WorldTextLayout.Move(info, ref characters[i], offset);
				}
			}
			for (int i = 0; i < info.lineCount; i++)
			{
				TMP_LineInfo lineInfo = info.lineInfo[i];
				int first = lineInfo.firstCharacterIndex;
				int last = lineInfo.lastCharacterIndex;
				float baseline = characters[first].baseLine;
				info.lineInfo[i].ascender += baseline - lineInfo.baseline;
				info.lineInfo[i].descender += baseline - lineInfo.baseline;
				info.lineInfo[i].baseline = baseline;
				info.lineInfo[i].maxAdvance = characters[last].xAdvance;
				info.lineInfo[i].lineExtents.min = new Vector2(characters[first].bottomLeft.x, info.lineInfo[i].descender);
				info.lineInfo[i].lineExtents.max = new Vector2(characters[last].topRight.x, info.lineInfo[i].ascender);
			}
		}

		private void SetBounds(Bounds bounds)
		{
			text.renderer.localBounds = bounds;
			// A timer updates its text twice a tick; scanning the children for
			// sub-meshes on every update is the hot path. TextMeshPro creates and
			// destroys them with the material count, so that count invalidates the
			// cache.
			int materialCount = text.textInfo != null ? text.textInfo.materialCount : 0;
			if (subMeshes == null || materialCount != subMeshMaterialCount)
			{
				subMeshes = GetComponentsInChildren<TMP_SubMesh>(true);
				subMeshMaterialCount = materialCount;
			}
			foreach (TMP_SubMesh subMesh in subMeshes)
			{
				if (subMesh != null && subMesh.textComponent == text)
				{
					subMesh.renderer.localBounds = bounds;
				}
			}
		}

		private static void Move(TMP_TextInfo info, ref TMP_CharacterInfo character, Vector3 offset)
		{
			if (character.isVisible)
			{
				Vector3[] vertices = info.meshInfo[character.materialReferenceIndex].vertices;
				int index = character.vertexIndex;
				vertices[index] += offset;
				vertices[index + 1] += offset;
				vertices[index + 2] += offset;
				vertices[index + LastVertex] += offset;
			}
			character.bottomLeft += offset;
			character.topLeft += offset;
			character.topRight += offset;
			character.bottomRight += offset;
			character.origin += offset.x;
			character.xAdvance += offset.x;
			character.baseLine += offset.y;
			character.ascender += offset.y;
			character.descender += offset.y;
		}

		// The font asset's pair adjustments (the legacy font's kerning) by glyph
		// pair, in the asset's units.
		private static Dictionary<long, float> Kerning(TMP_FontAsset font)
		{
			List<GlyphPairAdjustmentRecord> records = font.fontFeatureTable.glyphPairAdjustmentRecords;
			if (!WorldTextLayout.s_kerning.TryGetValue(font, out Dictionary<long, float> pairs) || pairs.Count != records.Count)
			{
				pairs = new Dictionary<long, float>();
				foreach (GlyphPairAdjustmentRecord record in records)
				{
					pairs[WorldTextLayout.PairKey(record.firstAdjustmentRecord.glyphIndex, record.secondAdjustmentRecord.glyphIndex)] = record.firstAdjustmentRecord.glyphValueRecord.xAdvance;
				}
				WorldTextLayout.s_kerning[font] = pairs;
			}
			return pairs;
		}

		private static long PairKey(uint first, uint second)
		{
			return ((long)first << BitsPerGlyphIndex) | second;
		}

		private TMP_SubMesh[] subMeshes;

		private int subMeshMaterialCount = -1;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			WorldTextLayout.s_kerning.Clear();
		}

		private static readonly Dictionary<TMP_FontAsset, Dictionary<long, float>> s_kerning = new Dictionary<TMP_FontAsset, Dictionary<long, float>>();

		[SerializeField]
		private TextAnchor anchor;

		[SerializeField]
		private TextAlignment alignment;

		[SerializeField]
		private float offsetZ;

		private TextMeshPro text;

		private float[] pens;

		private int[] lines;

		private readonly List<float> widths = new List<float>();

		private readonly List<float> alignedWidths = new List<float>();
	}
}
