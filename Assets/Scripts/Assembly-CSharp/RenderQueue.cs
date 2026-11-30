using UnityEngine;

[ExecuteInEditMode]
public class RenderQueue : WPFMonoBehaviour
{
	private void Awake()
	{
		if (renderer)
		{
			renderQueue = renderer.sharedMaterial.renderQueue;
		}
	}

	private void Update()
	{
		if (renderer && setNow)
		{
			renderer.sharedMaterial.renderQueue = renderQueue;
			setNow = false;
		}
	}

	public int renderQueue;

	public bool setNow;
}
