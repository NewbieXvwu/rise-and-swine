using System.Collections;
using UnityEngine;

namespace RiseAndSwine.Audio
{
	[RequireComponent(typeof(AudioSource))]
	public class AudioVolumeFader : MonoBehaviour
	{
		private void Start()
		{
			fadeAudioSource = gameObject.GetComponent<AudioSource>();
			originalVolume = fadeAudioSource.volume;
			fadeStep = originalVolume / fadeTime;
			fadeAudioSource.volume = 0f;
		}

		public float FadeIn()
		{
			activeFade = AudioVolumeFader.ActiveFade.FadeIn;
			StartCoroutine(DoFadeIn());
			return fadeTime;
		}

		public float FadeOut()
		{
			activeFade = AudioVolumeFader.ActiveFade.FadeOut;
			StartCoroutine(DoFadeOut());
			return fadeTime;
		}

		private IEnumerator DoFadeOut()
		{
			while (activeFade == AudioVolumeFader.ActiveFade.FadeIn)
			{
				yield return new WaitForEndOfFrame();
			}
			activeFade = AudioVolumeFader.ActiveFade.FadeOut;
			float linearVolume = fadeAudioSource.volume;
			while (linearVolume > 0f && activeFade != AudioVolumeFader.ActiveFade.FadeIn)
			{
				linearVolume -= fadeStep * Time.deltaTime;
				linearVolume = Mathf.Clamp(linearVolume, 0f, originalVolume);
				fadeAudioSource.volume = linearVolume;
				yield return new WaitForEndOfFrame();
			}
			activeFade = AudioVolumeFader.ActiveFade.NoFade;
			yield break;
		}

		private IEnumerator DoFadeIn()
		{
			while (activeFade == AudioVolumeFader.ActiveFade.FadeOut)
			{
				yield return new WaitForEndOfFrame();
			}
			activeFade = AudioVolumeFader.ActiveFade.FadeIn;
			float linearVolume = fadeAudioSource.volume;
			while (linearVolume < originalVolume && activeFade != AudioVolumeFader.ActiveFade.FadeOut)
			{
				linearVolume += fadeStep * Time.deltaTime;
				linearVolume = Mathf.Clamp(linearVolume, 0f, originalVolume);
				fadeAudioSource.volume = linearVolume;
				yield return new WaitForEndOfFrame();
			}
			activeFade = AudioVolumeFader.ActiveFade.NoFade;
			yield break;
		}

		[SerializeField]
		private float fadeTime = 1f;

		private float originalVolume = 1f;

		private float fadeStep = 1f;

		private AudioSource fadeAudioSource;

		private ActiveFade activeFade;

		private enum ActiveFade
		{
			NoFade,
			FadeOut,
			FadeIn
		}
	}
}
