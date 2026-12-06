using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using UnityEngine;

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
			if (soundEffect2d)
			{
				Singleton<AudioManager>.Instance.Play2dEffect(soundEffect2d);
			}
		}

		public string animName;

		public AudioSource soundEffect2d;
	}
}
