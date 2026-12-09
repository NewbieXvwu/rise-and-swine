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
			if (GetComponent<AnimationPlayback>() && !string.IsNullOrEmpty(m_animationName))
			{
				GetComponent<AnimationPlayback>().Play(m_animationName);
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

		[FormerlySerializedAs("animName")]
		[SerializeField]
		private string m_animationName;

		[FormerlySerializedAs("soundEffect2d")]
		[SerializeField]
		private AudioSource m_soundEffect2d;
	}
}
