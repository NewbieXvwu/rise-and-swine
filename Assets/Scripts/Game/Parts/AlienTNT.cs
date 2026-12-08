using System;
using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class AlienTNT : TNT
	{
		public override void Explode()
		{
			if (m_triggered)
			{
				return;
			}
			m_triggered = true;
			Collider[] overlaps = GamePhysics.OverlapSphere(transform.position, m_explosionRadius);
			foreach (Collider hitCollider in overlaps)
			{
				GameObject hitObject = FindParentWithRigidbody(hitCollider.gameObject);
				if (hitObject != null)
				{
					int childColliderCount = CountChildColliders(hitObject, 0);
					AddExplosionForce(hitObject, 1f / (float)childColliderCount);
				}
				TNT tnt = hitCollider.GetComponent<TNT>();
				if (tnt && !(tnt is AlienTNT))
				{
					tnt.Explode();
				}
			}
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.tntExplosion, transform.position);
			WPFMonoBehaviour.effectManager.CreateParticles(smokeCloud, transform.position - Vector3.forward * 5f, true);
			if (extraEffect)
			{
				WPFMonoBehaviour.effectManager.CreateParticles(extraEffect, transform.position - Vector3.forward * 4f, true);
			}
			StartCoroutine(ShineLight());
		}

		public override void OnCollisionEnter(Collision c)
		{
		}

		protected new virtual void LateUpdate()
		{
			m_triggered = false;
		}

		protected override IEnumerator ShineLight()
		{
			PointLightSource light = GetComponentInChildren<PointLightSource>();
			if (light)
			{
				MeshRenderer meshRenderer = transform.GetComponentInChildren<MeshRenderer>();
				if (meshRenderer)
				{
					meshRenderer.enabled = false;
				}
				PointLightSource lightSource = light;
				lightSource.onLightTurnOff += new Action(delegate ()
				{
					Destroy(gameObject);
				});
				light.IsEnabled = true;
				yield return new WaitForSeconds(light.m_turnOnCurve[light.m_turnOnCurve.length - 1].time);
				light.IsEnabled = false;
			}
			yield break;
		}
	}
}
