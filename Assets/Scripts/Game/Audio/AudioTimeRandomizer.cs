using System.Collections;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Audio
{
	public class AudioTimeRandomizer : MonoBehaviour
	{
		private void Start()
		{
			m_baseAudioSource = GetComponent<AudioSource>();
			m_audioManager = Singleton<AudioManager>.Instance;
			StartCoroutine(SpawnAudios());
		}

		private void OnDestroy()
		{
			m_doRandomize = false;
		}

		private IEnumerator SpawnAudios()
		{
			while (m_doRandomize)
			{
				yield return new WaitForSeconds(UnityEngine.Random.Range(m_minDelay, m_maxDelay));
				if (m_is3DSound)
				{
					m_audioManager.SpawnOneShotEffect(m_baseAudioSource, transform);
				}
				else
				{
					m_audioManager.Play2dEffect(m_baseAudioSource);
				}
			}
			yield break;
		}

		[FormerlySerializedAs("minDelay")]
		[SerializeField]
		private float m_minDelay = 1f;

		[FormerlySerializedAs("maxDelay")]
		[SerializeField]
		private float m_maxDelay = 2f;

		[FormerlySerializedAs("is3DSound")]
		[SerializeField]
		private bool m_is3DSound;

		private AudioSource m_baseAudioSource;

		private AudioManager m_audioManager;

		private bool m_doRandomize = true;
	}
}
