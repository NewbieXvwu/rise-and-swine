using UnityEngine;
using TMPro;

public class TextMeshLocaleShader : MonoBehaviour, ITextObjectUpdatedReceiver
{
	private void Awake()
	{
		// Converted text draws through the TMP material; the legacy bitmap
		// shader must not replace the distance-field one. The converter also
		// removes this component from converted objects.
		if (GetComponent<TMPro.TMP_Text>() != null)
		{
			enabled = false;
		}
	}

	public void TextUpdated(GameObject caller)
	{
		if (caller != gameObject)
		{
			return;
		}
		if (renderer == null)
		{
			renderer = GetComponent<Renderer>();
			// Converted text draws through the TMP material; the custom
			// TextMesh shader would replace its distance-field shader.
			if (GetComponent<TMP_Text>() != null)
			{
				return;
			}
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
