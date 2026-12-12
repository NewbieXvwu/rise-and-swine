using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class MotorWheel : BasePart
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
				Debug.LogError("MotorWheel: no SupportCollider child", this);
			}
		}

		private void SpawnLoopingWheelSound()
		{
			m_loopingWheelSound = Singleton<AudioManager>.Instance.SpawnCombinedLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.motorWheelLoop, transform).GetComponent<AudioSource>();
			m_loopingWheelSound.volume = 0f;
		}

		private void SpawnLoopingWheelOnIceSound()
		{
			m_loopingWheelBrushSound = Singleton<AudioManager>.Instance.SpawnCombinedLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.motorWheelOnIceLoop, transform).GetComponent<AudioSource>();
			m_loopingWheelBrushSound.volume = 0f;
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
			if (m_enabled && m_onIceSurface)
			{
				const float poweredIceSpinSpeed = 15f;
				m_spinSpeed = poweredIceSpinSpeed;
			}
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
				if (m_onIceSurface)
				{
					const float iceFakeWheelAngleMultiplier = 2f;
					fakeWheelAngle *= iceFakeWheelAngleMultiplier;
				}
				m_fakeWheelPivot.transform.localRotation = Quaternion.AngleAxis(fakeWheelAngle, Vector3.forward);
			}
			UpdateSoundEffect();
		}

		protected override void UpdateSoundEffect()
		{
			float referenceSpeed = 1f;
			if (Mathf.Abs(m_spinSpeed) > referenceSpeed && m_grounded)
			{
				if (m_onIceSurface && m_enabled)
				{
					const float iceBrushVolume = 0.4f;
					const float iceBrushVolumeDropPerSpeed = 0.1f;
					const float iceBrushLoopDelay = 1.4f;
					m_iceSurfaceSoundElapsed += Time.deltaTime;
					if (!m_playedIceSurfaceStart)
					{
						m_playedIceSurfaceStart = true;
						m_iceSurfaceSoundElapsed = 0f;
						if (m_loopingWheelBrushSound)
						{
							m_loopingWheelBrushSound.volume = 0f;
						}
						if (m_iceSurfaceStartSound)
						{
							AudioOutput.Stop(m_iceSurfaceStartSound);
							Destroy(m_iceSurfaceStartSound);
						}
						m_iceSurfaceStartSound = Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.motorWheelOnIceStart, transform);
						if (m_iceSurfaceStartSound != null)
						{
							if (!m_lastGearboxState)
							{
								m_iceSurfaceStartSound.volume = iceBrushVolume * (1f - Mathf.Clamp01(CachedRigidbody.linearVelocity.x * iceBrushVolumeDropPerSpeed));
							}
							else
							{
								m_iceSurfaceStartSound.volume = iceBrushVolume * (1f - Mathf.Clamp01(-CachedRigidbody.linearVelocity.x * iceBrushVolumeDropPerSpeed));
							}
							AudioOutput.Play(m_iceSurfaceStartSound);
						}
					}
					if (m_iceSurfaceSoundElapsed > iceBrushLoopDelay)
					{
						if (!m_loopingWheelBrushSound)
						{
							SpawnLoopingWheelOnIceSound();
						}
						if (!m_lastGearboxState)
						{
							m_loopingWheelBrushSound.volume = iceBrushVolume * (1f - Mathf.Clamp01(CachedRigidbody.linearVelocity.x * iceBrushVolumeDropPerSpeed));
						}
						else
						{
							m_loopingWheelBrushSound.volume = iceBrushVolume * (1f - Mathf.Clamp01(-CachedRigidbody.linearVelocity.x * iceBrushVolumeDropPerSpeed));
						}
					}
				}
				else
				{
					if (m_iceSurfaceStartSound)
					{
						AudioOutput.Stop(m_iceSurfaceStartSound);
						Destroy(m_iceSurfaceStartSound);
					}
					if (m_loopingWheelBrushSound)
					{
						m_loopingWheelBrushSound.volume = 0f;
					}
				}
				if (!m_loopingWheelSound)
				{
					SpawnLoopingWheelSound();
				}
				m_loopingWheelSound.volume = 0.15f * (Mathf.Abs(m_spinSpeed) / referenceSpeed - 1f);
			}
			else
			{
				if (m_loopingWheelSound)
				{
					m_loopingWheelSound.volume = 0f;
				}
				if (m_loopingWheelBrushSound)
				{
					m_loopingWheelBrushSound.volume = 0f;
				}
				if (m_iceSurfaceStartSound)
				{
					AudioOutput.Stop(m_iceSurfaceStartSound);
					Destroy(m_iceSurfaceStartSound);
				}
			}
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
				if (contraption.ConnectedToGearbox(this))
				{
					bool gearboxEnabled = contraption.GetGearbox(this).IsEnabled();
					if (gearboxEnabled != m_lastGearboxState)
					{
						OnGearboxStateChanged();
					}
					if (gearboxEnabled)
					{
						m_thrust = -m_thrust;
					}
					m_lastGearboxState = gearboxEnabled;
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
			bool hitGround = GamePhysics.Raycast(m_wheelPivot.transform.position, m_lastContactDirection, out raycastHit, m_radius + contactProbeMargin);
			m_onIceSurface = false;
			if (hitGround && raycastHit.collider != m_supportCollider)
			{
				float wheelSpeed = SpeedInDirection(transform.right);
				Vector3 forceDirection = Vector3.Cross(raycastHit.normal, Vector3.forward);
				m_lastForceDirection = forceDirection;
				m_spinSpeed = 0f;
				m_hasContact = true;
				m_contactRigidbody = raycastHit.collider.gameObject.GetComponent<Rigidbody>();
				if (m_enabled && m_maximumSpeed > 0f && wheelSpeed < m_maximumSpeed && wheelSpeed > -m_maximumSpeed)
				{
					float forceFactor = 1f - Mathf.Abs(wheelSpeed) / m_maximumSpeed;
					// IL2CPP compiled Mathf.Pow(x, 0.5f) as a square root (clang turns
					// powf(x, 0.5f) into sqrtf), which every backend gets from Mathf.Sqrt.
					forceFactor = Mathf.Sqrt(forceFactor);
					float force = m_thrust * m_maximumForce * forceFactor;
					if (m_onIceSurface = raycastHit.transform.CompareTag("IceSurface"))
					{
						const float iceTractionAtRest = 0.25f;
						const float iceTractionSpeedGain = 0.5f;
						force *= iceTractionAtRest + Mathf.Clamp(wheelSpeed, 0f, m_maximumSpeed) / m_maximumSpeed * iceTractionSpeedGain;
					}
					CachedRigidbody.AddForceAtPosition(force * forceDirection, raycastHit.point, ForceMode.Force);
					if (!m_contactRigidbody && raycastHit.collider.transform.parent != null)
					{
						m_contactRigidbody = raycastHit.collider.transform.parent.GetComponent<Rigidbody>();
					}
					if (m_contactRigidbody != null && !m_contactRigidbody.isKinematic)
					{
						m_contactRigidbody.AddForceAtPosition(-force * forceDirection, raycastHit.point, ForceMode.Force);
					}
				}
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
		}

		private float SpeedInDirection(Vector3 direction)
		{
			Vector3 partVelocity = GetComponent<Rigidbody>().linearVelocity;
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
			if (!m_enabled)
			{
				m_playedIceSurfaceStart = false;
			}
			contraption.UpdateEngineStates(ConnectedComponent);
		}

		private void OnGearboxStateChanged()
		{
			m_playedIceSurfaceStart = false;
		}

		public float m_force;

		public bool m_enabled;

		public float m_maximumSpeed;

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

		private AudioSource m_loopingWheelBrushSound;

		private AudioSource m_iceSurfaceStartSound;

		private bool m_grounded;

		private bool m_onIceSurface;

		private bool m_playedIceSurfaceStart;

		private bool m_lastGearboxState;

		private float m_iceSurfaceSoundElapsed;
	}
}
