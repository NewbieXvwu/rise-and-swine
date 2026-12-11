using System;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class CartWheel : BasePart
	{
		private void Start()
		{
			const float radiansPerRevolution = 6.28318548f;
			m_wheelPivot = transform.Find("WheelPivot");
			m_fakeWheelPivot = transform.Find("FakeWheelPivot");
			if (m_wheelPivot)
			{
				m_axle = m_wheelPivot;
				m_radius = m_wheelPivot.GetComponent<SphereCollider>().radius;
				m_circumference = radiansPerRevolution * m_radius;
			}
			else
			{
				m_axle = m_fakeWheelPivot;
				m_radius = m_fakeWheelPivot.GetComponent<SphereCollider>().radius;
				m_circumference = radiansPerRevolution * m_radius;
			}
			if (transform.Find("SupportCollider"))
			{
				m_supportCollider = transform.Find("SupportCollider").GetComponent<Collider>();
			}
			else
			{
				Debug.LogError("CartWheel: no SupportCollider child", this);
			}
		}

		private void SpawnSound()
		{
			ResourceId wheelId = Id;
			if (wheelId != PartIds.CartWheel)
			{
				if (wheelId != PartIds.SmallWheel)
				{
					if (wheelId != PartIds.NormalWheel)
					{
						if (wheelId == PartIds.ObsoleteWheel)
						{
							m_loopingWheelSound = Singleton<AudioManager>.Instance.SpawnCombinedLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.woodenWheelLoop, transform).GetComponent<AudioSource>();
						}
					}
					else
					{
						m_loopingWheelSound = Singleton<AudioManager>.Instance.SpawnCombinedLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.normalWheelLoop, transform).GetComponent<AudioSource>();
					}
				}
				else
				{
					m_loopingWheelSound = Singleton<AudioManager>.Instance.SpawnCombinedLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.smallWheelLoop, transform).GetComponent<AudioSource>();
				}
			}
			else
			{
				m_loopingWheelSound = Singleton<AudioManager>.Instance.SpawnCombinedLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.woodenWheelLoop, transform).GetComponent<AudioSource>();
			}
			m_loopingWheelSound.volume = 0f;
		}

		public override void OnCollisionStay(Collision collisionInfo)
		{
			base.OnCollisionStay(collisionInfo);
			for (int contactIndex = 0; contactIndex < collisionInfo.contactCount; contactIndex++)
			{
				ContactPoint contactPoint = collisionInfo.GetContact(contactIndex);
				if (contactPoint.otherCollider != m_supportCollider)
				{
					m_lastContactDirection = (contactPoint.point - m_lastPosition).normalized;
					break;
				}
			}
		}

		private void Update()
		{
			if (!contraption || !contraption.IsRunning)
			{
				return;
			}
			if (m_spinSpeed == 0f)
			{
				m_spinSpeed = SpeedInDirection(m_lastForceDirection);
			}
			float eulerZ = transform.rotation.eulerAngles.z;
			m_angle += -360f * m_spinSpeed / m_circumference * Time.deltaTime;
			if (m_wheelPivot)
			{
				m_wheelPivot.localRotation = Quaternion.AngleAxis(-eulerZ + m_angle, Vector3.forward);
			}
			if (m_fakeWheelPivot)
			{
				const float wobbleCyclesPerRevolution = 2f;
				const float radiansPerDegree = 0.0174532924f;
				const float wobbleAmplitudeDegrees = 8f;
				float fakeWheelAngle = -eulerZ + FloatMath.Sin(wobbleCyclesPerRevolution * m_angle * radiansPerDegree) * wobbleAmplitudeDegrees;
				m_fakeWheelPivot.localRotation = Quaternion.AngleAxis(fakeWheelAngle, Vector3.forward);
			}
			UpdateSoundEffect();
		}

		protected override void UpdateSoundEffect()
		{
			float referenceSpeed = 1f;
			if (Mathf.Abs(m_spinSpeed) > referenceSpeed && m_grounded)
			{
				if (!m_loopingWheelSound)
				{
					SpawnSound();
				}
				m_loopingWheelSound.volume = 0.2f * (Mathf.Abs(m_spinSpeed) / referenceSpeed - 1f);
			}
			else if (m_loopingWheelSound)
			{
				m_loopingWheelSound.volume = 0f;
			}
		}

		private void FixedUpdate()
		{
			if (!contraption || !contraption.IsRunning)
			{
				return;
			}
			m_lastPosition = m_axle.position;
			RaycastHit raycastHit;
			const float contactProbeMargin = 0.1f;
			if (GamePhysics.Raycast(m_axle.position, m_lastContactDirection, out raycastHit, m_radius + contactProbeMargin) && raycastHit.collider != m_supportCollider)
			{
				m_contactRigidbody = ((raycastHit.collider.gameObject.layer != BasePart.m_groundLayer) ? raycastHit.rigidbody : null);
				Vector3 lastForceDirection = Vector3.Cross(raycastHit.normal, Vector3.forward);
				m_lastForceDirection = lastForceDirection;
				m_spinSpeed = 0f;
				m_grounded = true;
			}
			else
			{
				const float airborneSpinRetention = 0.98f;
				m_spinSpeed *= airborneSpinRetention;
				m_contactRigidbody = null;
				m_grounded = false;
			}
		}

		private float SpeedInDirection(Vector3 direction)
		{
			Vector3 partVelocity = CachedRigidbody.linearVelocity;
			if (m_contactRigidbody)
			{
				partVelocity -= m_contactRigidbody.linearVelocity;
			}
			return Vector3.Dot(partVelocity, direction);
		}

		private Vector3 m_lastPosition = Vector3.zero;

		private Vector3 m_lastContactDirection = Vector3.zero;

		private float m_radius;

		private float m_circumference;

		private Transform m_wheelPivot;

		private Transform m_fakeWheelPivot;

		private Transform m_axle;

		private float m_spinSpeed;

		private Vector3 m_lastForceDirection;

		private float m_angle;

		private AudioSource m_loopingWheelSound;

		private Collider m_supportCollider;

		private Rigidbody m_contactRigidbody;

		private bool m_grounded;
	}
}
