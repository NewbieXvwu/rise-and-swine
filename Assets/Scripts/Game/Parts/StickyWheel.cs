using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class StickyWheel : BasePart
	{
		public bool HasContact
		{
			get
			{
				return m_hasContact;
			}
		}

		public override bool CanBeEnabled()
		{
			return m_maximumSpeed > 0f;
		}

		public override bool HasOnOffToggle()
		{
			return true;
		}

		public override bool IsEnabled()
		{
			return m_enabled;
		}

		private void Start()
		{
			m_wheelPivot = transform.Find("WheelPivot");
			m_fakeWheelPivot = transform.Find("FakeWheelPivot");
			m_radius = GetComponent<SphereCollider>().radius;
			const float radiansPerRevolution = 6.28318548f;
			m_circumference = radiansPerRevolution * m_radius;
			if (transform.Find("SupportCollider"))
			{
				m_supportCollider = transform.Find("SupportCollider").GetComponent<Collider>();
			}
			else
			{
				Debug.LogError("StickyWheel: no SupportCollider child", this);
			}
			m_nonCollidingLayerMask = 1 << LayerMask.NameToLayer("NonCollidingPart");
			m_nonCollidingLayerMask |= 1 << LayerMask.NameToLayer("Light");
			m_nonCollidingLayerMask |= 1 << LayerMask.NameToLayer("IcePart");
			BasePart.m_groundLayer = LayerMask.NameToLayer("Ground");
			m_contraptionLayer = LayerMask.NameToLayer("Contraption");
			UpdateConnectionState();
		}

		private void UpdateConnectionState()
		{
			List<BasePart> allParts = contraption.Parts;
			m_connected = false;
			for (int partIndex = 0; partIndex < allParts.Count; partIndex++)
			{
				BasePart part = allParts[partIndex];
				if (!Equals(part) && contraption.IsConnectedTo(this, part))
				{
					m_connected = true;
					return;
				}
			}
		}

		private void SpawnSound()
		{
			m_loopingWheelSound = Singleton<AudioManager>.Instance.SpawnCombinedLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.stickyWheelLoop, transform).GetComponent<AudioSource>();
			m_loopingWheelSound.volume = 0f;
		}

		public override void InitializeEngine()
		{
			float enginePowerFactor = contraption.GetEnginePowerFactor(this);
			m_maximumForce = m_force * enginePowerFactor;
			m_maximumSpeed = 15f * enginePowerFactor;
		}

		private void ReinitializeEngine()
		{
			float enginePowerFactor = contraption.GetEnginePowerFactor(this);
			m_maximumForce = m_force * enginePowerFactor;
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
				m_wheelPivot.transform.localRotation = Quaternion.AngleAxis(-eulerZ + m_angle, Vector3.forward);
			}
			if (m_fakeWheelPivot)
			{
				const float wobbleCyclesPerRevolution = 2f;
				const float radiansPerDegree = 0.0174532924f;
				const float wobbleAmplitudeDegrees = 8f;
				float fakeWheelAngle = -eulerZ + FloatMath.Sin(wobbleCyclesPerRevolution * m_angle * radiansPerDegree) * wobbleAmplitudeDegrees;
				m_fakeWheelPivot.transform.localRotation = Quaternion.AngleAxis(fakeWheelAngle, Vector3.forward);
			}
			if (m_connected)
			{
				UpdateConnectionState();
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
				float maxPitch = 1f;
				float minPitch = 0.1f;
				float wheelSpeed = SpeedInDirection(m_lastForceDirection);
				float pitch = (maxPitch - minPitch) / m_maximumSpeed * wheelSpeed;
				pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
				m_loopingWheelSound.pitch = pitch;
				if (m_hasContact)
				{
					m_loopingWheelSound.volume = 0.15f * (Mathf.Abs(m_spinSpeed) / referenceSpeed - 1f);
				}
				else
				{
					m_loopingWheelSound.volume = 0f;
				}
			}
			else if (m_loopingWheelSound)
			{
				m_loopingWheelSound.volume = 0f;
			}
		}

		private bool CanCollide(int otherLayer)
		{
			return (m_nonCollidingLayerMask & 1 << otherLayer) == 0;
		}

		private void FixedUpdate()
		{
			if (!contraption || !contraption.IsRunning)
			{
				return;
			}
			ReinitializeEngine();
			if (m_enabled)
			{
				m_thrustTimer += Time.deltaTime * 1f;
				m_thrustTimer = Mathf.Min(m_thrustTimer, 1f);
				const float thrustRampExponent = 0.4f;
				m_thrust = FloatMath.Pow(m_thrustTimer, thrustRampExponent);
				if (contraption.ConnectedToGearbox(this) && contraption.GetGearbox(this).IsEnabled())
				{
					m_thrust = -m_thrust;
				}
			}
			else
			{
				m_thrustTimer = 0f;
				m_thrust = 0f;
			}
			m_lastPosition = m_wheelPivot.transform.position;
			RaycastHit raycastHit;
			const float contactProbeMargin = 0.1f;
			hasHit = GamePhysics.Raycast(m_lastPosition, m_lastContactDirection, out raycastHit, m_radius + contactProbeMargin, ~m_nonCollidingLayerMask);
			if (hasHit && raycastHit.collider != m_supportCollider && CanCollide(raycastHit.collider.gameObject.layer))
			{
				int hitLayer = raycastHit.collider.gameObject.layer;
				Vector3 forceDirection = Vector3.Cross(raycastHit.normal, Vector3.forward);
				float wheelSpeed = SpeedInDirection(forceDirection);
				m_lastForceDirection = forceDirection;
				m_spinSpeed = 0f;
				m_hasContact = true;
				m_contactRigidbody = ((hitLayer != BasePart.m_groundLayer) ? raycastHit.collider.gameObject.GetComponent<Rigidbody>() : null);
				if (m_enabled && m_maximumSpeed > 0f && wheelSpeed < m_maximumSpeed && wheelSpeed > -m_maximumSpeed)
				{
					float forceFactor = 1f - Mathf.Abs(wheelSpeed) / m_maximumSpeed;
					// IL2CPP compiled Mathf.Pow(x, 0.5f) as a square root (clang turns
					// powf(x, 0.5f) into sqrtf), which every backend gets from Mathf.Sqrt.
					forceFactor = Mathf.Sqrt(forceFactor);
					float force = m_thrust * m_maximumForce * forceFactor;
					CachedRigidbody.AddForceAtPosition(forceDirection * force, raycastHit.point, ForceMode.Force);
					if (!m_contactRigidbody && hitLayer != BasePart.m_groundLayer && raycastHit.collider.transform.parent != null)
					{
						m_contactRigidbody = raycastHit.collider.transform.parent.GetComponent<Rigidbody>();
					}
					if (m_contactRigidbody != null && !m_contactRigidbody.isKinematic)
					{
						m_contactRigidbody.AddForceAtPosition(-forceDirection * force, raycastHit.point, ForceMode.Force);
					}
				}
				forceDirection = Vector3.Cross(raycastHit.normal, Vector3.forward * -1f);
				CachedRigidbody.AddForceAtPosition(forceDirection * m_drag * wheelSpeed, (m_lastPosition + raycastHit.point) * 0.5f, ForceMode.Force);
				m_grounded = true;
			}
			else
			{
				m_hasContact = false;
				m_contactRigidbody = null;
				if (m_enabled)
				{
					m_spinSpeed = m_maximumSpeed;
					if (contraption.ConnectedToGearbox(this) && contraption.GetGearbox(this).IsEnabled())
					{
						m_spinSpeed = -m_maximumSpeed;
					}
				}
				else
				{
					const float airborneSpinRetention = 0.98f;
					m_spinSpeed *= airborneSpinRetention;
				}
			}
			if (hasHit && raycastHit.collider != m_supportCollider && raycastHit.collider.gameObject.layer != m_contraptionLayer && CanCollide(raycastHit.collider.gameObject.layer) && m_connected)
			{
				m_fallOffForce = m_lastContactDirection * m_stickiness;
				if (m_contactRigidbody == null)
				{
					CachedRigidbody.AddForceAtPosition(m_fallOffForce, (m_lastPosition + raycastHit.point) * 0.5f, ForceMode.Force);
				}
			}
			else
			{
				m_fallOffForce = Vector3.zero;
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

		protected override void OnTouch()
		{
			SetEnabled(!m_enabled);
		}

		public override void SetEnabled(bool enabled)
		{
			m_enabled = enabled;
			contraption.UpdateEngineStates(ConnectedComponent);
		}

		public float m_force;

		public bool m_enabled;

		public float m_maximumSpeed;

		public float m_stickiness = 200f;

		private float m_maximumForce;

		private Vector3 m_lastPosition = Vector3.zero;

		private Vector3 m_lastContactDirection = Vector3.zero;

		private float m_radius;

		private float m_circumference;

		private Transform m_wheelPivot;

		private Transform m_fakeWheelPivot;

		private float m_spinSpeed;

		private Vector3 m_lastForceDirection;

		private float m_angle;

		private Collider m_supportCollider;

		private bool m_hasContact = true;

		private float m_thrust;

		private float m_thrustTimer;

		private Rigidbody m_contactRigidbody;

		private AudioSource m_loopingWheelSound;

		private bool m_grounded;

		private Vector3 m_fallOffForce = Vector3.zero;

		private int m_nonCollidingLayerMask;

		private int m_contraptionLayer;

		public float m_drag = 0.1f;

		public bool hasHit;

		private bool m_connected;
	}
}
