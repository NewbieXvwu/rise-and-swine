using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class LevelStart : MonoBehaviour
	{
		private void OnDrawGizmos()
		{
			Gizmos.DrawIcon(transform.position, "Marker.tga");
		}
	}
}
