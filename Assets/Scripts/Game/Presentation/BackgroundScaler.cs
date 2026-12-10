using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class BackgroundScaler : MonoBehaviour
	{
		// The background is drawn for a 4:3 screen and stretched to the actual one.
		private const float DesignAspect = 1.33333337f;

		private void Awake()
		{
			originalScale = transform.localScale;
		}

		private void Update()
		{
			transform.localScale = new Vector3(originalScale.x * (float)Screen.width / (float)Screen.height / DesignAspect, originalScale.y, originalScale.z);
		}

		private Vector3 originalScale;
	}
}
