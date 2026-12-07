using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	[ExecuteInEditMode]
	public class RenderQueue : WPFMonoBehaviour
	{
		private void Awake()
		{
			if (CachedRenderer)
			{
				renderQueue = CachedRenderer.sharedMaterial.renderQueue;
			}
		}

		private void Update()
		{
			if (CachedRenderer && setNow)
			{
				CachedRenderer.sharedMaterial.renderQueue = renderQueue;
				setNow = false;
			}
		}

		public int renderQueue;

		public bool setNow;
	}
}
