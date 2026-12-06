using System;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class GoldenPig : BasePart
	{
		public override bool CanBeEnclosed()
		{
			return true;
		}

		public override void Initialize()
		{
			CachedRigidbody.linearDamping = 0.5f;
			CachedRigidbody.angularDamping = 1f;
			if (!loopingRollingSound)
			{
				loopingRollingSound = Singleton<AudioManager>.Instance.SpawnLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.goldenPigRoll, transform).GetComponent<AudioSource>();
			}
			loopingRollingSound.volume = 0f;
			AudioOutput.Play(loopingRollingSound);
		}

		private void Update()
		{
			UpdateSoundEffect();
		}

		protected override void UpdateSoundEffect()
		{
			if (!loopingRollingSound)
			{
				return;
			}
			targetVolume = ((!m_isOnGround) ? 0f : (Mathf.Clamp01(CachedRigidbody.linearVelocity.magnitude) / 1f));
			loopingRollingSound.volume = Mathf.Lerp(loopingRollingSound.volume, targetVolume, Time.deltaTime * 5f);
		}

		private AudioSource loopingRollingSound;

		private float targetVolume;
	}
}
