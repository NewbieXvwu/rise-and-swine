using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class Rocket : BasePropulsion, ICreationOrdered
	{
		// Taken at component construction so LightManager can reproduce Unity
		// 2017.4's newest-first FindObjectsOfType order for Rocket owners.
		[NonSerialized]
		private CreationKey m_creationKey = CreationKey.Take();

		CreationKey ICreationOrdered.CreationKey => m_creationKey;

		void ICreationOrdered.SetLoaderRecord(int record)
		{
			m_creationKey = m_creationKey.WithRecord(record);
		}

		public override bool IsEnabled()
		{
			float elapsed = Time.time - m_timeBoostStarted;
			return elapsed < m_ignitionTime + m_boostDuration + m_boostEndDuration;
		}

		public override BasePart.Direction EffectDirection()
		{
			return BasePart.Rotate(BasePart.Direction.Right, m_gridRotation);
		}

		public override void Awake()
		{
			base.Awake();
			m_leftAttachment = base.transform.Find("LeftAttachment").gameObject;
			m_rightAttachment = base.transform.Find("RightAttachment").gameObject;
			m_topAttachment = base.transform.Find("TopAttachment").gameObject;
			m_bottomAttachment = base.transform.Find("BottomAttachment").gameObject;
			m_leftAttachment.SetActive(false);
			m_rightAttachment.SetActive(false);
			m_topAttachment.SetActive(false);
			m_bottomAttachment.SetActive(false);
			Transform bottle = base.transform.Find("BottleVisualization");
			if (bottle)
			{
				m_visualization = bottle.gameObject;
			}
			m_initialScale = base.transform.localScale;
			const float unstartedBoostTime = -1000f;
			m_timeBoostStarted = unstartedBoostTime;
			m_boostUsed = false;
			m_currentAlpha = 1f;
			m_bottleContentFadeOutAlpha = 1f;
			m_enabled = false;
			if (m_content2)
			{
				m_content2.material.color = new Color(0f, 0f, 0f, 0f);
			}
		}

		private void OnDestroy()
		{
			if (m_loopAudioObject)
			{
				Singleton<AudioManager>.Instance.StopLoopingEffect(m_loopAudioObject.GetComponent<AudioSource>());
				Destroy(m_loopAudioObject);
			}
		}

		public override void ChangeVisualConnections()
		{
			bool canConnectUp = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Up, m_gridRotation));
			bool canConnectDown = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Down, m_gridRotation));
			bool canConnectLeft = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Left, m_gridRotation));
			bool canConnectRight = contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Right, m_gridRotation));
			m_leftAttachment.SetActive(canConnectLeft);
			m_rightAttachment.SetActive(canConnectRight);
			m_topAttachment.SetActive(canConnectUp);
			m_bottomAttachment.SetActive(canConnectDown || (!canConnectUp && !canConnectLeft && !canConnectRight));
			m_leftAttachment.GetComponent<BoxCollider>().isTrigger = !m_leftAttachment.activeInHierarchy;
			m_rightAttachment.GetComponent<BoxCollider>().isTrigger = !m_rightAttachment.activeInHierarchy;
			m_topAttachment.GetComponent<BoxCollider>().isTrigger = !m_topAttachment.activeInHierarchy;
			m_bottomAttachment.GetComponent<BoxCollider>().isTrigger = !m_bottomAttachment.activeInHierarchy;
		}

		public override BasePart.GridRotation AutoAlignRotation(BasePart.JointConnectionDirection target)
		{
			switch (target)
			{
				case BasePart.JointConnectionDirection.Right:
					return BasePart.GridRotation.Deg_90;
				case BasePart.JointConnectionDirection.Up:
					return BasePart.GridRotation.Deg_0;
				case BasePart.JointConnectionDirection.Left:
					return BasePart.GridRotation.Deg_90;
				case BasePart.JointConnectionDirection.Down:
					return BasePart.GridRotation.Deg_0;
				default:
					return BasePart.GridRotation.Deg_0;
			}
		}

		public override void Initialize()
		{
			contraption.ChangeOneShotPartAmount(m_partType, EffectDirection(), 1);
		}

		public void Update()
		{
			float elapsed = Time.time - m_timeBoostStarted;
			if (m_boostUsed && m_content && m_currentAlpha > 0f)
			{
				m_currentAlpha -= Time.deltaTime;
				if (m_currentAlpha < 0f)
				{
					m_currentAlpha = 0f;
				}
				m_content.material.color = new Color(m_currentAlpha, m_currentAlpha, m_currentAlpha, m_currentAlpha);
				if (m_content2)
				{
					m_content2.material.color = new Color(1f - m_currentAlpha, 1f - m_currentAlpha, 1f - m_currentAlpha, 1f - m_currentAlpha);
				}
			}
			if (elapsed < m_ignitionTime)
			{
				return;
			}
			if (m_boostUsed && m_content2 && m_bottleContentFadeOutAlpha > 0f)
			{
				m_bottleContentFadeOutAlpha -= Time.deltaTime;
				if (m_bottleContentFadeOutAlpha < 0f)
				{
					m_bottleContentFadeOutAlpha = 0f;
				}
				Color fadeColor = new Color(m_bottleContentFadeOutAlpha, m_bottleContentFadeOutAlpha, m_bottleContentFadeOutAlpha, m_bottleContentFadeOutAlpha);
				m_content2.material.color = fadeColor;
			}
		}

		public void FixedUpdate()
		{
			if (!m_enabled)
			{
				return;
			}
			float elapsed = Time.time - m_timeBoostStarted;
			if (elapsed < m_ignitionTime)
			{
				if (m_visualization)
				{
					const float ignitionShakeRadius = 0.1f;
					m_visualization.transform.localPosition = UnityEngine.Random.insideUnitCircle * ignitionShakeRadius;
				}
				return;
			}
			float forceScale = 1f;
			if (elapsed > m_ignitionTime)
			{
				if (m_boostUsed)
				{
					if (m_particlesIgnitionInstance && m_particlesIgnitionInstance.isPlaying)
					{
						m_particlesIgnitionInstance.Stop();
					}
					if (m_visualization)
					{
						Transform cork = m_visualization.transform.Find("Cork");
						if (cork)
						{
							cork.parent = base.transform.parent;
							const float corkEjectionSpeed = 20f;
							const float corkSpinSpeed = 200f;
							const float corkLifetime = 0.75f;
							cork.GetComponent<Cork>().Fly(-corkEjectionSpeed * base.transform.right, corkSpinSpeed, corkLifetime);
						}
					}
				}
				if (elapsed < m_ignitionTime + m_boostDuration + m_boostEndDuration)
				{
					if (!m_particlesFiringInstance.isPlaying)
					{
						m_particlesFiringInstance.Play();
					}
				}
				else if (m_particlesFiringInstance)
				{
					m_particlesFiringInstance.Stop();
				}
			}
			if (elapsed > m_ignitionTime + m_boostDuration + m_boostEndDuration)
			{
				if (m_explodes)
				{
					Explode();
				}
				Destroy(m_particlesIgnitionInstance.gameObject);
				Destroy(m_particlesFiringInstance.gameObject);
				m_enabled = false;
			}
			if (elapsed > m_ignitionTime + m_boostDuration)
			{
				forceScale = 1f - (elapsed - m_boostDuration - m_ignitionTime) / m_boostEndDuration;
			}
			float force = forceScale * m_boostForce;
			Vector3 zeroOffset = Vector3.zero;
			Vector3 forcePosition = transform.position + zeroOffset * 0.5f;
			Vector3 forceDirection = transform.TransformDirection(m_direction);
			force = LimitForceForSpeed(force, forceDirection);
			CachedRigidbody.AddForceAtPosition(force * forceDirection, forcePosition, ForceMode.Force);
		}

		private float LimitForceForSpeed(float forceMagnitude, Vector3 forceDir)
		{
			Vector3 velocity = CachedRigidbody.linearVelocity;
			float forwardSpeed = Vector3.Dot(velocity.normalized, forceDir);
			if (forwardSpeed > 0f)
			{
				Vector3 forwardVelocity = velocity * forwardSpeed;
				if (forwardVelocity.magnitude > m_maximumSpeed)
				{
					return forceMagnitude / (1f + forwardVelocity.magnitude - m_maximumSpeed);
				}
			}
			return forceMagnitude;
		}

		protected override void OnTouch()
		{
			if (m_boostUsed)
			{
				return;
			}
			m_enabled = !m_enabled;
			m_particlesIgnitionInstance.Play();
			m_timeBoostStarted = Time.time;
			m_boostUsed = true;
			contraption.ChangeOneShotPartAmount(m_partType, EffectDirection(), -1);
			if (m_loopAudio != null)
			{
				float audioLength;
				if (m_shakeAudio != null)
				{
					audioLength = m_shakeAudio.clip.length;
					Singleton<AudioManager>.Instance.SpawnOneShotEffect(m_shakeAudio, transform);
				}
				else
				{
					audioLength = m_launchAudio.clip.length;
				}
				StartCoroutine(CoroutineRunner.DelayActionSequence(delegate
				{
					m_loopAudioObject = Singleton<AudioManager>.Instance.SpawnLoopingEffect(m_loopAudio, transform);
					AudioSource loopSource = m_loopAudioObject.GetComponent<AudioSource>();
					float initialVolume = loopSource.volume;
					if (m_loopAudioTimeLimit > 0f)
					{
						StartCoroutine(CoroutineRunner.DeltaAction(m_loopAudioTimeLimit, false, delegate (float t)
						{
							loopSource.volume = initialVolume * t;
						}));
					}
				}, audioLength, false));
			}
			else
			{
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(m_launchAudio, transform);
			}
			StartCoroutine(ShineRocketLight());
		}

		private IEnumerator ShineRocketLight()
		{
			m_rocketLight = GetComponentInChildren<PointLightSource>();
			if (m_rocketLight)
			{
				yield return new WaitForSeconds(m_ignitionTime);
				m_rocketLight.IsEnabled = true;
				yield return new WaitForSeconds(m_boostDuration + m_boostEndDuration);
				m_rocketLight.IsEnabled = false;
			}
			yield break;
		}

		public void Explode()
		{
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
				if (tnt)
				{
					tnt.Explode();
				}
			}
			const float explosionSmokeDepthOffset = 12f;
			WPFMonoBehaviour.effectManager.CreateParticles(m_smokeCloud, transform.position - Vector3.forward * explosionSmokeDepthOffset, true);
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.tntExplosion, transform.position);
			CachedRenderer.enabled = false;
			StartCoroutine(ShineExplosionLight());
		}

		private GameObject FindParentWithRigidbody(GameObject obj)
		{
			if (obj.GetComponent<Rigidbody>())
			{
				return obj;
			}
			if (obj.transform.parent)
			{
				return FindParentWithRigidbody(obj.transform.parent.gameObject);
			}
			return null;
		}

		private int CountChildColliders(GameObject obj, int count)
		{
			if (obj.GetComponent<Collider>())
			{
				count++;
			}
			for (int childIndex = 0; childIndex < obj.transform.childCount; childIndex++)
			{
				count = CountChildColliders(obj.transform.GetChild(childIndex).gameObject, count);
			}
			return count;
		}

		private void AddExplosionForce(GameObject target, float forceFactor)
		{
			Vector3 offset = target.transform.position - transform.position;
			float distance = Mathf.Max(offset.magnitude, 1f);
			const float impulseFalloffExponent = 1.5f;
			float impulse = forceFactor * m_explosionImpulse / FloatMath.Pow(distance, impulseFalloffExponent);
			Rigidbody targetBody = target.GetComponent<Rigidbody>();
			const float veryLightBodyMass = 0.1f;
			const float fullImpulseMass = 0.4f;
			// The lightest bodies get an extra reduction compared with the normal mass scaling.
			if (targetBody.mass < veryLightBodyMass)
			{
				impulse *= targetBody.mass;
			}
			else if (targetBody.mass < fullImpulseMass)
			{
				impulse *= targetBody.mass / fullImpulseMass;
			}
			targetBody.AddForce(impulse * offset.normalized, ForceMode.Impulse);
		}

		private IEnumerator ShineExplosionLight()
		{
			PointLightSource light = GetComponentInChildren<PointLightSource>();
			if (light)
			{
				light.size = 4f;
				if (CachedRenderer)
				{
					CachedRenderer.enabled = false;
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
			else
			{
				Destroy(gameObject);
			}
			yield break;
		}

		public Vector3 m_direction = Vector3.up;

		public bool m_enabled;

		public bool m_explodes;

		public float m_boostForce = 10f;

		public float m_ignitionTime = 1f;

		public float m_boostDuration = 2f;

		public float m_boostEndDuration = 0.5f;

		public float m_maximumSpeed;

		public float m_explosionImpulse;

		public float m_explosionRadius;

		public float m_loopAudioTimeLimit;

		public Transform m_particlesIgnition;

		public Transform m_particlesFiring;

		public Transform m_particlesSmoke;

		public AudioSource m_loopAudio;

		public AudioSource m_launchAudio;

		public AudioSource m_shakeAudio;

		public GameObject m_smokeCloud;

		protected bool m_boostUsed;

		protected Vector3 m_initialScale;

		protected float m_timeBoostStarted;

		protected float m_currentScale;

		protected bool m_firedRocket;

		public ParticleSystem m_particlesIgnitionInstance;

		public ParticleSystem m_particlesFiringInstance;

		private GameObject m_leftAttachment;

		private GameObject m_rightAttachment;

		private GameObject m_topAttachment;

		private GameObject m_bottomAttachment;

		private GameObject m_visualization;

		private GameObject m_loopAudioObject;

		public Renderer m_content;

		public Renderer m_content2;

		private float m_currentAlpha;

		private float m_bottleContentFadeOutAlpha;

		private PointLightSource m_rocketLight;
	}
}
