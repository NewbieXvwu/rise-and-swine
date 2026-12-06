using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class FixedRotation : MonoBehaviour
	{
		private void LateUpdate()
		{
			transform.rotation = Quaternion.identity;
		}
	}
}
