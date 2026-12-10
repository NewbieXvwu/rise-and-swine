using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Audio
{
	public class PlayBundleAudio : WPFMonoBehaviour
	{
		private void Start()
		{
			if (m_playOnStart)
			{
				Play2dEffect();
			}
		}

		public void Play2dEffect()
		{
			AudioSource loadedAudioSource = WPFMonoBehaviour.gameData.commonAudioCollection.GetLoadedAudioSource(m_bundleAudio);
			if (loadedAudioSource != null)
			{
				Singleton<AudioManager>.Instance.Play2dEffect(loadedAudioSource);
			}
		}

		[FormerlySerializedAs("bundleAudio")]
		[SerializeField]
		private BundleDataObject m_bundleAudio;

		[FormerlySerializedAs("playOnStart")]
		[SerializeField]
		private bool m_playOnStart;
	}
}
