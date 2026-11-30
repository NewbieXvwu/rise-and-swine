using System.Collections.Generic;
using UnityEngine;

public class CameraSystem : MonoBehaviour
{
	private void Awake()
	{
		Vector3 position = transform.position;
		position.z += -100f;
		foreach (GameObject gameObject in m_cameraPrefabs)
		{
			GameObject gameObject2 = Instantiate<GameObject>(gameObject);
			gameObject2.name = gameObject.name;
			gameObject2.transform.parent = transform;
			gameObject2.transform.position = position;
		}
	}

	public List<GameObject> m_cameraPrefabs;
}
