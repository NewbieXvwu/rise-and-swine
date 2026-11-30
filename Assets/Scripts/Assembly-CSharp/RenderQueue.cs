using UnityEngine;

[ExecuteInEditMode]
public class RenderQueue : WPFMonoBehaviour
{
	private void Awake()
	{
		if (base.renderer)
		{
			renderQueue = base.renderer.sharedMaterial.renderQueue;
		}
	}

	private void Update()
	{
		if (base.renderer && setNow)
		{
			base.renderer.sharedMaterial.renderQueue = renderQueue;
			setNow = false;
		}
	}

	public int renderQueue;

	public bool setNow;
}
