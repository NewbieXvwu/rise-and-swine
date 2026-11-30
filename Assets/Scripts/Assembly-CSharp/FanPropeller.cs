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
		m_origRot = m_fanVisualization.transform.localRotation;
		m_enabled = false;
		Vector3 directionVector = BasePart.GetDirectionVector(m_forceDirection);
		m_originalDirection = base.transform.TransformDirection(directionVector);
		m_rotorTargetDirection = m_originalDirection;
		if (m_rotorTargetDirection.y < 0f)
		{
			m_rotorTargetDirection.y = 1f;
		}
	}

	public override void InitializeEngine()
	{
		powerFactor = base.contraption.GetEnginePowerFactor(this);
		if (powerFactor > 1f)
		{
			powerFactor = Mathf.Pow(powerFactor, 0.75f);
		}
		m_maximumSpeed = powerFactor * m_defaultSpeed;
		m_maximumForce = m_force * powerFactor;
		m_maximumRotationSpeed = 1000f * powerFactor;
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
		if (!base.contraption || !base.contraption.IsRunning)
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
				base.rigidbody.angularDamping = 1f;
			}
			return;
		}
		if (m_isRotor)
		{
			base.rigidbody.angularDamping = 1000f;
		}
		Vector3 directionVector = BasePart.GetDirectionVector(m_forceDirection);
		Vector3 vector = base.transform.TransformDirection(directionVector);
		Vector3 position = base.transform.position + vector * 0.5f;
		Vector3 vector2 = vector;
		if (m_isRotor)
		{
			float num = Vector3.Dot(vector2, m_rotorTargetDirection);
			if (num > 0f)
			{
				vector2 = 0.5f * (vector2 + m_rotorTargetDirection);
			}
		}
		float num2 = LimitForceForSpeed(m_maximumForce, vector2);
		float num3 = 1f;
		if (m_forceDirection == BasePart.Direction.Left)
		{
			float value = Vector3.Dot(base.rigidbody.linearVelocity, -vector2);
			float num4 = Mathf.Clamp(value, -2f, 2f);
			Vector3 position2 = base.transform.position;
			position2.z = 0f;
			RaycastHit raycastHit;
			if (GamePhysics.Raycast(position2, -vector2, out raycastHit, 1f) && m_enabled)
			{
				num3 = 1f + (2f + num4) * Mathf.Pow(1f - raycastHit.distance, 1.5f);
			}
		}
		if (m_partType == BasePart.PartType.Rotor && m_enabled)
		{
			Vector3 velocity = base.rigidbody.linearVelocity;
			if (velocity.magnitude > m_maximumSpeed && Vector3.Dot(vector2, velocity) > 0f)
			{
				float num5 = velocity.magnitude - m_maximumSpeed;
				base.rigidbody.AddForceAtPosition(-4f * num5 * num5 * velocity.normalized, position, ForceMode.Force);
			}
		}
		base.rigidbody.AddForceAtPosition(num2 * num3 * vector2, position, ForceMode.Force);
	}

	private float LimitForceForSpeed(float forceMagnitude, Vector3 forceDir)
	{
		Vector3 velocity = base.rigidbody.linearVelocity;
		float num = Vector3.Dot(velocity.normalized, forceDir);
		if (num > 0f)
		{
			Vector3 vector = velocity * num;
			if (vector.magnitude > m_maximumSpeed)
			{
				return forceMagnitude / (1f + vector.magnitude - m_maximumSpeed);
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
		base.contraption.UpdateEngineStates(base.ConnectedComponent);
		if (m_enabled)
		{
			PlayPropellerSound();
		}
		else if (loopingSound)
		{
			Singleton<AudioManager>.Instance.RemoveCombinedLoopingEffect(loopingSoundPrefab, loopingSound);
		}
		Billboard component = base.GetComponent<Billboard>();
		if (component)
		{
			component.enabled = !m_enabled;
		}
	}

	public void PlayPropellerSound()
	{
		AudioManager instance = Singleton<AudioManager>.Instance;
		BasePart.PartType partType = m_partType;
		if (partType != BasePart.PartType.Fan)
		{
			if (partType != BasePart.PartType.Rotor)
			{
				loopingSoundPrefab = ((m_partTier != BasePart.PartTier.Legendary) ? WPFMonoBehaviour.gameData.commonAudioCollection.propeller : WPFMonoBehaviour.gameData.commonAudioCollection.alienFan);
			}
			else
			{
				loopingSoundPrefab = ((m_partTier != BasePart.PartTier.Legendary) ? WPFMonoBehaviour.gameData.commonAudioCollection.rotorLoop : WPFMonoBehaviour.gameData.commonAudioCollection.alienRotor);
			}
		}
		else
		{
			loopingSoundPrefab = ((m_partTier != BasePart.PartTier.Legendary) ? WPFMonoBehaviour.gameData.commonAudioCollection.fan : WPFMonoBehaviour.gameData.commonAudioCollection.alienFan);
		}
		loopingSound = instance.SpawnCombinedLoopingEffect(loopingSoundPrefab, base.gameObject.transform);
	}

	protected new void LateUpdate()
	{
		base.LateUpdate();
		Vector3 axis = (!m_isRotor) ? Vector3.right : Vector3.up;
		m_fanVisualization.transform.localRotation = m_origRot * Quaternion.AngleAxis(m_angle, axis);
	}

	public float m_force;

	public BasePart.Direction m_forceDirection;

	public bool m_isRotor;

	public bool m_enabled;

	public float m_defaultSpeed;

	public Transform m_fanVisualization;

	protected Quaternion m_origRot;

	protected float m_angle;

	private Vector3 m_originalDirection;

	private Vector3 m_rotorTargetDirection;

	private float m_maximumRotationSpeed;

	private float m_rotationSpeed;

	private float m_maximumForce;

	private float m_maximumSpeed;

	private GameObject loopingSound;

	private AudioSource loopingSoundPrefab;

	private float powerFactor;

	private const float LowPowerSoundLimit = 1f;

	public ParticleSystem smokeCloud;
}
