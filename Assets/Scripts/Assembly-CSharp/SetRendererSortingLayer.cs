using UnityEngine;

[ExecuteInEditMode]
public class SetRendererSortingLayer : MonoBehaviour
{
	private void OnEnable()
	{
		base.GetComponent<Renderer>().sortingLayerName = sortingLayerName;
		base.GetComponent<Renderer>().sortingOrder = sortingOrder;
	}

	[SerializeField]
	private string sortingLayerName = string.Empty;

	[SerializeField]
	private int sortingOrder;
}
