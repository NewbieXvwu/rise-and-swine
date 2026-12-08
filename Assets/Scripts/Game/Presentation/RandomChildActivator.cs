using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class RandomChildActivator : MonoBehaviour
	{
		public GameObject ActivateChild()
		{
			if (children == null || children.Count == 0 || RandomChildActivator.indexToActivate > children.Count - 1)
			{
				return null;
			}
			GameObject result = null;
			for (int i = 0; i < children.Count; i++)
			{
				if (i == RandomChildActivator.indexToActivate)
				{
					children[i].SetActive(true);
					result = children[i];
				}
				else
				{
					children[i].SetActive(false);
				}
			}
			return result;
		}

		[ContextMenu("Random")]
		private void Rand()
		{
			RandomChildActivator.indexToActivate = UnityEngine.Random.Range(0, children.Count);
		}

		public List<GameObject> children;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			RandomChildActivator.indexToActivate = 0;
		}

		public static int indexToActivate;
	}
}
