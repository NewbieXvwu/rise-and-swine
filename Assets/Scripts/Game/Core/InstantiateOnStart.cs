using UnityEngine;

namespace RiseAndSwine.Core
{
	public class InstantiateOnStart : MonoBehaviour
	{
		private void Start()
		{
			if (GetComponent<Renderer>())
			{
				GetComponent<Renderer>().enabled = m_selfRendererEnabled;
			}
			if (m_Prefab)
			{
				GameObject gameObject = Instantiate<GameObject>(m_Prefab, transform.position, transform.rotation);
				if (m_MakeItChild)
				{
					gameObject.transform.parent = transform;
				}
			}
		}

		public GameObject m_Prefab;

		public bool m_MakeItChild = true;

		public bool m_selfRendererEnabled = true;
	}
}
