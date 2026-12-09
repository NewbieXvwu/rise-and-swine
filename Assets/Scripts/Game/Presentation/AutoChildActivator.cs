using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class AutoChildActivator : MonoBehaviour
	{
		private void Awake()
		{
			ActivateChild((m_activatedChild >= 0) ? m_activatedChild : UnityEngine.Random.Range(0, m_children.Count));
		}

		private void ActivateChild(int childIndex)
		{
			if (m_children == null || m_children.Count == 0)
			{
				return;
			}
			for (int i = 0; i < m_children.Count; i++)
			{
				if (i == childIndex)
				{
					m_children[i].SetActive(true);
				}
				else
				{
					m_children[i].SetActive(false);
				}
			}
			m_activatedChild = childIndex;
		}

		private void LateUpdate()
		{
			if (m_persist)
			{
				ActivateChild(m_activatedChild);
			}
		}

		[FormerlySerializedAs("children")]
		[SerializeField]
		private List<GameObject> m_children;

		[FormerlySerializedAs("persist")]
		[SerializeField]
		private bool m_persist;

		[FormerlySerializedAs("activatedChild")]
		[SerializeField]
		[HideInInspector]
		private int m_activatedChild = -1;
	}
}
