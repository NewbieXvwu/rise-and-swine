using UnityEngine;

namespace RiseAndSwine.Audio
{
	public class NoiseLevel : MonoBehaviour
	{
		public float Level
		{
			get
			{
				return noiseLevel * GetComponent<AudioSource>().volume / baseVolume;
			}
		}

		private void Awake()
		{
			baseVolume = GetComponent<AudioSource>().volume;
		}

		[SerializeField]
		private float noiseLevel;

		private float baseVolume;
	}
}
