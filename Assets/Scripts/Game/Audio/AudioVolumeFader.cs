using System.Collections;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Audio
{
	[RequireComponent(typeof(AudioSource))]
	public class AudioVolumeFader : MonoBehaviour
	{
		private void Start()
		{
			m_fadeAudioSource = gameObject.GetComponent<AudioSource>();
			m_originalVolume = m_fadeAudioSource.volume;
			m_fadeStep = m_originalVolume / m_fadeTime;
			m_fadeAudioSource.volume = 0f;
		}

		public float FadeIn()
		{
			m_activeFade = AudioVolumeFader.ActiveFade.FadeIn;
			StartCoroutine(DoFadeIn());
			return m_fadeTime;
		}

		public float FadeOut()
		{
			m_activeFade = AudioVolumeFader.ActiveFade.FadeOut;
			StartCoroutine(DoFadeOut());
			return m_fadeTime;
		}

		private IEnumerator DoFadeOut()
		{
			while (m_activeFade == AudioVolumeFader.ActiveFade.FadeIn)
			{
				yield return new WaitForEndOfFrame();
			}
			m_activeFade = AudioVolumeFader.ActiveFade.FadeOut;
			float linearVolume = m_fadeAudioSource.volume;
			while (linearVolume > 0f && m_activeFade != AudioVolumeFader.ActiveFade.FadeIn)
			{
				linearVolume -= m_fadeStep * Time.deltaTime;
				linearVolume = Mathf.Clamp(linearVolume, 0f, m_originalVolume);
				m_fadeAudioSource.volume = linearVolume;
				yield return new WaitForEndOfFrame();
			}
			m_activeFade = AudioVolumeFader.ActiveFade.NoFade;
			yield break;
		}

		private IEnumerator DoFadeIn()
		{
			while (m_activeFade == AudioVolumeFader.ActiveFade.FadeOut)
			{
				yield return new WaitForEndOfFrame();
			}
			m_activeFade = AudioVolumeFader.ActiveFade.FadeIn;
			float linearVolume = m_fadeAudioSource.volume;
			while (linearVolume < m_originalVolume && m_activeFade != AudioVolumeFader.ActiveFade.FadeOut)
			{
				linearVolume += m_fadeStep * Time.deltaTime;
				linearVolume = Mathf.Clamp(linearVolume, 0f, m_originalVolume);
				m_fadeAudioSource.volume = linearVolume;
				yield return new WaitForEndOfFrame();
			}
			m_activeFade = AudioVolumeFader.ActiveFade.NoFade;
			yield break;
		}

		[FormerlySerializedAs("fadeTime")]
		[SerializeField]
		private float m_fadeTime = 1f;

		private float m_originalVolume = 1f;

		private float m_fadeStep = 1f;

		private AudioSource m_fadeAudioSource;

		private ActiveFade m_activeFade;

		private enum ActiveFade
		{
			NoFade,
			FadeOut,
			FadeIn
		}
	}
}
