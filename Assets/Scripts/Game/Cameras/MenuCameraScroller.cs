using UnityEngine;

namespace RiseAndSwine.Cameras
{
	/// <summary>Pans a menu background camera back and forth along x.</summary>
	public class MenuCameraScroller : MonoBehaviour
	{
		private void Update()
		{
			const float horizontalPanRange = 14f;
			transform.position = new Vector3(Mathf.PingPong(Time.time, horizontalPanRange), transform.position.y, transform.position.z);
		}
	}
}
