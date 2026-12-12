using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	[ExecuteInEditMode]
	public class RenderQueue : WPFMonoBehaviour
	{
		private void Awake()
		{
			if (CachedRenderer)
			{
				m_renderQueue = CachedRenderer.sharedMaterial.renderQueue;
			}
		}

		private void Update()
		{
			if (CachedRenderer && m_setNow)
			{
				CachedRenderer.sharedMaterial.renderQueue = m_renderQueue;
				m_setNow = false;
			}
		}

		[FormerlySerializedAs("renderQueue")]
		[SerializeField]
		private int m_renderQueue;
		public int Queue => m_renderQueue;

		[FormerlySerializedAs("setNow")]
		[SerializeField]
		private bool m_setNow;
		public bool SetNow => m_setNow;
	}
}
