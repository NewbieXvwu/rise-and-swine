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
		m_SpringVisualization = base.transform.Find("SpringVisualization").gameObject;
		m_SpringVisualization.SetActive(false);
		m_SpringVisualizationInitZ = m_SpringVisualization.transform.localPosition.z;
		m_Visualization = base.transform.Find("Visualization").gameObject;
		m_enabled = false;
	}

	public override void EnsureRigidbody()
	{
		m_Visualization.transform.localRotation = Quaternion.identity;
		base.transform.localRotation = Quaternion.AngleAxis(base.GetRotationAngle(m_gridRotation), Vector3.forward);
		base.EnsureRigidbody();
		base.rigidbody.collisionDetectionMode = CollisionDetectionMode.Discrete;
	}

	public override void PrePlaced()
	{
		base.PrePlaced();
		SetRotation(BasePart.GridRotation.Deg_0);
	}

	public override void SetRotation(BasePart.GridRotation rotation)
	{
		m_gridRotation = rotation;
		m_Visualization.transform.localRotation = Quaternion.AngleAxis(base.GetRotationAngle(rotation), Vector3.forward);
		CheckRotations();
	}

	private void FlipRotation(Transform target, bool flipX, bool flipY)
	{
		Vector3 localScale = target.localScale;
		if (flipX)
		{
			localScale.x = -Mathf.Abs(localScale.x);
		}
		else
		{
			localScale.x = Mathf.Abs(localScale.x);
		}
		if (flipY)
		{
			localScale.y = -Mathf.Abs(localScale.y);
		}
		else
		{
			localScale.y = Mathf.Abs(localScale.y);
		}
		target.localScale = localScale;
	}

	private void FlipPosition(Transform target, bool flipX, bool flipY)
	{
		Vector3 localPosition = target.localPosition;
		if (flipX)
		{
			localPosition.x = -Mathf.Abs(localPosition.x);
		}
		if (flipY)
		{
			localPosition.y = -Mathf.Abs(localPosition.y);
		}
		target.localPosition = localPosition;
	}

	public override void ChangeVisualConnections()
	{
		m_SpringVisualization.SetActive(false);
	}

	public override void Initialize()
	{
		m_BoxingGlove = UnityEngine.Object.Instantiate<GameObject>(m_BoxingGlovePrefab, base.transform.position, base.transform.rotation);
		m_BoxingGloveRigidbody = m_BoxingGlove.GetComponent<Rigidbody>();
		m_BoxingGlove.transform.parent = base.transform;
		m_BoxingGloveVisualization = m_BoxingGlove.transform.Find("Visualization").gameObject;
		CheckRotations();
		m_BoxingGlove.SetActive(true);
		InitilizeBoxingGlove();
		if (WPFMonoBehaviour.levelManager.ContraptionRunning == null)
		{
			return;
		}
		BasePart.Direction direction = EffectDirection();
		int num = (direction != BasePart.Direction.Left) ? ((direction != BasePart.Direction.Right) ? 0 : 1) : -1;
		int num2 = (direction != BasePart.Direction.Down) ? ((direction != BasePart.Direction.Up) ? 0 : 1) : -1;
		m_EffectDirPart = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPartAt(m_coordX + num, m_coordY + num2);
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
		configurableJoint.connectedBody = base.rigidbody;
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
		Collider component = m_BoxingGlove.GetComponent<Collider>();
		if (component)
		{
			component.enabled = true;
		}
		Rigidbody component2 = m_BoxingGlove.GetComponent<Rigidbody>();
		if (component2)
		{
			component2.mass = 0.5f;
		}
		m_State = SpringBoxingGlove.State.WindedUp;
		m_BoxingGlove.SetActive(false);
	}

	private void IgnoreCollisions()
	{
		if (base.GetComponent<Collider>() != null && m_BoxingGlove != null && m_BoxingGlove.activeInHierarchy && m_BoxingGlove.GetComponent<Collider>() != null)
		{
			Physics.IgnoreCollision(base.GetComponent<Collider>(), m_BoxingGlove.GetComponent<Collider>());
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
		if (m_EffectDirPart && base.ConnectedComponent >= 0 && m_EffectDirPart.ConnectedComponent == base.ConnectedComponent)
		{
			for (int i = 0; i < m_FixedJointToBreak.Count; i++)
			{
				UnityEngine.Object.Destroy(m_FixedJointToBreak[i]);
				if (m_FixedJointToBreak[i])
				{
					BasePart component = m_FixedJointToBreak[i].gameObject.GetComponent<BasePart>();
					if (component)
					{
						component.HandleJointBreak(1000f, true);
					}
				}
				m_FixedJointToBreak[i] = null;
			}
			m_FixedJointToBreak.Clear();
		}
		m_State = SpringBoxingGlove.State.Shoot;
		m_enabled = true;
		m_BoxingGlove.SetActive(true);
		m_SpringVisualization.SetActive(true);
		m_BoxingGloveVisualization.SetActive(true);
		m_ShootStartTime = Time.time;
		if (base.HasTag("Alien_part"))
		{
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.alienPunch, base.transform.position);
		}
		else
		{
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.springBoxingGloveShoot, base.transform.position);
		}
		ConfigurableJoint joint = m_BoxingGlove.GetComponent<ConfigurableJoint>();
		joint.targetPosition = new Vector3(m_targetDeviationX * ((base.contraption.GameplayRandom.Value() >= 0.5f) ? 1f : -1f), m_targetDistanceY, 0f);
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
			base.StartCoroutine(Shoot(0f));
		}
	}

	private void Update()
	{
		IgnoreCollisions();
		SpringBoxingGlove.State state = m_State;
		if (state != SpringBoxingGlove.State.Shoot)
		{
			if (state == SpringBoxingGlove.State.Winding)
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
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.springBoxingGloveWinding, base.transform.position);
			ConfigurableJoint component = m_BoxingGlove.GetComponent<ConfigurableJoint>();
			component.targetPosition = Vector3.zero;
			JointDrive yDrive = component.yDrive;
			float num = 10f;
			yDrive.positionDamper = num * 0.25f;
			yDrive.positionSpring = num * m_targetDistanceY;
			component.yDrive = yDrive;
			Collider component2 = m_BoxingGlove.GetComponent<Collider>();
			if (component2)
			{
				component2.enabled = false;
			}
			Rigidbody component3 = m_BoxingGlove.GetComponent<Rigidbody>();
			if (component3)
			{
				component3.mass = 0.01f;
			}
		}
		if (m_State != SpringBoxingGlove.State.WindedUp && base.rigidbody && m_BoxingGloveRigidbody)
		{
			Vector3 position = base.transform.position;
			Vector3 position2 = m_BoxingGlove.transform.position;
			m_SpringVisualization.transform.rotation = Quaternion.LookRotation(Vector3.back, position2 - position);
			Vector3 localScale = m_SpringVisualization.transform.localScale;
			localScale.y = Vector3.Distance(position, position2);
			m_SpringVisualization.transform.localScale = localScale;
			m_SpringVisualization.transform.position = 0.5f * (position + position2);
			Vector3 localPosition = m_SpringVisualization.transform.localPosition;
			localPosition.z = m_SpringVisualizationInitZ;
			m_SpringVisualization.transform.localPosition = localPosition;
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
