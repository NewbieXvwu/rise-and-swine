using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class HUDLayer : MonoBehaviour
	{
		public float GetDepth()
		{
			return FindDepth(transform, transform.position.z);
		}

		private float FindDepth(Transform obj, float parentDepth)
		{
			float depth = parentDepth - obj.localPosition.z;
			float maxDepth = depth;
			for (int childIndex = 0; childIndex < obj.childCount; childIndex++)
			{
				float childDepth = FindDepth(obj.GetChild(childIndex), depth);
				if (childDepth > maxDepth)
				{
					maxDepth = childDepth;
				}
			}
			return maxDepth;
		}

		private void OnEnable()
		{
			Singleton<GuiManager>.Instance.AddLayer(this);
		}

		private void OnDisable()
		{
			Singleton<GuiManager>.Instance.RemoveLayer(this);
		}
	}
}
