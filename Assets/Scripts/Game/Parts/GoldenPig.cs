using System;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>The golden pig part. It has its own looping rolling sound.</summary>
	public class GoldenPig : BasePart
	{
		// How fast the rolling sound's volume follows its target.
		private const float VolumeFollowRate = 5f;

		public override bool CanBeEnclosed()
		{
			return true;
		}

		public override void Initialize()
		{
			CachedRigidbody.linearDamping = 0.5f;
			CachedRigidbody.angularDamping = 1f;
			if (!m_loopingRollingSound)
			{
				m_loopingRollingSound = Singleton<AudioManager>.Instance.SpawnLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.goldenPigRoll, transform).GetComponent<AudioSource>();
			}
			m_loopingRollingSound.volume = 0f;
			AudioOutput.Play(m_loopingRollingSound);
		}

		private void Update()
		{
			UpdateSoundEffect();
		}

		protected override void UpdateSoundEffect()
		{
			if (!m_loopingRollingSound)
			{
				return;
			}
			m_targetVolume = ((!m_isOnGround) ? 0f : (Mathf.Clamp01(CachedRigidbody.linearVelocity.magnitude) / 1f));
			m_loopingRollingSound.volume = Mathf.Lerp(m_loopingRollingSound.volume, m_targetVolume, Time.deltaTime * VolumeFollowRate);
		}

		private AudioSource m_loopingRollingSound;

		private float m_targetVolume;
	}
}
