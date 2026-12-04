using UnityEngine;
using TMPro;

public class TextMeshLocaleShader : MonoBehaviour, ITextObjectUpdatedReceiver
{
	public void TextUpdated(GameObject caller)
	{
		// Disabled components also receive TextUpdated messages.
		if (caller != gameObject || GetComponent<TMP_Text>() != null)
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
