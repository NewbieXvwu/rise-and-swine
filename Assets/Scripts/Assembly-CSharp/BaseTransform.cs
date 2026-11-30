using UnityEngine;

public class BaseTransform : MonoBehaviour
{
	public void Awake()
	{
		position = base.transform.position;
		rotation = base.transform.rotation;
		localScale = base.transform.localScale;
	}

	public Vector3 position;

	public Quaternion rotation;

	public Vector3 localScale;
}
