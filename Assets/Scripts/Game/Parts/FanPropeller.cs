using System;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>A fan or a rotor that pushes the contraption in its direction.</summary>
	public class FanPropeller : BasePropulsion
	{
		// The blade angle is kept within half a turn either way.
		private const float HalfTurn = 180f;

		private const float FullTurn = 360f;

		public override BasePart.JointConnectionStrength GetJointConnectionStrength()
		{
			if (Id == PartIds.Fan && m_gridRotation == BasePart.GridRotation.Deg_270)
			{
				return BasePart.JointConnectionStrength.High;
			}
			return m_jointConnectionStrength;
		}

		public override bool CanBeEnabled()
		{
			return m_maximumRotationSpeed > 0f;
		}

		public override bool HasOnOffToggle()
		{
			return true;
		}

		public override bool IsEnabled()
		{
			return m_enabled;
		}

		public override BasePart.Direction EffectDirection()
		{
			return BasePart.Rotate(m_forceDirection, m_gridRotation);
		}

		public override void Awake()
		{
			base.Awake();
			m_enabled = false;
		}

		public override void Initialize()
		{
			m_initialFanRotation = m_fanVisualization.transform.localRotation;
			m_enabled = false;
			Vector3 forceDirectionVector = BasePart.GetDirectionVector(m_forceDirection);
			m_originalDirection = transform.TransformDirection(forceDirectionVector);
			m_rotorTargetDirection = m_originalDirection;
			if (m_rotorTargetDirection.y < 0f)
			{
				m_rotorTargetDirection.y = 1f;
			}
		}

		public override void InitializeEngine()
		{
			m_powerFactor = contraption.GetEnginePowerFactor(this);
			if (m_powerFactor > 1f)
			{
				const float surplusPowerExponent = 0.75f;
				m_powerFactor = FloatMath.Pow(m_powerFactor, surplusPowerExponent);
			}
			m_maximumSpeed = m_powerFactor * m_defaultSpeed;
			m_maximumForce = m_force * m_powerFactor;
			const float rotationSpeedPerPower = 1000f;
			m_maximumRotationSpeed = rotationSpeedPerPower * m_powerFactor;
			if (m_maximumRotationSpeed > 0f)
			{
				const float poweredRotationSpeedOffset = 700f;
				m_maximumRotationSpeed += poweredRotationSpeedOffset;
			}
			else
			{
				m_angle = 0f;
				if (m_enabled)
				{
					SetEnabled(false);
				}
			}
		}

		public void FixedUpdate()
		{
			const float fastSpinThreshold = 450f;
			if (!contraption || !contraption.IsRunning)
			{
				return;
			}
			if (m_enabled)
			{
				m_rotationSpeed = m_maximumRotationSpeed;
			}
			else if (m_rotationSpeed < fastSpinThreshold)
			{
				const float slowSpinRetention = 0.9f;
				m_rotationSpeed *= slowSpinRetention;
			}
			else
			{
				const float fastSpinRetention = 0.98f;
				m_rotationSpeed *= fastSpinRetention;
			}
			m_angle += m_rotationSpeed * Time.deltaTime;
			if (m_angle > HalfTurn)
			{
				m_angle -= FullTurn;
			}
			if (!m_enabled)
			{
				if (m_isRotor)
				{
					CachedRigidbody.angularDamping = 1f;
				}
				return;
			}
			if (m_isRotor)
			{
				const float poweredRotorAngularDamping = 1000f;
				CachedRigidbody.angularDamping = poweredRotorAngularDamping;
			}
			Vector3 forceDirectionVector = BasePart.GetDirectionVector(m_forceDirection);
			Vector3 thrustDirection = transform.TransformDirection(forceDirectionVector);
			const float thrustApplicationOffset = 0.5f;
			Vector3 forcePosition = transform.position + thrustDirection * thrustApplicationOffset;
			Vector3 forceVector = thrustDirection;
			if (m_isRotor)
			{
				float alignment = Vector3.Dot(forceVector, m_rotorTargetDirection);
				if (alignment > 0f)
				{
					forceVector = 0.5f * (forceVector + m_rotorTargetDirection);
				}
			}
			float limitedForce = LimitForceForSpeed(m_maximumForce, forceVector);
			float proximityBoost = 1f;
			if (m_forceDirection == BasePart.Direction.Left)
			{
				float forwardSpeed = Vector3.Dot(CachedRigidbody.linearVelocity, -forceVector);
				const float proximityBoostSpeedCap = 2f;
				float speedOffset = Mathf.Clamp(forwardSpeed, -proximityBoostSpeedCap, proximityBoostSpeedCap);
				Vector3 groundCheckPosition = transform.position;
				groundCheckPosition.z = 0f;
				RaycastHit raycastHit;
				const float proximityBoostRange = 1f;
				if (GamePhysics.Raycast(groundCheckPosition, -forceVector, out raycastHit, proximityBoostRange) && m_enabled)
				{
					const float proximityBoostAtRest = 2f;
					const float proximityBoostFalloffExponent = 1.5f;
					proximityBoost = 1f + (proximityBoostAtRest + speedOffset) * FloatMath.Pow(proximityBoostRange - raycastHit.distance, proximityBoostFalloffExponent);
				}
			}
			if (Id == PartIds.Rotor && m_enabled)
			{
				Vector3 velocity = CachedRigidbody.linearVelocity;
				if (velocity.magnitude > m_maximumSpeed && Vector3.Dot(forceVector, velocity) > 0f)
				{
					float excessSpeed = velocity.magnitude - m_maximumSpeed;
					const float rotorOverspeedDrag = 4f;
					CachedRigidbody.AddForceAtPosition(-rotorOverspeedDrag * excessSpeed * excessSpeed * velocity.normalized, forcePosition, ForceMode.Force);
				}
			}
			CachedRigidbody.AddForceAtPosition(limitedForce * proximityBoost * forceVector, forcePosition, ForceMode.Force);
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
			SetEnabled(!m_enabled);
		}

		public override void SetEnabled(bool toggle)
		{
			if (toggle && m_maximumRotationSpeed == 0f)
			{
				return;
			}
			m_enabled = toggle;
			if (!m_enabled)
			{
				const float coastStartSpeed = 800f;
				const float coastStartAngleDegrees = 292.3f;
				m_rotationSpeed = coastStartSpeed;
				m_angle = coastStartAngleDegrees;
				if (smokeCloud)
				{
					smokeCloud.Stop();
				}
			}
			else if (smokeCloud)
			{
				smokeCloud.Play();
			}
			contraption.UpdateEngineStates(ConnectedComponent);
			if (m_enabled)
			{
				PlayPropellerSound();
			}
			else if (m_loopingSound)
			{
				Singleton<AudioManager>.Instance.RemoveCombinedLoopingEffect(m_loopingSoundPrefab, m_loopingSound);
			}
			Billboard billboard = GetComponent<Billboard>();
			if (billboard)
			{
				billboard.enabled = !m_enabled;
			}
		}

		public void PlayPropellerSound()
		{
			AudioManager audioManager = Singleton<AudioManager>.Instance;
			ResourceId fanId = Id;
			if (fanId != PartIds.Fan)
			{
				if (fanId != PartIds.Rotor)
				{
					m_loopingSoundPrefab = ((m_partTier != BasePart.PartTier.Legendary) ? WPFMonoBehaviour.gameData.commonAudioCollection.propeller : WPFMonoBehaviour.gameData.commonAudioCollection.alienFan);
				}
				else
				{
					m_loopingSoundPrefab = ((m_partTier != BasePart.PartTier.Legendary) ? WPFMonoBehaviour.gameData.commonAudioCollection.rotorLoop : WPFMonoBehaviour.gameData.commonAudioCollection.alienRotor);
				}
			}
			else
			{
				m_loopingSoundPrefab = ((m_partTier != BasePart.PartTier.Legendary) ? WPFMonoBehaviour.gameData.commonAudioCollection.fan : WPFMonoBehaviour.gameData.commonAudioCollection.alienFan);
			}
			m_loopingSound = audioManager.SpawnCombinedLoopingEffect(m_loopingSoundPrefab, gameObject.transform);
		}

		protected new void LateUpdate()
		{
			base.LateUpdate();
			Vector3 rotationAxis = (!m_isRotor) ? Vector3.right : Vector3.up;
			m_fanVisualization.transform.localRotation = m_initialFanRotation * Quaternion.AngleAxis(m_angle, rotationAxis);
		}

		public float m_force;

		public BasePart.Direction m_forceDirection;

		public bool m_isRotor;

		public bool m_enabled;

		public float m_defaultSpeed;

		public Transform m_fanVisualization;

		protected Quaternion m_initialFanRotation;

		protected float m_angle;

		private Vector3 m_originalDirection;

		private Vector3 m_rotorTargetDirection;

		private float m_maximumRotationSpeed;

		private float m_rotationSpeed;

		private float m_maximumForce;

		private float m_maximumSpeed;

		private GameObject m_loopingSound;

		private AudioSource m_loopingSoundPrefab;

		private float m_powerFactor;

		public ParticleSystem smokeCloud;
	}
}
