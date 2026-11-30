using System.Collections.Generic;
using UnityEngine;

[ExecuteInEditMode]
public class PositionSerializer : ExportAction, IDataLoadedReceiver
{
	public void OnDataLoaded()
	{
		if (base.transform.childCount != prefab.transform.childCount)
		{
			for (int i = 0; i < prefab.transform.childCount; i++)
			{
				GameObject gameObject = prefab.transform.GetChild(i).gameObject;
				GameObject gameObject2 = UnityEngine.Object.Instantiate<GameObject>(gameObject);
				gameObject2.transform.parent = base.transform;
				if (childLocalPositions.Count >= prefab.transform.childCount)
				{
					gameObject2.transform.localPosition = childLocalPositions[i];
				}
			}
		}
	}

	public void DestroyChildren()
	{
		for (int i = base.transform.childCount - 1; i >= 0; i--)
		{
			UnityEngine.Object.DestroyImmediate(base.transform.GetChild(i).gameObject);
		}
	}

	public override void StartActions()
	{
		if (base.transform.childCount == 0)
		{
			return;
		}
		DestroyChildren();
	}

	public override void EndActions()
	{
		OnDataLoaded();
	}

	public void SavePositions()
	{
		childLocalPositions = new List<Vector3>();
		for (int i = 0; i < base.transform.childCount; i++)
		{
			Vector3 localPosition = base.transform.GetChild(i).localPosition;
			childLocalPositions.Add(localPosition);
		}
	}

	public GameObject prefab;

	[HideInInspector]
	[SerializeField]
	private GameObject prefabCache;

	[SerializeField]
	private List<Vector3> childLocalPositions;
}
