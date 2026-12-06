using UnityEngine;

public class FixedRotation : MonoBehaviour
{
	private void LateUpdate()
	{
		transform.rotation = Quaternion.identity;
	}
}
