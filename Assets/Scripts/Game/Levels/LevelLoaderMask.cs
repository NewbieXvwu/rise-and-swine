using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>Fades a black mask to transparent over a tenth of a second, then destroys it.</summary>
	public class LevelLoaderMask : MonoBehaviour
	{
		private void Update()
		{
			fade += Time.deltaTime * 10f;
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
