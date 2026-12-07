using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class JunkPrize : MonoBehaviour
	{
		private void Start()
		{
			Vector3 launchDirection = Vector3.up;
			float horizontalSign = (UnityEngine.Random.value >= 0.5f) ? -1f : 1f;
			launchDirection = Quaternion.AngleAxis(horizontalSign * UnityEngine.Random.Range(30f, 60f), Vector3.forward) * launchDirection;
			Vector3 force = launchDirection * 15f;
			Rigidbody prizeBody = GetComponent<Rigidbody>();
			prizeBody.AddForce(force, ForceMode.Impulse);
			prizeBody.AddTorque(new Vector3(0f, 0f, 5f), ForceMode.Impulse);
			Destroy(gameObject, 3f);
		}
	}
}
