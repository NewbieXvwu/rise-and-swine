using System.Collections.Generic;
using TMPro;
using UnityEngine;

// The pilot's font lookup. The bridge reads the Font that TextMeshLocale put
// on the legacy component, so locale refresh keeps working without touching
// Localizer or the prefab's serialized Font references.
[CreateAssetMenu(menuName = "Rise and Swine/World Text Font Catalog", fileName = "WorldTextFontCatalog")]
public sealed class WorldTextFontCatalog : ScriptableObject
{
	[SerializeField]
	private List<WorldTextFontPreset> m_Presets = new List<WorldTextFontPreset>();

	public WorldTextFontPreset Find(Font sourceFont)
	{
		if (sourceFont == null)
		{
			return m_Presets.Count > 0 ? m_Presets[0] : null;
		}
		for (int i = 0; i < m_Presets.Count; i++)
		{
			if (m_Presets[i] != null && m_Presets[i].SourceFont == sourceFont)
			{
				return m_Presets[i];
			}
		}
		for (int i = 0; i < m_Presets.Count; i++)
		{
			if (m_Presets[i] != null && m_Presets[i].FontAsset != null)
			{
				return m_Presets[i];
			}
		}
		return null;
	}

	public WorldTextFontPreset Find(string locale)
	{
		for (int i = 0; i < m_Presets.Count; i++)
		{
			if (m_Presets[i] != null && m_Presets[i].Locale == locale)
			{
				return m_Presets[i];
			}
		}
		return null;
	}

	public IReadOnlyList<WorldTextFontPreset> Presets => m_Presets;

	public void SetPresets(List<WorldTextFontPreset> presets)
	{
		m_Presets = presets;
	}
}
