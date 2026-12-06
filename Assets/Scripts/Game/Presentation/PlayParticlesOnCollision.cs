using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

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
				m_LastPlayTime = 0f;
				m_enabled = value;
			}
		}

		private bool HandleContactPoint(ContactPoint cp, Collision coll)
		{
			bool result = false;
			if ((m_CollisionLayerMask.value & 1 << cp.otherCollider.gameObject.layer) != 0)
			{
				if (Time.time - m_LastPlayTime >= m_Timeout && coll.relativeVelocity.magnitude > m_MinRelativeSpeed)
				{
					Vector3 point = cp.point;
					point.z += m_ZOffset;
					using (List<Action>.Enumerator enumerator = m_ActionList.GetEnumerator())
					{
						while (enumerator.MoveNext())
						{
							switch (enumerator.Current)
							{
								case PlayParticlesOnCollision.Action.PlayByEffectManager:
									WPFMonoBehaviour.effectManager.CreateParticles(m_ParticlesPrefab, point, false);
									break;
								case PlayParticlesOnCollision.Action.ShowEffectByEffectManager:
									WPFMonoBehaviour.effectManager.ShowBreakEffect(m_ParticlesPrefab, point, Quaternion.identity);
									break;
								case PlayParticlesOnCollision.Action.PlayParticleSystem:
									m_ParticlesPrefab.GetComponent<ParticleSystem>().Play();
									break;
								case PlayParticlesOnCollision.Action.Instantinate:
									Instantiate<GameObject>(m_ParticlesPrefab, point, Quaternion.identity);
									break;
								case PlayParticlesOnCollision.Action.SpawnAudioOneShotEffect:
									if (m_AudioOneShotEffect)
									{
										Singleton<AudioManager>.Instance.SpawnOneShotEffect(m_AudioOneShotEffect, point);
									}
									break;
							}
						}
					}
					m_LastPlayTime = Time.time;
				}
				result = !m_PlayOnEachContact;
			}
			return result;
		}

		private void HandleCollisionEvent(CollisionEvent collEvent, Collision coll)
		{
			if (m_enabled && m_CollisionEvent == collEvent)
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

		private float m_LastPlayTime;

		public List<Action> m_ActionList = new List<Action>();

		public GameObject m_ParticlesPrefab;

		public AudioSource m_AudioOneShotEffect;

		public LayerMask m_CollisionLayerMask;

		public float m_Timeout;

		public bool m_PlayOnEachContact;

		public CollisionEvent m_CollisionEvent;

		public float m_MinRelativeSpeed;

		public float m_ZOffset;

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
