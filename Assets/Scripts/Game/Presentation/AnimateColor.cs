using System;
using RiseAndSwine.Modding;
using UnityEngine;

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

		public Color PlaybackColor
		{
			get => color;
			set => color = value;
		}

		private MeshRenderer m_renderer;

		[NonSerialized]
		private Material materialInstance;
	}
}
