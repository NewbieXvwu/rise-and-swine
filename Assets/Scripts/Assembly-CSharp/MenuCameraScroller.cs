using UnityEngine;

public class MenuCameraScroller : MonoBehaviour
{
	private void Update()
	{
		transform.position = new Vector3(Mathf.PingPong(Time.time, 14f), transform.position.y, transform.position.z);
	}
}
