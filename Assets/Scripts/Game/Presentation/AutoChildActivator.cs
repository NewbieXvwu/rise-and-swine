using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class AutoChildActivator : MonoBehaviour
	{
		private void Awake()
		{
			ActivateChild((activatedChild >= 0) ? activatedChild : UnityEngine.Random.Range(0, children.Count));
		}

		private void ActivateChild(int childIndex)
		{
			if (children == null || children.Count == 0)
			{
				return;
			}
			for (int i = 0; i < children.Count; i++)
			{
				if (i == childIndex)
				{
					children[i].SetActive(true);
				}
				else
				{
					children[i].SetActive(false);
				}
			}
			activatedChild = childIndex;
		}

		private void LateUpdate()
		{
			if (persist)
			{
				ActivateChild(activatedChild);
			}
		}

		[SerializeField]
		private List<GameObject> children;

		[SerializeField]
		private bool persist;

		[SerializeField]
		[HideInInspector]
		private int activatedChild = -1;
	}
}
