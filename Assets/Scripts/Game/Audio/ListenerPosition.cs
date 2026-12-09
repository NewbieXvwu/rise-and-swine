using UnityEngine;

namespace RiseAndSwine.Audio
{
	public class ListenerPosition : MonoBehaviour
	{
		private void Start()
		{
			m_cachedTransform = transform;
		}

		private void Update()
		{
			m_cachedTransform.localPosition = new Vector3(0f, 0f, m_cachedTransform.parent.transform.InverseTransformPoint(Vector3.zero).z + -1f);
		}

		private Transform m_cachedTransform;
	}
}
