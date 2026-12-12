using System;
using System.Collections;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class MaterialAnimation : MonoBehaviour
	{
		// A node needs a positive duration; this is the smallest one used, and
		// the serialized default of a new node.
		private const float MinimumNodeTime = 0.01f;
		private const float DefaultNodeTime = 0.1f;

		private void Awake()
		{
			m_renderer = GetComponent<Renderer>();
			if (m_renderer == null || m_renderer.sharedMaterial == null)
			{
				return;
			}
			m_originalMaterial = m_renderer.sharedMaterial;
			m_animationMaterial = new Material(m_renderer.sharedMaterial.shader);
			m_animationMaterial.CopyPropertiesFromMaterial(m_renderer.sharedMaterial);
			AtlasMaterials.Instance.AddMaterialInstance(m_animationMaterial);
		}

		private void OnDestroy()
		{
			if (m_animationMaterial != null && AtlasMaterials.IsInstantiated)
			{
				AtlasMaterials.Instance.AddMaterialInstance(m_animationMaterial);
			}
		}

		private void Start()
		{
			if (m_autoStart)
			{
				PlayAnimation(true, (m_autoStartLoopCount >= 0) ? m_autoStartLoopCount : int.MaxValue);
			}
		}

		private IEnumerator Loop()
		{
			if (m_isLooping || m_animationNodes == null || m_animationNodes.Length == 0 || m_animationMaterial == null)
			{
				yield break;
			}
			m_renderer.sharedMaterial = m_animationMaterial;
			m_isLooping = true;
			Color prevColor = m_animationNodes[0].Color;
			do
			{
				for (int i = 0; i < m_animationNodes.Length; i++)
				{
					if (!m_smoothTransition)
					{
						m_animationMaterial.color = m_animationNodes[i].Color;
					}
					float time = m_animationNodes[i].Time;
					if (Mathf.Approximately(time, 0f) || time < 0f)
					{
						time = MinimumNodeTime;
					}
					float waitTime = time;
					while (waitTime > 0f)
					{
						if (m_smoothTransition)
						{
							m_animationMaterial.color = Color.Lerp(prevColor, m_animationNodes[i].Color, waitTime / time);
						}
						waitTime -= GameTime.RealTimeDelta;
						yield return null;
					}
					prevColor = m_animationNodes[i].Color;
				}
				m_loopsLeft--;
			}
			while (m_loopsLeft >= 0);
			m_isLooping = false;
			m_renderer.sharedMaterial = m_originalMaterial;
			yield break;
		}

		public void PlayAnimation(bool loop = false, int loopCount = 0)
		{
			m_loopsLeft = loopCount;
			StartCoroutine(Loop());
		}

		[FormerlySerializedAs("animationNodes")]
		[SerializeField]
		private AnimationNode[] m_animationNodes;

		[FormerlySerializedAs("smoothTransition")]
		[SerializeField]
		private bool m_smoothTransition;

		[FormerlySerializedAs("autoStart")]
		[SerializeField]
		private bool m_autoStart;

		[FormerlySerializedAs("autoStartLoopCount")]
		[SerializeField]
		private int m_autoStartLoopCount;

		private Material m_animationMaterial;

		private Material m_originalMaterial;

		private int m_loopsLeft = -1;

		private bool m_isLooping;

		private Renderer m_renderer;

		[Serializable]
		public class AnimationNode
		{
			public Color Color
			{
				get
				{
					return m_color;
				}
			}

			public float Time
			{
				get
				{
					return m_nodeTime;
				}
			}

			[FormerlySerializedAs("color")]
			[SerializeField]
			private Color m_color = Color.white;

			[FormerlySerializedAs("time")]
			[SerializeField]
			private float m_nodeTime = DefaultNodeTime;
		}
	}
}
