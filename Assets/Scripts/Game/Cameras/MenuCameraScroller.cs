using UnityEngine;

namespace RiseAndSwine.Cameras
{
	public class MenuCameraScroller : MonoBehaviour
	{
		private void Update()
		{
			const float horizontalPanRange = 14f;
			transform.position = new Vector3(Mathf.PingPong(Time.time, horizontalPanRange), transform.position.y, transform.position.z);
		}
	}
}
