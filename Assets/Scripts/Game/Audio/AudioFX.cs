using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Audio
{
	public class AudioFX : MonoBehaviour
	{
		public virtual void Awake()
		{
			if (m_type == AudioFX.FXType.Preprocess)
			{
				ProcessAudio();
			}
		}

		public virtual void Update()
		{
			if (m_type == AudioFX.FXType.Continuous)
			{
				ProcessAudio();
			}
		}

		protected virtual void ProcessAudio()
		{
			if (GetComponent<AudioSource>() == null)
			{
				return;
			}
		}

		[FormerlySerializedAs("type")]
		[SerializeField]
		protected FXType m_type;

		public enum FXType
		{
			Preprocess,
			Continuous
		}
	}
}
