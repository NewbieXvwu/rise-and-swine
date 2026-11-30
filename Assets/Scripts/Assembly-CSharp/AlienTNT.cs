using System;
using System.Collections;
using UnityEngine;

public class AlienTNT : TNT
{
	public override void Explode()
	{
		if (m_triggered)
		{
			return;
		}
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
			if (component && !(component is AlienTNT))
			{
				component.Explode();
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
		PointLightSource pls = GetComponentInChildren<PointLightSource>();
		if (pls)
		{
			MeshRenderer renderer = transform.GetComponentInChildren<MeshRenderer>();
			if (renderer)
			{
				renderer.enabled = false;
			}
			PointLightSource pointLightSource = pls;
			pointLightSource.onLightTurnOff = (Action)Delegate.Combine(pointLightSource.onLightTurnOff, new Action(delegate ()
			{
				Destroy(gameObject);
			}));
			pls.isEnabled = true;
			yield return new WaitForSeconds(pls.turnOnCurve[pls.turnOnCurve.length - 1].time);
			pls.isEnabled = false;
		}
		yield break;
	}
}
