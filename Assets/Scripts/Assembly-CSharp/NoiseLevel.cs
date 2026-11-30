using UnityEngine;

public class NoiseLevel : MonoBehaviour
{
	public float Level
	{
		get
		{
			return noiseLevel * base.GetComponent<AudioSource>().volume / baseVolume;
		}
	}

	private void Awake()
	{
		baseVolume = base.GetComponent<AudioSource>().volume;
	}

	[SerializeField]
	private float noiseLevel;

	private float baseVolume;
}
