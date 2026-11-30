using UnityEngine;

public class RandomRotation : MonoBehaviour
{
	private void Awake()
	{
		rotationVelocity = UnityEngine.Random.Range(minRotation, maxRotation);
		currentRotation = base.transform.rotation.eulerAngles;
	}

	private void Update()
	{
		currentRotation.z = currentRotation.z + rotationVelocity * Time.unscaledDeltaTime;
		base.transform.rotation = Quaternion.Euler(currentRotation);
	}

	[SerializeField]
	private float maxRotation;

	[SerializeField]
	private float minRotation;

	private float rotationVelocity;

	private Vector3 currentRotation;
}
