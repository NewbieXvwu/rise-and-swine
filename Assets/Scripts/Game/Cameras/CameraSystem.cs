using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Cameras
{
	public class CameraSystem : MonoBehaviour
	{
		private void Awake()
		{
			Vector3 cameraPosition = transform.position;
			const float cameraSpawnDepthOffset = -100f;
			cameraPosition.z += cameraSpawnDepthOffset;
			foreach (GameObject cameraPrefab in m_cameraPrefabs)
			{
				GameObject cameraObject = Instantiate<GameObject>(cameraPrefab);
				cameraObject.name = cameraPrefab.name;
				cameraObject.transform.parent = transform;
				cameraObject.transform.position = cameraPosition;
			}
		}

		[SerializeField]
		private List<GameObject> m_cameraPrefabs;
	}
}
