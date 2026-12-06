using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class BackgroundScaler : MonoBehaviour
	{
		private void Awake()
		{
			originalScale = transform.localScale;
		}

		private void Update()
		{
			transform.localScale = new Vector3(originalScale.x * (float)Screen.width / (float)Screen.height / 1.33333337f, originalScale.y, originalScale.z);
		}

		private Vector3 originalScale;
	}
}
