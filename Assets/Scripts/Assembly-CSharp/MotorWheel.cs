using UnityEngine;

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
		m_wheelPivot = base.transform.Find("WheelPivot");
		m_fakeWheelPivot = base.transform.Find("FakeWheelPivot");
		m_radius = base.GetComponent<SphereCollider>().radius;
		m_circumference = 6.28318548f * m_radius;
		if (base.transform.Find("SupportCollider"))
		{
			m_supportCollider = base.transform.Find("SupportCollider").GetComponent<Collider>();
		}
	}

	private void SpawnLoopingWheelSound()
	{
		loopingWheelSound = Singleton<AudioManager>.Instance.SpawnCombinedLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.motorWheelLoop, base.transform).GetComponent<AudioSource>();
		loopingWheelSound.volume = 0f;
	}

	private void SpawnLoopingWheelOnIceSound()
	{
		loopingWheelBrushSound = Singleton<AudioManager>.Instance.SpawnCombinedLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.motorWheelOnIceLoop, base.transform).GetComponent<AudioSource>();
		loopingWheelBrushSound.volume = 0f;
	}

	public override void InitializeEngine()
	{
		float enginePowerFactor = base.contraption.GetEnginePowerFactor(this);
		m_maximumForce = m_force * enginePowerFactor;
		m_maximumSpeed = 15f * enginePowerFactor;
	}

	private void ReinitializeEngine()
	{
		float enginePowerFactor = base.contraption.GetEnginePowerFactor(this);
		m_maximumForce = m_force * enginePowerFactor;
	}

	public override void OnCollisionStay(Collision collisionInfo)
	{
		base.OnCollisionStay(collisionInfo);
		for (int i = 0; i < collisionInfo.contactCount; i++)
		{
			ContactPoint contactPoint = collisionInfo.GetContact(i);
			if (contactPoint.otherCollider != m_supportCollider)
			{
				m_lastContactDirection = (contactPoint.point - m_lastPosition).normalized;
				break;
			}
		}
	}

	private void Update()
	{
		if (!base.contraption || !base.contraption.IsRunning)
		{
			return;
		}
		if (m_spinSpeed == 0f)
		{
			m_spinSpeed = SpeedInDirection(m_lastForceDirection);
		}
		float z = base.transform.rotation.eulerAngles.z;
		if (m_enabled && m_onIceSurface)
		{
			m_spinSpeed = 15f;
		}
		m_angle += -360f * m_spinSpeed / m_circumference * Time.deltaTime;
		if (m_wheelPivot)
		{
			m_wheelPivot.transform.localRotation = Quaternion.AngleAxis(-z + m_angle, Vector3.forward);
		}
		if (m_fakeWheelPivot)
		{
			float num = -z + Mathf.Sin(2f * m_angle * 0.0174532924f) * 8f;
			if (m_onIceSurface)
			{
				num *= 2f;
			}
			m_fakeWheelPivot.transform.localRotation = Quaternion.AngleAxis(num, Vector3.forward);
		}
		UpdateSoundEffect();
	}

	protected override void UpdateSoundEffect()
	{
		float num = 1f;
		if (Mathf.Abs(m_spinSpeed) > num && m_grounded)
		{
			if (m_onIceSurface && m_enabled)
			{
				loopingIceSurfaceSoundTime += Time.deltaTime;
				if (!m_playedIceSurfaceStart)
				{
					m_playedIceSurfaceStart = true;
					loopingIceSurfaceSoundTime = 0f;
					if (loopingWheelBrushSound)
					{
						loopingWheelBrushSound.volume = 0f;
					}
					if (wheelBrushSoundStart)
					{
						wheelBrushSoundStart.Stop();
						UnityEngine.Object.Destroy(wheelBrushSoundStart);
					}
					wheelBrushSoundStart = Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.motorWheelOnIceStart, base.transform);
					if (wheelBrushSoundStart != null)
					{
						if (!lastGearboxState)
						{
							wheelBrushSoundStart.volume = 0.4f * (1f - Mathf.Clamp01(base.rigidbody.linearVelocity.x * 0.1f));
						}
						else
						{
							wheelBrushSoundStart.volume = 0.4f * (1f - Mathf.Clamp01(-base.rigidbody.linearVelocity.x * 0.1f));
						}
						wheelBrushSoundStart.Play();
					}
				}
				if (loopingIceSurfaceSoundTime > 1.4f)
				{
					if (!loopingWheelBrushSound)
					{
						SpawnLoopingWheelOnIceSound();
					}
					if (!lastGearboxState)
					{
						loopingWheelBrushSound.volume = 0.4f * (1f - Mathf.Clamp01(base.rigidbody.linearVelocity.x * 0.1f));
					}
					else
					{
						loopingWheelBrushSound.volume = 0.4f * (1f - Mathf.Clamp01(-base.rigidbody.linearVelocity.x * 0.1f));
					}
				}
			}
			else
			{
				if (wheelBrushSoundStart)
				{
					wheelBrushSoundStart.Stop();
					UnityEngine.Object.Destroy(wheelBrushSoundStart);
				}
				if (loopingWheelBrushSound)
				{
					loopingWheelBrushSound.volume = 0f;
				}
			}
			if (!loopingWheelSound)
			{
				SpawnLoopingWheelSound();
			}
			loopingWheelSound.volume = 0.15f * (Mathf.Abs(m_spinSpeed) / num - 1f);
		}
		else
		{
			if (loopingWheelSound)
			{
				loopingWheelSound.volume = 0f;
			}
			if (loopingWheelBrushSound)
			{
				loopingWheelBrushSound.volume = 0f;
			}
			if (wheelBrushSoundStart)
			{
				wheelBrushSoundStart.Stop();
				UnityEngine.Object.Destroy(wheelBrushSoundStart);
			}
		}
	}

	private void FixedUpdate()
	{
		if (!base.contraption || !base.contraption.IsRunning)
		{
			return;
		}
		ReinitializeEngine();
		if (m_enabled)
		{
			m_thrustTimer += Time.deltaTime * 1f;
			m_thrustTimer = Mathf.Min(m_thrustTimer, 1f);
			m_thrust = Mathf.Pow(m_thrustTimer, 0.4f);
			if (base.contraption.ConnectedToGearbox(this))
			{
				bool flag = base.contraption.GetGearbox(this).IsEnabled();
				if (flag != lastGearboxState)
				{
					OnGearboxStateChanged();
				}
				if (flag)
				{
					m_thrust = -m_thrust;
				}
				lastGearboxState = flag;
			}
		}
		else
		{
			m_thrustTimer = 0f;
			m_thrust = 0f;
		}
		m_lastPosition = m_wheelPivot.transform.position;
		RaycastHit raycastHit;
		bool flag2 = GamePhysics.Raycast(m_wheelPivot.transform.position, m_lastContactDirection, out raycastHit, m_radius + 0.1f);
		m_onIceSurface = false;
		if (flag2 && raycastHit.collider != m_supportCollider)
		{
			float num = SpeedInDirection(base.transform.right);
			Vector3 vector = Vector3.Cross(raycastHit.normal, Vector3.forward);
			m_lastForceDirection = vector;
			m_spinSpeed = 0f;
			m_hasContact = true;
			colliderRigidbody = raycastHit.collider.gameObject.GetComponent<Rigidbody>();
			if (m_enabled && m_maximumSpeed > 0f && num < m_maximumSpeed && num > -m_maximumSpeed)
			{
				float num2 = 1f - Mathf.Abs(num) / m_maximumSpeed;
				num2 = Mathf.Pow(num2, 0.5f);
				float num3 = m_thrust * m_maximumForce * num2;
				if (m_onIceSurface = raycastHit.transform.CompareTag("IceSurface"))
				{
					num3 *= 0.25f + Mathf.Clamp(num, 0f, m_maximumSpeed) / m_maximumSpeed * 0.5f;
				}
				base.rigidbody.AddForceAtPosition(num3 * vector, raycastHit.point, ForceMode.Force);
				if (!colliderRigidbody && raycastHit.collider.transform.parent != null)
				{
					colliderRigidbody = raycastHit.collider.transform.parent.GetComponent<Rigidbody>();
				}
				if (colliderRigidbody != null && !colliderRigidbody.isKinematic)
				{
					colliderRigidbody.AddForceAtPosition(-num3 * vector, raycastHit.point, ForceMode.Force);
				}
			}
			m_grounded = true;
		}
		else
		{
			m_hasContact = false;
			colliderRigidbody = null;
			if (m_enabled)
			{
				m_spinSpeed = m_maximumSpeed;
				if (base.contraption.ConnectedToGearbox(this) && base.contraption.GetGearbox(this).IsEnabled())
				{
					m_spinSpeed = -m_maximumSpeed;
				}
			}
			else
			{
				m_spinSpeed *= 0.98f;
			}
		}
	}

	private float SpeedInDirection(Vector3 direction)
	{
		Vector3 vector = base.GetComponent<Rigidbody>().linearVelocity;
		if (colliderRigidbody)
		{
			vector -= colliderRigidbody.linearVelocity;
		}
		return Vector3.Dot(vector, direction);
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
		base.contraption.UpdateEngineStates(base.ConnectedComponent);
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

	private Rigidbody colliderRigidbody;

	private AudioSource loopingWheelSound;

	private AudioSource loopingWheelBrushSound;

	private AudioSource wheelBrushSoundStart;

	private bool m_grounded;

	private bool m_onIceSurface;

	private bool m_playedIceSurfaceStart;

	private bool lastGearboxState;

	private float loopingIceSurfaceSoundTime;
}
