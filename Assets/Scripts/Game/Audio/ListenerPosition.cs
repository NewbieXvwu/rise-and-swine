using UnityEngine;

namespace RiseAndSwine.Audio
{
	public class ListenerPosition : MonoBehaviour
	{
		private void Start()
		{
			cachedTransform = transform;
		}

		private void Update()
		{
			cachedTransform.localPosition = new Vector3(0f, 0f, cachedTransform.parent.transform.InverseTransformPoint(Vector3.zero).z + -1f);
		}

		private Transform cachedTransform;
	}
}
