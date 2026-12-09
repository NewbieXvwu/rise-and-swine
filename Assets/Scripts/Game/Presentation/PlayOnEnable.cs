using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class PlayOnEnable : MonoBehaviour
	{
		private void OnEnable()
		{
			if (GetComponent<AnimationPlayback>() && !string.IsNullOrEmpty(animName))
			{
				GetComponent<AnimationPlayback>().Play(animName);
			}
			if (GetComponent<ParticleSystem>())
			{
				GetComponent<ParticleSystem>().Play();
			}
			if (m_soundEffect2d)
			{
				Singleton<AudioManager>.Instance.Play2dEffect(m_soundEffect2d);
			}
		}

		public string animName;

		[FormerlySerializedAs("soundEffect2d")]
		public AudioSource m_soundEffect2d;
	}
}
