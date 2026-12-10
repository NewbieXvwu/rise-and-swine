using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>Fades a black mask to transparent over a tenth of a second, then destroys it.</summary>
	public class LevelLoaderMask : MonoBehaviour
	{
		// The mask fades in a tenth of a second.
		private const float FadeRate = 10f;

		private void Update()
		{
			fade += Time.deltaTime * FadeRate;
			GetComponent<Renderer>().material.color = Color.Lerp(Color.black, targetColor, fade);
			if (fade >= 1f)
			{
				Destroy(gameObject);
			}
		}

		private float fade;

		private Color targetColor = new Color(0f, 0f, 0f, 0f);
	}
}
