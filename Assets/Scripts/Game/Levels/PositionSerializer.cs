using System.Collections.Generic;
using RiseAndSwine.Cameras;
using RiseAndSwine.Messages;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>Rebuilds its children from a prefab at their saved local positions when the level data has loaded; SavePositions records the positions.</summary>
	[ExecuteInEditMode]
	public class PositionSerializer : ExportAction, IDataLoadedReceiver
	{
		public void OnDataLoaded()
		{
			if (transform.childCount != prefab.transform.childCount)
			{
				for (int i = 0; i < prefab.transform.childCount; i++)
				{
					GameObject gameObject = prefab.transform.GetChild(i).gameObject;
					GameObject childInstance = Instantiate<GameObject>(gameObject);
					childInstance.transform.parent = transform;
					if (childLocalPositions.Count >= prefab.transform.childCount)
					{
						childInstance.transform.localPosition = childLocalPositions[i];
					}
				}
			}
		}

		public void DestroyChildren()
		{
			for (int i = transform.childCount - 1; i >= 0; i--)
			{
				DestroyImmediate(transform.GetChild(i).gameObject);
			}
		}

		public override void StartActions()
		{
			if (transform.childCount == 0)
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
			for (int i = 0; i < transform.childCount; i++)
			{
				Vector3 localPosition = transform.GetChild(i).localPosition;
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
}
