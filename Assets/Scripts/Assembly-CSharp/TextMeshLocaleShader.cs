using UnityEngine;

public class TextMeshLocaleShader : MonoBehaviour, ITextObjectUpdatedReceiver
{
	public void TextUpdated(GameObject caller)
	{
		if (caller != gameObject)
		{
			return;
		}
		if (renderer == null)
		{
			renderer = GetComponent<Renderer>();
			TextMesh component = GetComponent<TextMesh>();
			if (component != null)
			{
				originalColor = component.color;
			}
		}
		if (renderer != null)
		{
			renderer.material.shader = shader;
			renderer.material.color = originalColor;
		}
	}

	[SerializeField]
	private Shader shader;

	private Renderer renderer;

	private Color originalColor = Color.white;
}
