using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class PlayParticlesOnCollision : WPFMonoBehaviour
	{
		public bool Enabled
		{
			get
			{
				return m_enabled;
			}
			set
			{
				m_lastPlayTime = 0f;
				m_enabled = value;
			}
		}

		private bool HandleContactPoint(ContactPoint cp, Collision coll)
		{
			bool result = false;
			if ((m_collisionLayerMask.value & 1 << cp.otherCollider.gameObject.layer) != 0)
			{
				if (Time.time - m_lastPlayTime >= m_timeout && coll.relativeVelocity.magnitude > m_minRelativeSpeed)
				{
					Vector3 point = cp.point;
					point.z += m_particleZOffset;
					using (List<Action>.Enumerator enumerator = m_actionList.GetEnumerator())
					{
						while (enumerator.MoveNext())
						{
							switch (enumerator.Current)
							{
								case PlayParticlesOnCollision.Action.PlayByEffectManager:
									WPFMonoBehaviour.effectManager.CreateParticles(m_particlesPrefab, point, false);
									break;
								case PlayParticlesOnCollision.Action.ShowEffectByEffectManager:
									WPFMonoBehaviour.effectManager.ShowBreakEffect(m_particlesPrefab, point, Quaternion.identity);
									break;
								case PlayParticlesOnCollision.Action.PlayParticleSystem:
									m_particlesPrefab.GetComponent<ParticleSystem>().Play();
									break;
								case PlayParticlesOnCollision.Action.Instantinate:
									Instantiate<GameObject>(m_particlesPrefab, point, Quaternion.identity);
									break;
								case PlayParticlesOnCollision.Action.SpawnAudioOneShotEffect:
									if (m_audioOneShotEffect)
									{
										Singleton<AudioManager>.Instance.SpawnOneShotEffect(m_audioOneShotEffect, point);
									}
									break;
							}
						}
					}
					m_lastPlayTime = Time.time;
				}
				result = !m_playOnEachContact;
			}
			return result;
		}

		private void HandleCollisionEvent(CollisionEvent collEvent, Collision coll)
		{
			if (m_enabled && m_collisionEvent == collEvent)
			{
				for (int i = 0; i < coll.contactCount; i++)
				{
					ContactPoint cp = coll.GetContact(i);
					if (HandleContactPoint(cp, coll))
					{
						break;
					}
				}
			}
		}

		public void OnCollisionEnter(Collision coll)
		{
			HandleCollisionEvent(PlayParticlesOnCollision.CollisionEvent.Enter, coll);
		}

		public void OnCollisionStay(Collision coll)
		{
			HandleCollisionEvent(PlayParticlesOnCollision.CollisionEvent.Stay, coll);
		}

		public void OnCollisionExit(Collision coll)
		{
			HandleCollisionEvent(PlayParticlesOnCollision.CollisionEvent.Exit, coll);
		}

		private bool m_enabled = true;

		private float m_lastPlayTime;

		[FormerlySerializedAs("m_ActionList")]
		[SerializeField]
		private List<Action> m_actionList = new List<Action>();

		[FormerlySerializedAs("m_ParticlesPrefab")]
		[SerializeField]
		private GameObject m_particlesPrefab;

		[FormerlySerializedAs("m_AudioOneShotEffect")]
		[SerializeField]
		private AudioSource m_audioOneShotEffect;

		[FormerlySerializedAs("m_CollisionLayerMask")]
		[SerializeField]
		private LayerMask m_collisionLayerMask;

		[FormerlySerializedAs("m_Timeout")]
		[SerializeField]
		private float m_timeout;

		[FormerlySerializedAs("m_PlayOnEachContact")]
		[SerializeField]
		private bool m_playOnEachContact;

		[FormerlySerializedAs("m_CollisionEvent")]
		[SerializeField]
		private CollisionEvent m_collisionEvent;

		[FormerlySerializedAs("m_MinRelativeSpeed")]
		[SerializeField]
		private float m_minRelativeSpeed;

		[FormerlySerializedAs("m_ZOffset")]
		[SerializeField]
		private float m_particleZOffset;

		public enum CollisionEvent
		{
			Enter,
			Stay,
			Exit
		}

		public enum Action
		{
			PlayByEffectManager,
			ShowEffectByEffectManager,
			PlayParticleSystem,
			Instantinate,
			SpawnAudioOneShotEffect
		}
	}
}
