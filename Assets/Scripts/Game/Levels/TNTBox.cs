using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class TNTBox : Goal, ICreationOrdered
	{
		// Taken at component construction so LightManager can reproduce Unity
		// 2017.4's newest-first FindObjectsOfType order for TNTBox owners.
		[NonSerialized]
		private CreationKey m_creationKey = CreationKey.Take();

		CreationKey ICreationOrdered.CreationKey => m_creationKey;

		void ICreationOrdered.SetLoaderRecord(int record)
		{
			m_creationKey = m_creationKey.WithRecord(record);
		}

		private void OnCollisionEnter(Collision c)
		{
			float magnitude = c.relativeVelocity.magnitude;
			if (magnitude > m_triggerSpeed)
			{
				Explode();
			}
		}

		private void Awake()
		{
			m_renderer = GetComponent<Renderer>();
		}

		public void Explode()
		{
			if (!m_triggered)
			{
				m_triggered = true;
				Collider[] array = GamePhysics.OverlapSphere(transform.position, m_explosionRadius);
				foreach (Collider collider in array)
				{
					GameObject gameObject = FindParentWithRigidBody(collider.gameObject);
					if (gameObject != null)
					{
						int num = CountChildColliders(gameObject, 0);
						AddExplosionForce(gameObject, 1f / (float)num);
					}
					TNT component = collider.GetComponent<TNT>();
					if (component)
					{
						component.Explode();
					}
				}
				WPFMonoBehaviour.effectManager.CreateParticles(m_smokeCloud, transform.position - Vector3.forward * 12f, true);
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.tntExplosion, transform.position);
				StartCoroutine(ShineLight());
			}
		}

		private int CountChildColliders(GameObject obj, int count)
		{
			if (obj.GetComponent<Collider>())
			{
				count++;
			}
			for (int i = 0; i < obj.transform.childCount; i++)
			{
				count = CountChildColliders(obj.transform.GetChild(i).gameObject, count);
			}
			return count;
		}

		private GameObject FindParentWithRigidBody(GameObject obj)
		{
			if (obj.GetComponent<Rigidbody>())
			{
				return obj;
			}
			if (obj.transform.parent)
			{
				return FindParentWithRigidBody(obj.transform.parent.gameObject);
			}
			return null;
		}

		private void AddExplosionForce(GameObject target, float forceFactor)
		{
			Vector3 vector = target.transform.position - transform.position;
			float f = Mathf.Max(vector.magnitude, 1f);
			float num = forceFactor * m_explosionImpulse / FloatMath.Pow(f, 1.5f);
			Rigidbody component = target.GetComponent<Rigidbody>();
			if (component.mass < 0.1f)
			{
				num *= component.mass;
			}
			else if (component.mass < 0.4f)
			{
				num *= component.mass / 0.4f;
			}
			component.AddForce(num * vector.normalized, ForceMode.Impulse);
		}

		private IEnumerator ShineLight()
		{
			PointLightSource pls = GetComponentInChildren<PointLightSource>();
			if (pls)
			{
				if (m_renderer != null)
				{
					m_renderer.enabled = false;
				}
				PointLightSource pointLightSource = pls;
				pointLightSource.onLightTurnOff += new Action(delegate ()
				{
					gameObject.SetActive(false);
				});
				pls.IsEnabled = true;
				yield return new WaitForSeconds(pls.m_turnOnCurve[pls.m_turnOnCurve.length - 1].time);
				pls.IsEnabled = false;
			}
			else
			{
				gameObject.SetActive(false);
			}
			yield break;
		}

		protected override void OnGoalEnter(BasePart part)
		{
		}

		protected override void OnReset()
		{
			m_triggered = false;
			if (m_renderer != null)
			{
				m_renderer.enabled = true;
			}
			gameObject.SetActive(true);
		}

		public float m_explosionImpulse;

		public float m_explosionRadius;

		public float m_triggerSpeed;

		public GameObject m_smokeCloud;

		public GameObject m_explosionSpark;

		protected bool m_triggered;

		private Renderer m_renderer;
	}
}
