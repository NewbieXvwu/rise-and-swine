using System;
using UnityEngine;

public class FanPropeller : BasePropulsion
{
	public override BasePart.JointConnectionStrength GetJointConnectionStrength()
	{
		if (m_partType == BasePart.PartType.Fan && m_gridRotation == BasePart.GridRotation.Deg_270)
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
			m_powerFactor = Mathf.Pow(m_powerFactor, 0.75f);
		}
		m_maximumSpeed = m_powerFactor * m_defaultSpeed;
		m_maximumForce = m_force * m_powerFactor;
		m_maximumRotationSpeed = 1000f * m_powerFactor;
		if (m_maximumRotationSpeed > 0f)
		{
			m_maximumRotationSpeed += 700f;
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
		if (!contraption || !contraption.IsRunning)
		{
			return;
		}
		if (m_enabled)
		{
			m_rotationSpeed = m_maximumRotationSpeed;
		}
		else if (m_rotationSpeed < 450f)
		{
			m_rotationSpeed *= 0.9f;
		}
		else
		{
			m_rotationSpeed *= 0.98f;
		}
		m_angle += m_rotationSpeed * Time.deltaTime;
		if (m_angle > 180f)
		{
			m_angle -= 360f;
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
			CachedRigidbody.angularDamping = 1000f;
		}
		Vector3 forceDirectionVector = BasePart.GetDirectionVector(m_forceDirection);
		Vector3 thrustDirection = transform.TransformDirection(forceDirectionVector);
		Vector3 forcePosition = transform.position + thrustDirection * 0.5f;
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
			float speedOffset = Mathf.Clamp(forwardSpeed, -2f, 2f);
			Vector3 groundCheckPosition = transform.position;
			groundCheckPosition.z = 0f;
			RaycastHit raycastHit;
			if (GamePhysics.Raycast(groundCheckPosition, -forceVector, out raycastHit, 1f) && m_enabled)
			{
				proximityBoost = 1f + (2f + speedOffset) * Mathf.Pow(1f - raycastHit.distance, 1.5f);
			}
		}
		if (m_partType == BasePart.PartType.Rotor && m_enabled)
		{
			Vector3 velocity = CachedRigidbody.linearVelocity;
			if (velocity.magnitude > m_maximumSpeed && Vector3.Dot(forceVector, velocity) > 0f)
			{
				float excessSpeed = velocity.magnitude - m_maximumSpeed;
				CachedRigidbody.AddForceAtPosition(-4f * excessSpeed * excessSpeed * velocity.normalized, forcePosition, ForceMode.Force);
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
			m_rotationSpeed = 800f;
			m_angle = 292.3f;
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
		BasePart.PartType fanType = m_partType;
		if (fanType != BasePart.PartType.Fan)
		{
			if (fanType != BasePart.PartType.Rotor)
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
