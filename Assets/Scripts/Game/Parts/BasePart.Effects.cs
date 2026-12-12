using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Presentation;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public partial class BasePart
	{
		public void PlayCollisionAudio(BasePart collisionPart, Collision collisionData)
		{
			const float minRelativeSpeedForAudio = 2.5f;
			if (collisionData.relativeVelocity.magnitude < minRelativeSpeedForAudio)
			{
				return;
			}
			AudioSource[] array = null;
			AudioSource[] array2 = null;
			AudioManager.AudioMaterial audioMaterial = collisionPart.AudioMaterial;
			if (audioMaterial != AudioManager.AudioMaterial.Metal)
			{
				if (audioMaterial != AudioManager.AudioMaterial.Wood)
				{
					array = null;
					array2 = null;
				}
				else
				{
					array = WPFMonoBehaviour.gameData.commonAudioCollection.collisionWoodHit;
					array2 = WPFMonoBehaviour.gameData.commonAudioCollection.collisionWoodDamage;
				}
			}
			else
			{
				array = WPFMonoBehaviour.gameData.commonAudioCollection.collisionMetalHit;
				array2 = WPFMonoBehaviour.gameData.commonAudioCollection.collisionMetalDamage;
			}
			float num = 1f;
			if (this is GoldenPig)
			{
				array = WPFMonoBehaviour.gameData.commonAudioCollection.goldenPigHit;
				array2 = array;
				const float goldenPigImpactSpeedMultiplier = 1.5f;
				num = goldenPigImpactSpeedMultiplier;
			}
			if (array != null && array2 != null)
			{
				float num2 = 0f;
				Vector3 soundPosition = Vector3.zero;
				for (int i = 0; i < collisionData.contactCount; i++)
				{
					ContactPoint contactPoint = collisionData.GetContact(i);
					float num3 = Vector3.Dot(collisionData.relativeVelocity, contactPoint.normal);
					if (num3 > num2)
					{
						num2 = num3 * num;
						soundPosition = contactPoint.point;
					}
				}
				const float damageSoundImpactSpeed = 8f;
				const float hitSoundImpactSpeed = 2.5f;
				if (num2 > damageSoundImpactSpeed)
				{
					Singleton<AudioManager>.Instance.SpawnOneShotEffect(array2, soundPosition);
				}
				else if (num2 > hitSoundImpactSpeed)
				{
					AudioSource audioSource = Singleton<AudioManager>.Instance.SpawnOneShotEffect(array, soundPosition);
					if (audioSource)
					{
						const float hitVolumeSpeedOffset = 2f;
						const float hitVolumeSpeedRange = 8f;
						audioSource.volume = (num2 - hitVolumeSpeedOffset) / hitVolumeSpeedRange;
					}
				}
			}
		}

		public void PlayBreakAudio(BasePart breakingPart)
		{
			AudioManager.AudioMaterial audioMaterial = breakingPart.AudioMaterial;
			AudioSource[] array;
			if (audioMaterial != AudioManager.AudioMaterial.Metal)
			{
				if (audioMaterial != AudioManager.AudioMaterial.Wood)
				{
					array = null;
				}
				else
				{
					array = WPFMonoBehaviour.gameData.commonAudioCollection.collisionWoodDestroy;
				}
			}
			else
			{
				array = WPFMonoBehaviour.gameData.commonAudioCollection.collisionMetalBreak;
			}
			if (array != null)
			{
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(array, breakingPart.transform.position);
			}
		}

		private void AddShineEffect()
		{
			if (WPFMonoBehaviour.levelManager != null && HasTag("Gold"))
			{
				SpriteShineEffect.AddOneTimeShine(gameObject);
			}
		}

		public void HandleJointBreak(float breakForce, bool playEffects = true)
		{
			// Contraption shifts the flags before processing this detach on its next pass.
			const int deferredJointDetachFlag = 2;
			contraption.m_jointDetached |= deferredJointDetachFlag;
			if (playEffects)
			{
				PlayBreakAudio(this);
				Vector3 position = transform.position;
				Vector3 normalized = CachedRigidbody.linearVelocity.normalized;
				GameObject sprite = (Id != PartIds.WoodenFrame && Id != PartIds.Pig) ? WPFMonoBehaviour.gameData.m_snapSprite : WPFMonoBehaviour.gameData.m_krakSprite;
				WPFMonoBehaviour.effectManager.ShowBreakEffect(sprite, position - 2f * normalized + new Vector3(0f, 0f, -10f), Quaternion.AngleAxis(UnityEngine.Random.Range(-30f, 30f), Vector3.forward));
			}
		}

		private void SpawnSlidingSound()
		{
			if (m_slidingSound)
			{
				AudioOutput.Stop(m_slidingSound);
			}
			m_slidingSound = Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.partSlideOnIceLoop, transform);
			if (m_slidingSound)
			{
				m_slidingSound.volume = 0f;
			}
		}
	}
}
