using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class RandomChildActivator : MonoBehaviour
	{
		public GameObject ActivateChild()
		{
			if (m_children == null || m_children.Count == 0 || RandomChildActivator.s_indexToActivate > m_children.Count - 1)
			{
				return null;
			}
			GameObject result = null;
			for (int i = 0; i < m_children.Count; i++)
			{
				if (i == RandomChildActivator.s_indexToActivate)
				{
					m_children[i].SetActive(true);
					result = m_children[i];
				}
				else
				{
					m_children[i].SetActive(false);
				}
			}
			return result;
		}

		[ContextMenu("Random")]
		private void Rand()
		{
			RandomChildActivator.s_indexToActivate = UnityEngine.Random.Range(0, m_children.Count);
		}

		[FormerlySerializedAs("children")]
		[SerializeField]
		private List<GameObject> m_children;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			RandomChildActivator.s_indexToActivate = 0;
		}

		private static int s_indexToActivate;
	}
}
