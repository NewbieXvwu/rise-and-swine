using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class SpriteShineEffect : MonoBehaviour
	{
		// Serialized defaults for how often the shine sweeps and how wide it is.
		private const float DefaultShineInterval = 3f;
		private const float DefaultWidth = 0.1f;

		public void ShineOnce()
		{
			if (!m_initialized)
			{
				m_sprites = GetComponentsInChildren<global::RiseAndSwine.Ui.Sprite>();
				if (m_sprites == null || m_sprites.Length == 0)
				{
					return;
				}
				m_originalMaterials = new Material[m_sprites.Length];
				m_shineMaterials = new Material[m_sprites.Length];
				for (int i = 0; i < m_sprites.Length; i++)
				{
					m_originalMaterials[i] = m_sprites[i].Renderer.sharedMaterial;
					m_shineMaterials[i] = AtlasMaterials.Instance.GetCachedMaterialInstance(m_originalMaterials[i], AtlasMaterials.MaterialType.Shiny);
					if (m_shineMaterials[i] == null)
					{
						return;
					}
					m_shineMaterials[i].SetFloat("_Scale", 1f / m_width);
					m_shineMaterials[i].SetColor("_Color", m_shineColor);
				}
				m_initialized = true;
			}
			for (int j = 0; j < m_sprites.Length; j++)
			{
				m_sprites[j].Renderer.sharedMaterial = m_shineMaterials[j];
				SetCenter(m_shineMaterials[j]);
			}
			m_shineFade = 0f;
			m_isShining = true;
		}

		private void SetCenter(Material mat)
		{
			if (mat == null)
			{
				return;
			}
			mat.SetFloat("_Center", Mathf.Lerp(m_offsetLeft - m_width, m_offsetRight + m_width, m_shineFade));
		}

		private void Update()
		{
			if (m_isShining)
			{
				m_shineFade += ((!m_unscaledDeltaTime) ? GameTime.DeltaTime : GameTime.RealTimeDelta) * m_shineSpeed;
				for (int i = 0; i < m_sprites.Length; i++)
				{
					SetCenter(m_shineMaterials[i]);
					if (m_shineFade >= 1f)
					{
						m_sprites[i].Renderer.sharedMaterial = m_originalMaterials[i];
					}
				}
				if (m_shineFade >= 1f)
				{
					m_isShining = false;
					m_shineEnded = Time.realtimeSinceStartup;
				}
			}
			else if (m_alwaysShine && m_shineEnded + m_shineInterval < Time.realtimeSinceStartup)
			{
				ShineOnce();
			}
		}

		public static void AddOneTimeShine(GameObject go)
		{
			if (go == null)
			{
				return;
			}
			SpriteShineEffect spriteShineEffect = go.AddComponent<SpriteShineEffect>();
			spriteShineEffect.ShineOnce();
		}

		[FormerlySerializedAs("shineColor")]
		[SerializeField]
		private Color m_shineColor = Color.white;

		[FormerlySerializedAs("shineSpeed")]
		[SerializeField]
		private float m_shineSpeed = 1f;

		[FormerlySerializedAs("unscaledDeltaTime")]
		[SerializeField]
		private bool m_unscaledDeltaTime = true;

		[FormerlySerializedAs("alwaysShine")]
		[SerializeField]
		private bool m_alwaysShine;

		[FormerlySerializedAs("shineInterval")]
		[SerializeField]
		private float m_shineInterval = DefaultShineInterval;

		[FormerlySerializedAs("offsetLeft")]
		[SerializeField]
		private float m_offsetLeft;

		[FormerlySerializedAs("offsetRight")]
		[SerializeField]
		private float m_offsetRight = 1f;

		[FormerlySerializedAs("width")]
		[SerializeField]
		private float m_width = DefaultWidth;

		private Sprite[] m_sprites;

		private Material[] m_shineMaterials;

		private Material[] m_originalMaterials;

		private bool m_initialized;

		private bool m_isShining;

		private float m_shineFade;

		private float m_shineEnded;
	}
}
