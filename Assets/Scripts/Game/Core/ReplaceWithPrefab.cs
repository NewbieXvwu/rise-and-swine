using UnityEngine;

namespace RiseAndSwine.Core
{
	public class ReplaceWithPrefab : MonoBehaviour
	{
		private void Awake()
		{
			if (prefab == null)
			{
				return;
			}
			GameObject gameObject = Instantiate<GameObject>(prefab);
			gameObject.transform.parent = transform.parent;
			gameObject.transform.localPosition = transform.localPosition;
			gameObject.transform.localRotation = transform.localRotation;
			gameObject.transform.localScale = transform.localScale;
			Destroy(base.gameObject);
		}

		public GameObject prefab;
	}
}
