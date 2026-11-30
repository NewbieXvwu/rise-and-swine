using System;
using UnityEngine;

public class GrapplingHook : BasePart
{
	public override bool CanBeEnabled()
	{
		return m_CanBeEnabled;
	}

	public override bool CanBeEnclosed()
	{
		return false;
	}

	public override bool IsEnabled()
	{
		return m_enabled;
	}

	public override bool HasOnOffToggle()
	{
		return false;
	}

	public override BasePart.Direction EffectDirection()
	{
		return BasePart.RotateWithEightDirections(BasePart.Direction.Right, m_gridRotation);
	}

	public override void Awake()
	{
		base.Awake();
		m_leftAttachment = base.transform.Find("LeftAttachment").gameObject;
		m_rightAttachment = base.transform.Find("RightAttachment").gameObject;
		m_topAttachment = base.transform.Find("TopAttachment").gameObject;
		m_bottomAttachment = base.transform.Find("BottomAttachment").gameObject;
		m_bottomLeftAttachment = base.transform.Find("BottomLeftAttachment").gameObject;
		m_bottomRightAttachment = base.transform.Find("BottomRightAttachment").gameObject;
		m_topLeftAttachment = base.transform.Find("TopLeftAttachment").gameObject;
		m_topRightAttachment = base.transform.Find("TopRightAttachment").gameObject;
		m_leftAttachment.SetActive(false);
		m_rightAttachment.SetActive(false);
		m_topAttachment.SetActive(false);
		m_bottomAttachment.SetActive(false);
		m_bottomLeftAttachment.SetActive(false);
		m_bottomRightAttachment.SetActive(false);
		m_topLeftAttachment.SetActive(false);
		m_topRightAttachment.SetActive(false);
		m_SpringVisualization = base.transform.Find("SpringVisualization").gameObject;
		m_SpringVisualization.SetActive(false);
		m_SpringVisualizationInitZ = m_SpringVisualization.transform.localPosition.z;
		m_eightWay = true;
		GameObject gameObject = base.transform.Find("Visualization").gameObject;
		if (gameObject != null)
		{
			m_Visualization = gameObject;
		}
		m_enabled = false;
	}

	public override BasePart.GridRotation AutoAlignRotation(BasePart.JointConnectionDirection target)
	{
		switch (target)
		{
			case BasePart.JointConnectionDirection.Right:
				return BasePart.GridRotation.Deg_180;
			case BasePart.JointConnectionDirection.Up:
				return BasePart.GridRotation.Deg_0;
			case BasePart.JointConnectionDirection.Left:
				return BasePart.GridRotation.Deg_0;
			case BasePart.JointConnectionDirection.Down:
				return BasePart.GridRotation.Deg_90;
			default:
				return BasePart.GridRotation.Deg_0;
		}
	}

	public override void EnsureRigidbody()
	{
		m_Visualization.transform.localRotation = Quaternion.identity;
		base.transform.localRotation = Quaternion.AngleAxis(base.GetRotationAngle(m_gridRotation), Vector3.forward);
		base.EnsureRigidbody();
		base.rigidbody.collisionDetectionMode = CollisionDetectionMode.Continuous;
	}

	public override void PrePlaced()
	{
		base.PrePlaced();
		SetRotation(BasePart.GridRotation.Deg_0);
	}

	public override void ChangeVisualConnections()
	{
		bool flag = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Up, m_gridRotation));
		bool flag2 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Down, m_gridRotation));
		bool flag3 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Left, m_gridRotation));
		bool flag4 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.Right, m_gridRotation));
		bool flag5 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.UpLeft, m_gridRotation));
		bool flag6 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.DownLeft, m_gridRotation));
		bool flag7 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.UpRight, m_gridRotation));
		bool flag8 = base.contraption.CanConnectTo(this, BasePart.Rotate(BasePart.Direction.DownRight, m_gridRotation));
		bool flag9 = m_gridRotation == BasePart.GridRotation.Deg_135 || m_gridRotation == BasePart.GridRotation.Deg_45 || m_gridRotation == BasePart.GridRotation.Deg_225 || m_gridRotation == BasePart.GridRotation.Deg_315;
		m_leftAttachment.SetActive(flag3 && !flag9);
		m_rightAttachment.SetActive(flag4 && !flag9);
		m_topAttachment.SetActive(flag && !flag9);
		m_bottomAttachment.SetActive((flag2 && !flag9) || (!flag && !flag3 && !flag4 && !flag9));
		m_bottomLeftAttachment.SetActive(flag6 && flag9);
		m_bottomRightAttachment.SetActive(flag8 && flag9);
		m_topLeftAttachment.SetActive(flag5 && flag9);
		m_topRightAttachment.SetActive(flag7 && flag9);
		if (!flag && !flag6 && !flag3 && !flag4 && !flag5 && !flag6 && !flag7 && !flag8)
		{
			m_bottomAttachment.SetActive(true);
		}
		m_SpringVisualization.SetActive(false);
	}

	public override void Initialize()
	{
		m_GrapplingHook = UnityEngine.Object.Instantiate<GameObject>(m_GrapplingHookPrefab, base.transform.position, base.transform.rotation);
		m_GrapplingHookRigidbody = m_GrapplingHook.GetComponent<Rigidbody>();
		m_GrapplingHook.transform.parent = base.transform;
		m_GrapplingHookScript = m_GrapplingHook.GetComponent<Hook>();
		m_GrapplingHook.SetActive(true);
		InitializeGrapplingHook();
		if (WPFMonoBehaviour.levelManager.ContraptionRunning == null)
		{
			return;
		}
		BasePart.Direction direction = EffectDirection();
		int num = (direction != BasePart.Direction.Left) ? ((direction != BasePart.Direction.Right) ? 0 : 1) : -1;
		int num2 = (direction != BasePart.Direction.Down) ? ((direction != BasePart.Direction.Up) ? 0 : 1) : -1;
		BasePart basePart = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPartAt(m_coordX + num, m_coordY + num2);
		m_CanBeEnabled = (!WPFMonoBehaviour.levelManager.ContraptionRunning.HasSuperGlue || !m_FixedJointToBreak[0] || basePart.m_partType == BasePart.PartType.TNT);
	}

	private void InitializeGrapplingHook()
	{
		m_GrapplingHook.SetActive(true);
		m_joint = m_GrapplingHook.GetComponent<ConfigurableJoint>();
		if (m_joint == null)
		{
			m_joint = m_GrapplingHook.AddJoint<ConfigurableJoint>();
		}
		m_joint.projectionMode = JointProjectionMode.PositionAndRotation;
		m_joint.xMotion = ConfigurableJointMotion.Free;
		m_joint.yMotion = ConfigurableJointMotion.Free;
		m_joint.zMotion = ConfigurableJointMotion.Locked;
		SoftJointLimitSpring linearLimitSpring = default(SoftJointLimitSpring);
		SoftJointLimit linearLimit = default(SoftJointLimit);
		linearLimit.bounciness = 1f;
		linearLimitSpring.spring = m_springStrength;
		linearLimitSpring.damper = 1.5f;
		linearLimit.limit = m_maxHookDistance;
		m_joint.linearLimit = linearLimit;
		m_joint.linearLimitSpring = linearLimitSpring;
		m_joint.connectedBody = base.rigidbody;
		m_joint.enablePreprocessing = false;
		m_SpringVisualization.SetActive(false);
		IgnoreCollisions();
		m_GrapplingHook.transform.position = base.transform.position;
		m_GrapplingHook.transform.rotation = base.transform.rotation;
		if (m_GrapplingHookSolverIterCount < 0)
		{
			m_GrapplingHookSolverIterCount = (int)((float)m_GrapplingHookRigidbody.solverIterations * 1.6f);
		}
		m_GrapplingHookRigidbody.solverIterations = m_GrapplingHookSolverIterCount;
		m_State = GrapplingHook.State.WindedUp;
		m_GrapplingHook.SetActive(false);
	}

	private void IgnoreCollisions()
	{
		if (base.collider != null && m_GrapplingHook != null && m_GrapplingHook.activeInHierarchy && m_GrapplingHook.GetComponent<Collider>() != null)
		{
			Physics.IgnoreCollision(base.collider, m_GrapplingHook.GetComponent<Collider>());
			if (m_enclosedInto != null && m_enclosedInto.collider != null)
			{
				Physics.IgnoreCollision(m_enclosedInto.collider, m_GrapplingHook.GetComponent<Collider>());
			}
		}
	}

	private void Shoot()
	{
		m_State = GrapplingHook.State.Shoot;
		m_enabled = true;
		m_SpringVisualization.SetActive(true);
		Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.grapplingHookLaunch, base.transform.position);
		m_shotStartTime = Time.time;
		Vector3 vector = base.transform.TransformDirection(m_direction);
		m_GrapplingHook.transform.parent = base.transform;
		m_GrapplingHook.transform.position = base.transform.position;
		m_GrapplingHook.transform.rotation = base.transform.rotation;
		m_GrapplingHook.SetActive(true);
		m_Visualization.SetActive(false);
		m_GrapplingHookRigidbody.AddForce(vector.normalized * 20f, ForceMode.Impulse);
	}

	protected override void OnTouch()
	{
		if (!m_enabled && CanBeEnabled() && Time.time - m_plungerTimer > m_plungerResetTimer)
		{
			Shoot();
		}
		else if (m_State == GrapplingHook.State.Shoot || m_State == GrapplingHook.State.Winding || m_State == GrapplingHook.State.Idle)
		{
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.grapplingHookMiss, base.transform.position);
			m_State = GrapplingHook.State.Rewind;
			base.contraption.SetHangingFromHook(false, base.GetEntityId());
			m_ReWindingStartTime = Time.time;
		}
	}

	private void Update()
	{
		if (m_State != GrapplingHook.State.WindedUp && base.rigidbody && m_GrapplingHookRigidbody)
		{
			Vector3 position = base.transform.position;
			Vector3 position2 = m_GrapplingHook.transform.position;
			m_SpringVisualization.transform.rotation = Quaternion.LookRotation(Vector3.back, position2 - position);
			Vector3 localScale = m_SpringVisualization.transform.localScale;
			localScale.y = Vector3.Distance(position, position2) * 1.25f;
			m_SpringVisualization.transform.localScale = localScale;
			m_SpringVisualization.transform.position = 0.5f * (position + position2);
			Vector3 localPosition = m_SpringVisualization.transform.localPosition;
			localPosition.z = m_SpringVisualizationInitZ;
			m_SpringVisualization.transform.localPosition = localPosition;
		}
	}

	private void FixedUpdate()
	{
		IgnoreCollisions();
		switch (m_State)
		{
			case GrapplingHook.State.WindedUp:
				if (!m_Visualization.activeSelf && Time.time - m_plungerTimer > m_plungerResetTimer)
				{
					PlaySound(WPFMonoBehaviour.gameData.commonAudioCollection.grapplingHookReset);
					m_Visualization.SetActive(true);
				}
				break;
			case GrapplingHook.State.Shoot:
				if (m_GrapplingHookScript.GetAttachType() != Hook.AttachType.None)
				{
					m_State = GrapplingHook.State.Winding;
					m_hookDistance = HookDistance();
					Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.grapplingHookAttach, m_GrapplingHook.transform.position);
					m_loopingReelSound = Singleton<AudioManager>.Instance.SpawnLoopingEffect(WPFMonoBehaviour.gameData.commonAudioCollection.grapplingHookReeling, base.transform);
					SoftJointLimit linearLimit = m_joint.linearLimit;
					linearLimit.limit = m_hookDistance;
					m_joint.linearLimit = linearLimit;
				}
				else if ((m_GrapplingHookScript.GetAttachType() == Hook.AttachType.None && HookDistance() > m_maxHookDistance) || Time.time - m_shotStartTime > m_ShootTime)
				{
					Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.grapplingHookMiss, base.transform.position);
					m_ReWindingStartTime = Time.time;
					m_State = GrapplingHook.State.Rewind;
				}
				break;
			case GrapplingHook.State.Winding:
				{
					float num = HookDistance();
					if (base.contraption.IsConnectedToPig(this, base.GetComponent<Collider>()))
					{
						base.contraption.SetHangingFromHook(true, base.GetEntityId());
					}
					else
					{
						base.contraption.SetHangingFromHook(false, base.GetEntityId());
					}
					if (num < m_minimumDistance)
					{
						if (m_loopingReelSound != null)
						{
							Singleton<AudioManager>.Instance.StopLoopingEffect(m_loopingReelSound.GetComponent<AudioSource>());
						}
						if (m_joint != null)
						{
							SoftJointLimit linearLimit2 = m_joint.linearLimit;
							linearLimit2.limit = m_minimumDistance;
							m_joint.linearLimit = linearLimit2;
							m_joint.zMotion = ConfigurableJointMotion.Locked;
							m_joint.xMotion = ConfigurableJointMotion.Limited;
							m_joint.yMotion = ConfigurableJointMotion.Limited;
						}
					}
					else if (m_GrapplingHookScript != null && m_GrapplingHookScript.GetAttachType() != Hook.AttachType.None)
					{
						if ((double)num > 1.1 * (double)m_maxHookDistance)
						{
							PlaySound(WPFMonoBehaviour.gameData.commonAudioCollection.grapplingHookDetach);
							m_State = GrapplingHook.State.Rewind;
							base.contraption.SetHangingFromHook(false, base.GetEntityId());
						}
						else
						{
							m_joint.zMotion = ConfigurableJointMotion.Locked;
							m_joint.xMotion = ConfigurableJointMotion.Limited;
							m_joint.yMotion = ConfigurableJointMotion.Limited;
							if (m_minimumDistance < num)
							{
								SoftJointLimit linearLimit3 = m_joint.linearLimit;
								linearLimit3.limit -= m_maxWindingSpeed * Time.fixedDeltaTime;
								if (linearLimit3.limit < m_minimumDistance)
								{
									linearLimit3.limit = m_minimumDistance;
									if (m_loopingReelSound != null)
									{
										Singleton<AudioManager>.Instance.StopLoopingEffect(m_loopingReelSound.GetComponent<AudioSource>());
									}
								}
								m_joint.linearLimit = linearLimit3;
							}
						}
					}
					break;
				}
			case GrapplingHook.State.Rewind:
				if (m_joint != null)
				{
					if (m_loopingReelSound != null)
					{
						Singleton<AudioManager>.Instance.StopLoopingEffect(m_loopingReelSound.GetComponent<AudioSource>());
					}
					if (Time.time - m_ReWindingStartTime < m_rewindingTime && HookDistance() > 1f)
					{
						m_GrapplingHookScript.Reset();
						m_GrapplingHookRigidbody.AddForceAtPosition((base.transform.position - m_GrapplingHook.transform.position).normalized * 40f, m_GrapplingHook.transform.position, ForceMode.Force);
						float magnitude = m_GrapplingHookRigidbody.linearVelocity.magnitude;
						m_GrapplingHookRigidbody.linearVelocity = (base.transform.position - m_GrapplingHook.transform.position).normalized * magnitude;
					}
					else
					{
						m_State = GrapplingHook.State.Detach;
					}
				}
				break;
			case GrapplingHook.State.Detach:
				if (m_loopingReelSound != null)
				{
					Singleton<AudioManager>.Instance.StopLoopingEffect(m_loopingReelSound.GetComponent<AudioSource>());
				}
				m_State = GrapplingHook.State.WindedUp;
				m_enabled = false;
				InitializeGrapplingHook();
				m_GrapplingHookRigidbody.linearVelocity = Vector3.zero;
				m_GrapplingHookScript.Reset();
				m_plungerTimer = Time.time;
				break;
		}
		if (base.contraption != null && base.contraption.GetTouchingGround())
		{
			base.contraption.SetTouchingGround(false);
			base.contraption.SetSwings(0);
		}
	}

	private void PlaySound(AudioSource soundEffect)
	{
		Singleton<AudioManager>.Instance.SpawnOneShotEffect(soundEffect, m_GrapplingHook.transform.position);
	}

	private float HookDistance()
	{
		return (m_GrapplingHook.transform.position - base.transform.position).magnitude;
	}

	private void OnDestroy()
	{
		if (m_GrapplingHook != null)
		{
			UnityEngine.Object.Destroy(m_GrapplingHook);
		}
	}

	private float m_SpringVisualizationInitZ;

	private int m_GrapplingHookSolverIterCount = -1;

	private GameObject m_Visualization;

	private GameObject m_SpringVisualization;

	private GameObject m_GrapplingHook;

	private Rigidbody m_GrapplingHookRigidbody;

	private Hook m_GrapplingHookScript;

	public GameObject m_GrapplingHookPrefab;

	private bool m_enabled;

	private bool m_CanBeEnabled = true;

	private GrapplingHook.State m_State;

	public float m_rewindingTime = 4f;

	public float m_ShootTime = 2.5f;

	private Vector3 m_direction = Vector3.right;

	private FixedJoint[] m_FixedJointToBreak = new FixedJoint[32];

	private GameObject m_leftAttachment;

	private GameObject m_rightAttachment;

	private GameObject m_topAttachment;

	private GameObject m_bottomAttachment;

	private GameObject m_bottomLeftAttachment;

	private GameObject m_bottomRightAttachment;

	private GameObject m_topLeftAttachment;

	private GameObject m_topRightAttachment;

	private GameObject m_loopingReelSound;

	private ConfigurableJoint m_joint;

	private float m_shotStartTime;

	private float m_ReWindingStartTime;

	private float m_hookDistance;

	public float m_springStrength;

	public float m_minimumDistance;

	public float m_maxHookDistance;

	public float m_maxWindingSpeed;

	private float m_plungerResetTimer = 0.1f;

	private float m_plungerTimer;

	private enum State
	{
		WindedUp,
		Shoot,
		Winding,
		Rewind,
		Detach,
		Idle
	}
}
