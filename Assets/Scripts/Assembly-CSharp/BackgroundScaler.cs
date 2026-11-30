using UnityEngine;

public class BackgroundScaler : MonoBehaviour
{
	private void Awake()
	{
		originalScale = base.transform.localScale;
	}

	private void Update()
	{
		base.transform.localScale = new Vector3(originalScale.x * (float)Screen.width / (float)Screen.height / 1.33333337f, originalScale.y, originalScale.z);
	}

	private Vector3 originalScale;
}
