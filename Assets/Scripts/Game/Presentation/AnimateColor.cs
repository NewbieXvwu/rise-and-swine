using System;
using RiseAndSwine.Modding;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	[ExecuteInEditMode]
	public class AnimateColor : MonoBehaviour, IPlaybackColorTarget
	{
		private void Awake()
		{
			// AtlasMaterials only exists at runtime; running this in the Editor
			// disables the component when prefab contents are loaded and saved.
			if (!Application.isPlaying)
			{
				return;
			}
			Reset();
		}

		private void Reset()
		{
			m_renderer = GetComponent<MeshRenderer>();
			if (m_renderer != null && m_originalMaterial != null)
			{
				m_materialInstance = new Material(m_originalMaterial);
				AtlasMaterials.Instance.AddMaterialInstance(m_materialInstance);
				m_renderer.material = m_materialInstance;
			}
		}

		private void OnDestroy()
		{
			if (AtlasMaterials.IsInstantiated)
			{
				AtlasMaterials.Instance.RemoveMaterialInstance(m_materialInstance);
			}
		}

		private void Update()
		{
			if (m_materialInstance == null)
			{
				return;
			}
			m_materialInstance.SetColor(m_colorName, color);
		}

		[FormerlySerializedAs("originalMaterial")]
		[SerializeField]
		private Material m_originalMaterial;

		[FormerlySerializedAs("colorName")]
		[SerializeField]
		private string m_colorName = "_Color";

		// Sandbox_Toggle.anim animates this field by name.
		public Color color = Color.white;

		public Color PlaybackColor
		{
			get => color;
			set => color = value;
		}

		private MeshRenderer m_renderer;

		[NonSerialized]
		private Material m_materialInstance;
	}
}
