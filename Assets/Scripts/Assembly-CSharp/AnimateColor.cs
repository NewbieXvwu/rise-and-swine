using System;
using UnityEngine;

[ExecuteInEditMode]
public class AnimateColor : MonoBehaviour
{
	private void Awake()
	{
		Reset();
	}

	private void Reset()
	{
		m_renderer = base.GetComponent<MeshRenderer>();
		if (m_renderer != null && originalMaterial != null)
		{
			materialInstance = new Material(originalMaterial);
			AtlasMaterials.Instance.AddMaterialInstance(materialInstance);
			m_renderer.material = materialInstance;
		}
	}

	private void OnDestroy()
	{
		if (AtlasMaterials.IsInstantiated)
		{
			AtlasMaterials.Instance.RemoveMaterialInstance(materialInstance);
		}
	}

	private void Update()
	{
		if (materialInstance == null)
		{
			return;
		}
		materialInstance.SetColor(colorName, color);
	}

	[SerializeField]
	private Material originalMaterial;

	public string colorName = "_Color";

	// Sandbox_Toggle.anim animates this field by name.
	public Color color = Color.white;

	private MeshRenderer m_renderer;

	[NonSerialized]
	private Material materialInstance;
}
