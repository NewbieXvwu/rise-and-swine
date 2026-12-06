using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class BackgroundMaskPosition : MonoBehaviour
	{
		private void OnEnable()
		{
			BackgroundMask.Show(true, this, sortingLayerName, transform, Vector3.zero, false);
		}

		private void OnDisable()
		{
			BackgroundMask.Show(false, this, string.Empty, null, default(Vector3), false);
		}

		[SerializeField]
		private string sortingLayerName = "Default";
	}
}
