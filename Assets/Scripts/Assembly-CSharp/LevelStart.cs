using UnityEngine;

public class LevelStart : MonoBehaviour
{
	private void OnDrawGizmos()
	{
		Gizmos.DrawIcon(transform.position, "Marker.tga");
	}
}
