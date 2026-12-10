using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Audio
{
	public class NoiseLevel : MonoBehaviour
	{
		public float Level
		{
			get
			{
				return m_noiseLevel * GetComponent<AudioSource>().volume / m_baseVolume;
			}
		}

		private void Awake()
		{
			m_baseVolume = GetComponent<AudioSource>().volume;
		}

		[FormerlySerializedAs("noiseLevel")]
		[SerializeField]
		private float m_noiseLevel;

		private float m_baseVolume;
	}
}
