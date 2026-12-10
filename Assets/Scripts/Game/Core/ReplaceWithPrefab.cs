using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>Replaces its GameObject with a copy of a prefab in the same place when it wakes.</summary>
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
