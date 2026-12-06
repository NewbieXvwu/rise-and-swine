using UnityEngine;

namespace RiseAndSwine.Presentation
{
	[ExecuteInEditMode]
	public class SetRendererSortingLayer : MonoBehaviour
	{
		private void OnEnable()
		{
			GetComponent<Renderer>().sortingLayerName = sortingLayerName;
			GetComponent<Renderer>().sortingOrder = sortingOrder;
		}

		[SerializeField]
		private string sortingLayerName = string.Empty;

		[SerializeField]
		private int sortingOrder;
	}
}
