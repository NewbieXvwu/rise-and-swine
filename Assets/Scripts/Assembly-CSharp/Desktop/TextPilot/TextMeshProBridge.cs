using TMPro;
using UnityEngine;

// A T1 pilot bridge: the legacy TextMesh component stays as the authoring and
// script-facing surface (so existing serialized references, MessageDispatch
// receivers and runtime helpers keep working), while a TextMeshPro child draws
// the glyphs. T2 removes the legacy renderer and rewires the scripts.
[DisallowMultipleComponent]
public sealed class TextMeshProBridge : MonoBehaviour
{
	[SerializeField]
	private TextMesh m_Source;
	[SerializeField]
	private TMP_Text m_Target;
	[SerializeField]
	private WorldTextFontCatalog m_Catalog;
	[SerializeField]
	private WorldTextFontPreset m_Preset;
	[SerializeField]
	private Material m_Material;
	[SerializeField]
	private float m_FontSizeScale = 1f;
	[SerializeField]
	private float m_CharacterSizeScale = 1f;
	[SerializeField]
	private Vector3 m_LocalOffset;
	[SerializeField]
	private bool m_Converted = true;

	private Renderer m_SourceRenderer;
	private Renderer m_TargetRenderer;
	private string m_LastText;
	private Font m_LastFont;
	private float m_LastFontSize;
	private float m_LastCharacterSize;
	private float m_LastLineSpacing;
	private Color m_LastColor;
	private TextAnchor m_LastAnchor;
	private TextAlignment m_LastAlignment;
	private FontStyle m_LastStyle;
	private bool m_LastRichText;
	private float m_LastOffsetZ;
	private bool m_LastConverted;

	public TextMesh Source => m_Source;
	public TMP_Text Target => m_Target;
	public WorldTextFontPreset Preset => m_Preset;
	public bool Converted => m_Converted;

	public void Configure(TextMesh source, TMP_Text target, WorldTextFontCatalog catalog, WorldTextFontPreset preset, Material material, float fontSizeScale, float characterSizeScale, Vector3 localOffset)
	{
		m_Source = source;
		m_Target = target;
		m_Catalog = catalog;
		m_Preset = preset;
		m_Material = material;
		m_FontSizeScale = fontSizeScale;
		m_CharacterSizeScale = characterSizeScale;
		m_LocalOffset = localOffset;
		Cache();
		Sync(true);
	}

	public void Refresh()
	{
		Sync(true);
	}

	public void SetConverted(bool converted)
	{
		m_Converted = converted;
		Sync(true);
	}

	private void Awake()
	{
		Cache();
	}

	private void OnEnable()
	{
		Cache();
		Sync(true);
	}

	private void OnDisable()
	{
		if (m_SourceRenderer != null)
		{
			m_SourceRenderer.enabled = true;
		}
		if (m_TargetRenderer != null)
		{
			m_TargetRenderer.enabled = false;
		}
	}

	private void LateUpdate()
	{
		Sync(false);
	}

	private void Cache()
	{
		if (m_Source != null)
		{
			m_SourceRenderer = m_Source.GetComponent<Renderer>();
		}
		if (m_Target != null)
		{
			m_TargetRenderer = m_Target.GetComponent<Renderer>();
		}
	}

	private void Sync(bool force)
	{
		if (m_Source == null || m_Target == null)
		{
			return;
		}
		if (m_SourceRenderer == null)
		{
			m_SourceRenderer = m_Source.GetComponent<Renderer>();
		}
		if (m_TargetRenderer == null)
		{
			m_TargetRenderer = m_Target.GetComponent<Renderer>();
		}
		if (m_SourceRenderer != null)
		{
			m_SourceRenderer.enabled = !m_Converted;
		}
		if (m_TargetRenderer != null)
		{
			m_TargetRenderer.enabled = m_Converted;
		}
		if (!m_Converted)
		{
			return;
		}
		WorldTextFontCatalog catalog = m_Catalog != null ? m_Catalog : Resources.Load<WorldTextFontCatalog>("WorldTextCatalog");
		WorldTextFontPreset preset = m_Preset;
		if (preset != null && preset.SourceFont != null && preset.SourceFont != m_Source.font)
		{
			preset = null;
		}
		if (preset == null && catalog != null)
		{
			preset = catalog.Find(m_Source.font);
		}
		if (preset == null)
		{
			preset = Resources.Load<WorldTextFontPreset>("WorldText/" + LocaleForFont(m_Source.font));
		}
		if (preset == null)
		{
			Debug.LogError("No world text font preset for " + m_Source.font, this);
			return;
		}
		if (preset.FontAsset == null)
		{
			Debug.LogError("World text preset has no TMP font asset: " + preset.name, this);
			return;
		}
		float sourceFontSize = m_Source.fontSize > 0f ? m_Source.fontSize : (m_Source.font != null ? m_Source.font.fontSize : 64f);
		Color sourceColor = m_Source.color;
		TextAnchor anchor = m_Source.anchor;
		TextAlignment alignment = m_Source.alignment;
		FontStyle style = m_Source.fontStyle;
		bool richText = m_Source.richText;
		float offsetZ = m_Source.offsetZ;
		float lineSpacing = m_Source.lineSpacing;
		bool layoutDirty = force || m_LastText != m_Source.text || m_LastFont != m_Source.font || !Mathf.Approximately(m_LastFontSize, sourceFontSize) || !Mathf.Approximately(m_LastCharacterSize, m_Source.characterSize) || !Mathf.Approximately(m_LastLineSpacing, lineSpacing) || m_LastColor != sourceColor || m_LastAnchor != anchor || m_LastAlignment != alignment || m_LastStyle != style || m_LastRichText != richText || !Mathf.Approximately(m_LastOffsetZ, offsetZ);
		bool dirty = layoutDirty || m_LastConverted != m_Converted;
		m_LastConverted = m_Converted;
		if (!dirty)
		{
			return;
		}
		m_LastText = m_Source.text;
		m_LastFont = m_Source.font;
		m_LastFontSize = sourceFontSize;
		m_LastCharacterSize = m_Source.characterSize;
		m_LastLineSpacing = lineSpacing;
		m_LastColor = sourceColor;
		m_LastAnchor = anchor;
		m_LastAlignment = alignment;
		m_LastStyle = style;
		m_LastRichText = richText;
		m_LastOffsetZ = offsetZ;
		m_Target.font = preset.FontAsset;
		if (m_Material != null)
		{
			m_Target.fontSharedMaterial = m_Material;
		}
		m_Target.text = m_Source.text;
		m_Target.fontSize = sourceFontSize * preset.FontSizeScale * m_FontSizeScale;
		m_Target.color = sourceColor;
		m_Target.alignment = ToTmpAlignment(anchor, alignment);
		m_Target.fontStyle = ToTmpStyle(style);
		m_Target.richText = richText;
		m_Target.parseCtrlCharacters = true;
		m_Target.textWrappingMode = TextWrappingModes.NoWrap;
		m_Target.overflowMode = TextOverflowModes.Overflow;
		m_Target.lineSpacing = (lineSpacing - 1f) * m_Target.fontSize * preset.LineSpacingScale;
		m_Target.rectTransform.pivot = ToPivot(anchor);
		m_Target.rectTransform.sizeDelta = new Vector2(1000f, 1000f);
		m_Target.rectTransform.localPosition = new Vector3(0f, 0f, offsetZ);
		float scale = m_Source.characterSize * m_CharacterSizeScale * preset.CharacterSizeScale;
		m_Target.rectTransform.localScale = new Vector3(scale, scale, scale);
		if (m_TargetRenderer != null && m_SourceRenderer != null)
		{
			m_TargetRenderer.sortingLayerID = m_SourceRenderer.sortingLayerID;
			m_TargetRenderer.sortingOrder = m_SourceRenderer.sortingOrder;
		}
		m_Target.ForceMeshUpdate(true, true);
		if (layoutDirty && m_SourceRenderer != null && m_TargetRenderer != null && m_TargetRenderer.bounds.size.sqrMagnitude > 0f)
		{
			Vector3 sourceAnchor = AnchorPoint(m_SourceRenderer.bounds, anchor);
			Vector3 targetAnchor = AnchorPoint(m_TargetRenderer.bounds, anchor);
			m_Target.rectTransform.position += sourceAnchor - targetAnchor;
			m_Target.rectTransform.localPosition += m_LocalOffset;
		}
	}

	private static Vector3 AnchorPoint(Bounds bounds, TextAnchor anchor)
	{
		float x = bounds.center.x;
		float y = bounds.center.y;
		switch (anchor)
		{
			case TextAnchor.UpperLeft:
			case TextAnchor.MiddleLeft:
			case TextAnchor.LowerLeft:
				x = bounds.min.x;
				break;
			case TextAnchor.UpperRight:
			case TextAnchor.MiddleRight:
			case TextAnchor.LowerRight:
				x = bounds.max.x;
				break;
		}
		switch (anchor)
		{
			case TextAnchor.UpperLeft:
			case TextAnchor.UpperCenter:
			case TextAnchor.UpperRight:
				y = bounds.max.y;
				break;
			case TextAnchor.LowerLeft:
			case TextAnchor.LowerCenter:
			case TextAnchor.LowerRight:
				y = bounds.min.y;
				break;
		}
		return new Vector3(x, y, bounds.center.z);
	}

	private static string LocaleForFont(Font font)
	{
		string name = font != null ? font.name.ToLowerInvariant() : string.Empty;
		if (name.Contains("zh-cn") || name.Contains("zh_cn"))
		{
			return "zh-CN";
		}
		if (name.Contains("zh-tw") || name.Contains("zh_tw"))
		{
			return "zh-TW";
		}
		if (name.Contains("ja-jp") || name.Contains("ja_jp") || name.Contains("japanese"))
		{
			return "ja-JP";
		}
		return "en-EN";
	}

	private static TextAlignmentOptions ToTmpAlignment(TextAnchor anchor, TextAlignment alignment)
	{
		bool right = alignment == TextAlignment.Right;
		bool center = alignment == TextAlignment.Center;
		switch (anchor)
		{
			case TextAnchor.UpperLeft:
				return center ? TextAlignmentOptions.Top : (right ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft);
			case TextAnchor.UpperCenter:
				return center ? TextAlignmentOptions.Top : (right ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft);
			case TextAnchor.UpperRight:
				return center ? TextAlignmentOptions.Top : (right ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft);
			case TextAnchor.MiddleLeft:
				return center ? TextAlignmentOptions.Center : (right ? TextAlignmentOptions.Right : TextAlignmentOptions.Left);
			case TextAnchor.MiddleCenter:
				return center ? TextAlignmentOptions.Center : (right ? TextAlignmentOptions.Right : TextAlignmentOptions.Left);
			case TextAnchor.MiddleRight:
				return center ? TextAlignmentOptions.Center : (right ? TextAlignmentOptions.Right : TextAlignmentOptions.Left);
			case TextAnchor.LowerLeft:
				return center ? TextAlignmentOptions.Bottom : (right ? TextAlignmentOptions.BottomRight : TextAlignmentOptions.BottomLeft);
			case TextAnchor.LowerCenter:
				return center ? TextAlignmentOptions.Bottom : (right ? TextAlignmentOptions.BottomRight : TextAlignmentOptions.BottomLeft);
			case TextAnchor.LowerRight:
				return center ? TextAlignmentOptions.Bottom : (right ? TextAlignmentOptions.BottomRight : TextAlignmentOptions.BottomLeft);
			default:
				return TextAlignmentOptions.Center;
		}
	}

	private static Vector2 ToPivot(TextAnchor anchor)
	{
		switch (anchor)
		{
			case TextAnchor.UpperLeft:
				return new Vector2(0f, 1f);
			case TextAnchor.UpperCenter:
				return new Vector2(0.5f, 1f);
			case TextAnchor.UpperRight:
				return new Vector2(1f, 1f);
			case TextAnchor.MiddleLeft:
				return new Vector2(0f, 0.5f);
			case TextAnchor.MiddleCenter:
				return new Vector2(0.5f, 0.5f);
			case TextAnchor.MiddleRight:
				return new Vector2(1f, 0.5f);
			case TextAnchor.LowerLeft:
				return new Vector2(0f, 0f);
			case TextAnchor.LowerCenter:
				return new Vector2(0.5f, 0f);
			case TextAnchor.LowerRight:
				return new Vector2(1f, 0f);
			default:
				return new Vector2(0.5f, 0.5f);
		}
	}

	private static FontStyles ToTmpStyle(FontStyle style)
	{
		switch (style)
		{
			case FontStyle.Bold:
				return FontStyles.Bold;
			case FontStyle.Italic:
				return FontStyles.Italic;
			case FontStyle.BoldAndItalic:
				return FontStyles.Bold | FontStyles.Italic;
			default:
				return FontStyles.Normal;
		}
	}
}
