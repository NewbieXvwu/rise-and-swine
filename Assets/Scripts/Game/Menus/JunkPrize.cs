using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class JunkPrize : MonoBehaviour
	{
		// The launch direction is picked at random within this angle range,
		// in degrees from straight up.
		private const float MinimumLaunchAngle = 30f;

		private const float MaximumLaunchAngle = 60f;

		// Impulse that throws the junk prize up and out.
		private const float LaunchImpulse = 15f;

		// Spin impulse around the z axis.
		private const float SpinImpulse = 5f;

		// How long the prize stays before it is destroyed.
		private const float LifetimeSeconds = 3f;

		private void Start()
		{
			Vector3 launchDirection = Vector3.up;
			float horizontalSign = (UnityEngine.Random.value >= 0.5f) ? -1f : 1f;
			launchDirection = Quaternion.AngleAxis(horizontalSign * UnityEngine.Random.Range(MinimumLaunchAngle, MaximumLaunchAngle), Vector3.forward) * launchDirection;
			Vector3 force = launchDirection * LaunchImpulse;
			Rigidbody prizeBody = GetComponent<Rigidbody>();
			prizeBody.AddForce(force, ForceMode.Impulse);
			prizeBody.AddTorque(new Vector3(0f, 0f, SpinImpulse), ForceMode.Impulse);
			Destroy(gameObject, LifetimeSeconds);
		}
	}
}
