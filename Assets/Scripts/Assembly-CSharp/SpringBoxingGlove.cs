using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SpringBoxingGlove : BasePart
{
	public override bool CanBeEnabled()
	{
		return m_CanBeEnabled;
	}

	public override bool CanBeEnclosed()
	{
		return true;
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
		return BasePart.Rotate(BasePart.Direction.Down, m_gridRotation);
	}

	public override void Awake()
	{
		base.Awake();
		m_SpringVisualization = transform.Find("SpringVisualization").gameObject;
		m_SpringVisualization.SetActive(false);
		m_SpringVisualizationInitZ = m_SpringVisualization.transform.localPosition.z;
		m_Visualization = transform.Find("Visualization").gameObject;
		m_enabled = false;
	}

	public override void EnsureRigidbody()
	{
		m_Visualization.transform.localRotation = Quaternion.identity;
		transform.localRotation = Quaternion.AngleAxis(GetRotationAngle(m_gridRotation), Vector3.forward);
		base.EnsureRigidbody();
		CachedRigidbody.collisionDetectionMode = CollisionDetectionMode.Discrete;
	}

	public override void PrePlaced()
	{
		base.PrePlaced();
		SetRotation(BasePart.GridRotation.Deg_0);
	}

	public override void SetRotation(BasePart.GridRotation rotation)
	{
		m_gridRotation = rotation;
		m_Visualization.transform.localRotation = Quaternion.AngleAxis(GetRotationAngle(rotation), Vector3.forward);
		CheckRotations();
	}

	private void FlipRotation(Transform target, bool flipX, bool flipY)
	{
		Vector3 scale = target.localScale;
		if (flipX)
		{
			scale.x = -Mathf.Abs(scale.x);
		}
		else
		{
			scale.x = Mathf.Abs(scale.x);
		}
		if (flipY)
		{
			scale.y = -Mathf.Abs(scale.y);
		}
		else
		{
			scale.y = Mathf.Abs(scale.y);
		}
		target.localScale = scale;
	}

	private void FlipPosition(Transform target, bool flipX, bool flipY)
	{
		Vector3 position = target.localPosition;
		if (flipX)
		{
			position.x = -Mathf.Abs(position.x);
		}
		if (flipY)
		{
			position.y = -Mathf.Abs(position.y);
		}
		target.localPosition = position;
	}

	public override void ChangeVisualConnections()
	{
		m_SpringVisualization.SetActive(false);
	}

	public override void Initialize()
	{
		m_BoxingGlove = Instantiate<GameObject>(m_BoxingGlovePrefab, transform.position, transform.rotation);
		m_BoxingGloveRigidbody = m_BoxingGlove.GetComponent<Rigidbody>();
		m_BoxingGlove.transform.parent = transform;
		m_BoxingGloveVisualization = m_BoxingGlove.transform.Find("Visualization").gameObject;
		CheckRotations();
		m_BoxingGlove.SetActive(true);
		InitilizeBoxingGlove();
		if (WPFMonoBehaviour.levelManager.ContraptionRunning == null)
		{
			return;
		}
		BasePart.Direction direction = EffectDirection();
		int xOffset = (direction != BasePart.Direction.Left) ? ((direction != BasePart.Direction.Right) ? 0 : 1) : -1;
		int yOffset = (direction != BasePart.Direction.Down) ? ((direction != BasePart.Direction.Up) ? 0 : 1) : -1;
		m_EffectDirPart = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPartAt(m_coordX + xOffset, m_coordY + yOffset);
		if (m_EffectDirPart)
		{
			m_FixedJointToBreak = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPartFixedJoints(m_EffectDirPart);
		}
		m_CanBeEnabled = (!WPFMonoBehaviour.levelManager.ContraptionRunning.HasSuperGlue || m_FixedJointToBreak == null || m_FixedJointToBreak.Count <= 0 || !m_FixedJointToBreak[0] || m_EffectDirPart.m_partType == BasePart.PartType.TNT);
	}

	private void CheckRotations()
	{
		if (m_checkRotation && m_gridRotation == BasePart.GridRotation.Deg_90)
		{
			FlipRotation(m_Visualization.transform, true, false);
			if (m_BoxingGloveVisualization)
			{
				FlipRotation(m_BoxingGloveVisualization.transform, false, false);
			}
		}
		else if (m_checkRotation)
		{
			FlipRotation(m_Visualization.transform, false, false);
			if (m_BoxingGloveVisualization)
			{
				FlipRotation(m_BoxingGloveVisualization.transform, false, true);
				FlipPosition(m_BoxingGloveVisualization.transform, true, false);
			}
		}
	}

	private void InitilizeBoxingGlove()
	{
		m_BoxingGlove.SetActive(true);
		ConfigurableJoint configurableJoint = m_BoxingGlove.GetComponent<ConfigurableJoint>();
		if (configurableJoint == null)
		{
			configurableJoint = m_BoxingGlove.AddJoint<ConfigurableJoint>();
		}
		configurableJoint.connectedBody = CachedRigidbody;
		configurableJoint.angularXMotion = ConfigurableJointMotion.Locked;
		configurableJoint.angularYMotion = ConfigurableJointMotion.Locked;
		configurableJoint.angularZMotion = ConfigurableJointMotion.Locked;
		configurableJoint.xMotion = ConfigurableJointMotion.Locked;
		configurableJoint.yMotion = ConfigurableJointMotion.Limited;
		configurableJoint.zMotion = ConfigurableJointMotion.Locked;
		SoftJointLimitSpring linearLimitSpring = default(SoftJointLimitSpring);
		SoftJointLimit linearLimit = default(SoftJointLimit);
		linearLimitSpring.spring = 0f;
		linearLimitSpring.damper = 0f;
		linearLimit.bounciness = 0f;
		linearLimit.limit = 1f;
		configurableJoint.linearLimit = linearLimit;
		configurableJoint.linearLimitSpring = linearLimitSpring;
		configurableJoint.yDrive = new JointDrive
		{
			positionSpring = m_SpringYDrive,
			positionDamper = m_SpringYDriveDamper,
			maximumForce = float.MaxValue
		};
		configurableJoint.xDrive = new JointDrive
		{
			positionSpring = 1000f,
			positionDamper = 5f,
			maximumForce = float.MaxValue
		};
		configurableJoint.targetPosition = Vector3.zero;
		configurableJoint.projectionMode = JointProjectionMode.PositionAndRotation;
		configurableJoint.projectionDistance = 0.1f;
		configurableJoint.projectionAngle = 0f;
		configurableJoint.enablePreprocessing = false;
		m_SpringVisualization.SetActive(false);
		m_BoxingGloveVisualization.SetActive(false);
		IgnoreCollisions();
		m_BoxingGlove.transform.localPosition = Vector3.zero;
		m_BoxingGlove.transform.localRotation = Quaternion.identity;
		if (m_BoxingGloveSolverIterCount < 0)
		{
			m_BoxingGloveSolverIterCount = (int)((float)m_BoxingGloveRigidbody.solverIterations * 1.6f);
		}
		m_BoxingGloveRigidbody.solverIterations = m_BoxingGloveSolverIterCount;
		Collider gloveCollider = m_BoxingGlove.GetComponent<Collider>();
		if (gloveCollider)
		{
			gloveCollider.enabled = true;
		}
		Rigidbody gloveBody = m_BoxingGlove.GetComponent<Rigidbody>();
		if (gloveBody)
		{
			gloveBody.mass = 0.5f;
		}
		m_State = SpringBoxingGlove.State.WindedUp;
		m_BoxingGlove.SetActive(false);
	}

	private void IgnoreCollisions()
	{
		if (GetComponent<Collider>() != null && m_BoxingGlove != null && m_BoxingGlove.activeInHierarchy && m_BoxingGlove.GetComponent<Collider>() != null)
		{
			Physics.IgnoreCollision(GetComponent<Collider>(), m_BoxingGlove.GetComponent<Collider>());
			if (m_enclosedInto != null && m_enclosedInto.GetComponent<Collider>() != null)
			{
				Physics.IgnoreCollision(m_enclosedInto.GetComponent<Collider>(), m_BoxingGlove.GetComponent<Collider>());
			}
		}
	}

	private IEnumerator Shoot(float timeout)
	{
		if (timeout > 0f)
		{
			yield return new WaitForSeconds(timeout);
		}
		if (m_EffectDirPart && ConnectedComponent >= 0 && m_EffectDirPart.ConnectedComponent == ConnectedComponent)
		{
			for (int jointIndex = 0; jointIndex < m_FixedJointToBreak.Count; jointIndex++)
			{
				Destroy(m_FixedJointToBreak[jointIndex]);
				if (m_FixedJointToBreak[jointIndex])
				{
					BasePart jointPart = m_FixedJointToBreak[jointIndex].gameObject.GetComponent<BasePart>();
					if (jointPart)
					{
						jointPart.HandleJointBreak(1000f, true);
					}
				}
				m_FixedJointToBreak[jointIndex] = null;
			}
			m_FixedJointToBreak.Clear();
		}
		m_State = SpringBoxingGlove.State.Shoot;
		m_enabled = true;
		m_BoxingGlove.SetActive(true);
		m_SpringVisualization.SetActive(true);
		m_BoxingGloveVisualization.SetActive(true);
		m_ShootStartTime = Time.time;
		if (HasTag("Alien_part"))
		{
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.alienPunch, transform.position);
		}
		else
		{
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.springBoxingGloveShoot, transform.position);
		}
		ConfigurableJoint joint = m_BoxingGlove.GetComponent<ConfigurableJoint>();
		joint.targetPosition = new Vector3(m_targetDeviationX * ((contraption.GameplayRandom.Value() >= 0.5f) ? 1f : -1f), m_targetDistanceY, 0f);
		SoftJointLimitSpring limitSpring = joint.linearLimitSpring;
		limitSpring.spring = 0.1f;
		joint.linearLimitSpring = limitSpring;
		JointDrive yDrive = joint.yDrive;
		joint.yDrive = yDrive;
		if (m_targetDeviationX != 0f)
		{
			joint.xMotion = ConfigurableJointMotion.Limited;
			JointDrive xDrive = joint.xDrive;
			joint.xDrive = xDrive;
		}
		yield break;
	}

	protected override void OnTouch()
	{
		if (!m_enabled && CanBeEnabled())
		{
			StartCoroutine(Shoot(0f));
		}
	}

	private void Update()
	{
		IgnoreCollisions();
		SpringBoxingGlove.State previousState = m_State;
		if (previousState != SpringBoxingGlove.State.Shoot)
		{
			if (previousState == SpringBoxingGlove.State.Winding)
			{
				if (Time.time - m_WindingStartTime > m_WindingTime || m_BoxingGlove.transform.localPosition.magnitude < 0.1f || m_BoxingGlove.transform.localPosition.y > 0f)
				{
					m_State = SpringBoxingGlove.State.WindedUp;
					m_enabled = false;
					InitilizeBoxingGlove();
				}
			}
		}
		else if (Time.time - m_ShootStartTime > m_ShootTime)
		{
			m_State = SpringBoxingGlove.State.Winding;
			m_WindingStartTime = Time.time;
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.springBoxingGloveWinding, transform.position);
			ConfigurableJoint joint = m_BoxingGlove.GetComponent<ConfigurableJoint>();
			joint.targetPosition = Vector3.zero;
			JointDrive yDrive = joint.yDrive;
			float damperScale = 10f;
			yDrive.positionDamper = damperScale * 0.25f;
			yDrive.positionSpring = damperScale * m_targetDistanceY;
			joint.yDrive = yDrive;
			Collider gloveCollider = m_BoxingGlove.GetComponent<Collider>();
			if (gloveCollider)
			{
				gloveCollider.enabled = false;
			}
			Rigidbody gloveBody = m_BoxingGlove.GetComponent<Rigidbody>();
			if (gloveBody)
			{
				gloveBody.mass = 0.01f;
			}
		}
		if (m_State != SpringBoxingGlove.State.WindedUp && CachedRigidbody && m_BoxingGloveRigidbody)
		{
			Vector3 partPosition = transform.position;
			Vector3 glovePosition = m_BoxingGlove.transform.position;
			m_SpringVisualization.transform.rotation = Quaternion.LookRotation(Vector3.back, glovePosition - partPosition);
			Vector3 springScale = m_SpringVisualization.transform.localScale;
			springScale.y = Vector3.Distance(partPosition, glovePosition);
			m_SpringVisualization.transform.localScale = springScale;
			m_SpringVisualization.transform.position = 0.5f * (partPosition + glovePosition);
			Vector3 springPosition = m_SpringVisualization.transform.localPosition;
			springPosition.z = m_SpringVisualizationInitZ;
			m_SpringVisualization.transform.localPosition = springPosition;
		}
	}

	private float m_SpringVisualizationInitZ;

	private int m_BoxingGloveSolverIterCount = -1;

	private GameObject m_Visualization;

	private GameObject m_SpringVisualization;

	private GameObject m_BoxingGlove;

	private Rigidbody m_BoxingGloveRigidbody;

	private GameObject m_BoxingGloveVisualization;

	public GameObject m_BoxingGlovePrefab;

	private bool m_enabled;

	private bool m_CanBeEnabled = true;

	private SpringBoxingGlove.State m_State;

	public float m_targetDistanceY = 2.5f;

	public float m_targetDeviationX = 0.01f;

	public float m_WindingTime = 1f;

	public float m_ShootTime = 1f;

	public float m_SpringYDrive = 60f;

	public float m_SpringYDriveDamper = 3f;

	public bool m_checkRotation;

	private float m_ShootStartTime;

	private float m_WindingStartTime;

	private List<Joint> m_FixedJointToBreak;

	private BasePart m_EffectDirPart;

	private enum State
	{
		WindedUp,
		Shoot,
		Winding
	}
}
