using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class BaseTransform : MonoBehaviour
	{
		public void Awake()
		{
			position = transform.position;
			rotation = transform.rotation;
			localScale = transform.localScale;
		}

		public Vector3 position;

		public Quaternion rotation;

		public Vector3 localScale;
	}
}
