using System.Collections.Generic;
using UnityEngine;

// Crisp TextMesh text on high-density displays, without touching any prefab.
//
// The game's text is legacy TextMesh with dynamic fonts imported at 64 px. On
// a Retina panel a glyph covers 100-200 physical pixels,
// so the 64 px raster is magnified and looks soft. A TextMesh's world size is
// proportional to fontSize x characterSize, so multiplying fontSize by N and
// dividing characterSize by N keeps the layout identical while the font
// rasterises glyphs N times larger. N is chosen per text from its on-screen size.
//
// This replaces a TextMesh -> TextMeshPro bridge: same visual goal, but no extra
// renderer, no font assets to generate in the editor and no risk to the layout
// of the ~100 prefabs that use TextMesh.
//
// Texts with inline sprite icons (<quad>, TextMeshSpriteIcons) or <size> tags
// measure in raster pixels and are left alone. Scripts that store a "base"
// character size (TextMeshLocale, RefreshLocalizer) read it via
// BaseCharacterSize() so they never capture the scaled-down value.
public class TextSharpener : MonoBehaviour
{
	public static float BaseCharacterSize(TextMesh textMesh)
	{
		TextSharpener.Entry entry;
		if (textMesh != null && TextSharpener.s_instance != null && TextSharpener.s_instance.m_entries.TryGetValue(textMesh, out entry) && Mathf.Approximately(textMesh.characterSize, entry.appliedCharacterSize))
		{
			return entry.baseCharacterSize;
		}
		return (!(textMesh != null)) ? 1f : textMesh.characterSize;
	}

	private void Awake()
	{
		TextSharpener.s_instance = this;
	}

	private void OnDestroy()
	{
		RestoreAll();
		if (TextSharpener.s_instance == this)
		{
			TextSharpener.s_instance = null;
		}
	}

	private void LateUpdate()
	{
		bool sharpText = GraphicsOptions.SharpText;
		if (sharpText != m_enabled)
		{
			m_enabled = sharpText;
			if (!sharpText)
			{
				RestoreAll();
			}
			m_nextScanTime = 0f;
		}
		if (!sharpText)
		{
			return;
		}
		float unscaledTime = Time.unscaledTime;
		bool screenHeightChanged = Screen.height != m_screenHeight;
		if (screenHeightChanged || unscaledTime >= m_nextScanTime)
		{
			m_screenHeight = Screen.height;
			m_nextScanTime = unscaledTime + 0.25f;
			Scan(screenHeightChanged);
		}
		else
		{
			VerifyTracked();
		}
	}

	// Finds new texts and re-evaluates the factor of every tracked one.
	private void Scan(bool recomputeAll)
	{
		m_cameraByLayer.Clear();
		TextMesh[] textMeshes = FindObjectsByType<TextMesh>(FindObjectsInactive.Exclude);
		for (int i = 0; i < textMeshes.Length; i++)
		{
			TextMesh textMesh = textMeshes[i];
			TextSharpener.Entry entry;
			if (!m_entries.TryGetValue(textMesh, out entry))
			{
				entry = new TextSharpener.Entry();
				entry.textMesh = textMesh;
				entry.baseFontSize = textMesh.fontSize;
				entry.baseCharacterSize = textMesh.characterSize;
				entry.appliedFontSize = textMesh.fontSize;
				entry.appliedCharacterSize = textMesh.characterSize;
				entry.factor = 1;
				m_entries.Add(textMesh, entry);
			}
			else
			{
				Rebase(entry);
			}
			Apply(entry, ComputeFactor(entry));
		}
		RemoveDestroyed();
	}

	// Cheap per-frame check: picks up scripts that changed fontSize or
	// characterSize of a tracked text (e.g. on a language change).
	private void VerifyTracked()
	{
		bool hasDestroyed = false;
		foreach (TextSharpener.Entry entry in m_entries.Values)
		{
			if (entry.textMesh == null)
			{
				hasDestroyed = true;
			}
			else if (entry.textMesh.fontSize != entry.appliedFontSize || !Mathf.Approximately(entry.textMesh.characterSize, entry.appliedCharacterSize))
			{
				Rebase(entry);
				Apply(entry, entry.factor);
			}
		}
		if (hasDestroyed)
		{
			RemoveDestroyed();
		}
	}

	private void Rebase(TextSharpener.Entry entry)
	{
		TextMesh textMesh = entry.textMesh;
		if (textMesh.fontSize != entry.appliedFontSize)
		{
			entry.baseFontSize = textMesh.fontSize;
		}
		if (!Mathf.Approximately(textMesh.characterSize, entry.appliedCharacterSize))
		{
			entry.baseCharacterSize = textMesh.characterSize;
		}
		entry.appliedFontSize = textMesh.fontSize;
		entry.appliedCharacterSize = textMesh.characterSize;
	}

	private int ComputeFactor(TextSharpener.Entry entry)
	{
		TextMesh textMesh = entry.textMesh;
		Font font = textMesh.font;
		if (font == null || !font.dynamic || textMesh.GetComponent<TextMeshSpriteIcons>() != null)
		{
			return 1;
		}
		string text = textMesh.text;
		if (text != null && (text.Contains("<quad") || text.Contains("<size")))
		{
			return 1;
		}
		int effectiveFontSize = TextSharpener.EffectiveFontSize(entry.baseFontSize, font);
		Camera camera = CameraForLayer(textMesh.gameObject.layer);
		if (camera == null || !camera.orthographic || camera.orthographicSize <= 0f)
		{
			return 1;
		}
		// TextMesh em height in world units is fontSize x characterSize / 10.
		float emHeightWorld = (float)effectiveFontSize * entry.baseCharacterSize * 0.1f * Mathf.Abs(textMesh.transform.lossyScale.y);
		float emHeightPixels = emHeightWorld * (float)Screen.height / (2f * camera.orthographicSize);
		int rasterFactor = Mathf.CeilToInt(emHeightPixels / (float)effectiveFontSize - 0.15f);
		int maxRasterFactor = Mathf.Max(1, MaxRasterSize / Mathf.Max(1, effectiveFontSize));
		return Mathf.Clamp(rasterFactor, 1, Mathf.Min(MaxFactor, maxRasterFactor));
	}

	private void Apply(TextSharpener.Entry entry, int factor)
	{
		TextMesh textMesh = entry.textMesh;
		entry.factor = factor;
		int appliedFontSize;
		float appliedCharacterSize;
		if (factor <= 1)
		{
			appliedFontSize = entry.baseFontSize;
			appliedCharacterSize = entry.baseCharacterSize;
		}
		else
		{
			appliedFontSize = TextSharpener.EffectiveFontSize(entry.baseFontSize, textMesh.font) * factor;
			appliedCharacterSize = entry.baseCharacterSize / (float)factor;
		}
		if (textMesh.fontSize != appliedFontSize)
		{
			textMesh.fontSize = appliedFontSize;
		}
		if (!Mathf.Approximately(textMesh.characterSize, appliedCharacterSize))
		{
			textMesh.characterSize = appliedCharacterSize;
		}
		entry.appliedFontSize = textMesh.fontSize;
		entry.appliedCharacterSize = textMesh.characterSize;
	}

	private static int EffectiveFontSize(int fontSize, Font font)
	{
		if (fontSize > 0)
		{
			return fontSize;
		}
		return (!(font != null) || font.fontSize <= 0) ? 16 : font.fontSize;
	}

	private Camera CameraForLayer(int layer)
	{
		Camera camera;
		if (m_cameraByLayer.TryGetValue(layer, out camera))
		{
			return camera;
		}
		camera = null;
		Camera[] allCameras = Camera.allCameras;
		for (int i = 0; i < allCameras.Length; i++)
		{
			Camera candidate = allCameras[i];
			if (candidate.targetTexture == null && (candidate.cullingMask & (1 << layer)) != 0 && (camera == null || candidate.depth > camera.depth))
			{
				camera = candidate;
			}
		}
		m_cameraByLayer[layer] = camera;
		return camera;
	}

	private void RestoreAll()
	{
		foreach (TextSharpener.Entry entry in m_entries.Values)
		{
			if (entry.textMesh != null)
			{
				Rebase(entry);
				Apply(entry, 1);
			}
		}
		m_entries.Clear();
	}

	private void RemoveDestroyed()
	{
		m_removed.Clear();
		foreach (KeyValuePair<TextMesh, TextSharpener.Entry> keyValuePair in m_entries)
		{
			if (keyValuePair.Value.textMesh == null)
			{
				m_removed.Add(keyValuePair.Key);
			}
		}
		for (int i = 0; i < m_removed.Count; i++)
		{
			m_entries.Remove(m_removed[i]);
		}
	}

	// Keeps dynamic font atlases reasonable even for CJK text.
	private const int MaxRasterSize = 128;

	private const int MaxFactor = 3;

	private static TextSharpener s_instance;

	private readonly Dictionary<TextMesh, TextSharpener.Entry> m_entries = new Dictionary<TextMesh, TextSharpener.Entry>();

	private readonly Dictionary<int, Camera> m_cameraByLayer = new Dictionary<int, Camera>();

	private readonly List<TextMesh> m_removed = new List<TextMesh>();

	private bool m_enabled;

	private float m_nextScanTime;

	private int m_screenHeight;

	private class Entry
	{
		public TextMesh textMesh;

		public int baseFontSize;

		public float baseCharacterSize;

		public int appliedFontSize;

		public float appliedCharacterSize;

		public int factor;
	}
}
