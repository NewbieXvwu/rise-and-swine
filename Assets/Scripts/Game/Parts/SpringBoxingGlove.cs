using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class SpringBoxingGlove : BasePart
	{
		// Scale of the glove's drive while it winds back.
		private const float WindingDriveScale = 10f;

		// Defaults of the serialized tuning; the prefab's values take precedence.
		private const float DefaultTargetDistanceY = 2.5f;

		private const float DefaultTargetDeviationX = 0.01f;

		private const float DefaultSpringYDrive = 60f;

		private const float DefaultSpringYDriveDamper = 3f;

		public override bool CanBeEnabled()
		{
			return m_canPunch;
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
			m_springVisualization = transform.Find("SpringVisualization").gameObject;
			m_springVisualization.SetActive(false);
			m_springVisualInitialZ = m_springVisualization.transform.localPosition.z;
			m_visualization = transform.Find("Visualization").gameObject;
			m_enabled = false;
		}

		public override void EnsureRigidbody()
		{
			m_visualization.transform.localRotation = Quaternion.identity;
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
			m_visualization.transform.localRotation = Quaternion.AngleAxis(GetRotationAngle(rotation), Vector3.forward);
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
			m_springVisualization.SetActive(false);
		}

		public override void Initialize()
		{
			m_gloveObject = Instantiate<GameObject>(m_BoxingGlovePrefab, transform.position, transform.rotation);
			m_gloveRigidbody = m_gloveObject.GetComponent<Rigidbody>();
			m_gloveObject.transform.parent = transform;
			m_gloveVisualization = m_gloveObject.transform.Find("Visualization").gameObject;
			CheckRotations();
			m_gloveObject.SetActive(true);
			InitializeBoxingGlove();
			if (WPFMonoBehaviour.levelManager.ContraptionRunning == null)
			{
				return;
			}
			BasePart.Direction direction = EffectDirection();
			int xOffset = (direction != BasePart.Direction.Left) ? ((direction != BasePart.Direction.Right) ? 0 : 1) : -1;
			int yOffset = (direction != BasePart.Direction.Down) ? ((direction != BasePart.Direction.Up) ? 0 : 1) : -1;
			m_partInPunchDirection = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPartAt(m_coordX + xOffset, m_coordY + yOffset);
			if (m_partInPunchDirection)
			{
				m_fixedJointsToBreak = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPartFixedJoints(m_partInPunchDirection);
			}
			m_canPunch = (!WPFMonoBehaviour.levelManager.ContraptionRunning.HasSuperGlue || m_fixedJointsToBreak == null || m_fixedJointsToBreak.Count <= 0 || !m_fixedJointsToBreak[0] || m_partInPunchDirection.Id == PartIds.Tnt);
		}

		private void CheckRotations()
		{
			if (m_checkRotation && m_gridRotation == BasePart.GridRotation.Deg_90)
			{
				FlipRotation(m_visualization.transform, true, false);
				if (m_gloveVisualization)
				{
					FlipRotation(m_gloveVisualization.transform, false, false);
				}
			}
			else if (m_checkRotation)
			{
				FlipRotation(m_visualization.transform, false, false);
				if (m_gloveVisualization)
				{
					FlipRotation(m_gloveVisualization.transform, false, true);
					FlipPosition(m_gloveVisualization.transform, true, false);
				}
			}
		}

		private void InitializeBoxingGlove()
		{
			m_gloveObject.SetActive(true);
			ConfigurableJoint configurableJoint = m_gloveObject.GetComponent<ConfigurableJoint>();
			if (configurableJoint == null)
			{
				configurableJoint = m_gloveObject.AddJoint<ConfigurableJoint>();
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
			const float horizontalDriveStiffness = 1000f;
			const float horizontalDriveDamping = 5f;
			configurableJoint.xDrive = new JointDrive
			{
				positionSpring = horizontalDriveStiffness,
				positionDamper = horizontalDriveDamping,
				maximumForce = float.MaxValue
			};
			configurableJoint.targetPosition = Vector3.zero;
			configurableJoint.projectionMode = JointProjectionMode.PositionAndRotation;
			const float jointProjectionDistance = 0.1f;
			configurableJoint.projectionDistance = jointProjectionDistance;
			configurableJoint.projectionAngle = 0f;
			configurableJoint.enablePreprocessing = false;
			m_springVisualization.SetActive(false);
			m_gloveVisualization.SetActive(false);
			IgnoreCollisions();
			m_gloveObject.transform.localPosition = Vector3.zero;
			m_gloveObject.transform.localRotation = Quaternion.identity;
			if (m_gloveSolverIterations < 0)
			{
				const float gloveSolverIterationMultiplier = 1.6f;
				m_gloveSolverIterations = (int)((float)m_gloveRigidbody.solverIterations * gloveSolverIterationMultiplier);
			}
			m_gloveRigidbody.solverIterations = m_gloveSolverIterations;
			Collider gloveCollider = m_gloveObject.GetComponent<Collider>();
			if (gloveCollider)
			{
				gloveCollider.enabled = true;
			}
			Rigidbody gloveBody = m_gloveObject.GetComponent<Rigidbody>();
			if (gloveBody)
			{
				const float punchMass = 0.5f;
				gloveBody.mass = punchMass;
			}
			m_state = SpringBoxingGlove.State.WindedUp;
			m_gloveObject.SetActive(false);
		}

		private void IgnoreCollisions()
		{
			if (GetComponent<Collider>() != null && m_gloveObject != null && m_gloveObject.activeInHierarchy && m_gloveObject.GetComponent<Collider>() != null)
			{
				Physics.IgnoreCollision(GetComponent<Collider>(), m_gloveObject.GetComponent<Collider>());
				if (m_enclosedInto != null && m_enclosedInto.GetComponent<Collider>() != null)
				{
					Physics.IgnoreCollision(m_enclosedInto.GetComponent<Collider>(), m_gloveObject.GetComponent<Collider>());
				}
			}
		}

		private IEnumerator Shoot(float timeout)
		{
			if (timeout > 0f)
			{
				yield return new WaitForSeconds(timeout);
			}
			if (m_partInPunchDirection && ConnectedComponent >= 0 && m_partInPunchDirection.ConnectedComponent == ConnectedComponent)
			{
				for (int jointIndex = 0; jointIndex < m_fixedJointsToBreak.Count; jointIndex++)
				{
					Destroy(m_fixedJointsToBreak[jointIndex]);
					if (m_fixedJointsToBreak[jointIndex])
					{
						BasePart jointPart = m_fixedJointsToBreak[jointIndex].gameObject.GetComponent<BasePart>();
						if (jointPart)
						{
							const float reportedPunchBreakForce = 1000f;
							jointPart.HandleJointBreak(reportedPunchBreakForce, true);
						}
					}
					m_fixedJointsToBreak[jointIndex] = null;
				}
				m_fixedJointsToBreak.Clear();
			}
			m_state = SpringBoxingGlove.State.Shoot;
			m_enabled = true;
			m_gloveObject.SetActive(true);
			m_springVisualization.SetActive(true);
			m_gloveVisualization.SetActive(true);
			m_punchStartTime = Time.time;
			if (HasTag("Alien_part"))
			{
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.alienPunch, transform.position);
			}
			else
			{
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.springBoxingGloveShoot, transform.position);
			}
			ConfigurableJoint joint = m_gloveObject.GetComponent<ConfigurableJoint>();
			joint.targetPosition = new Vector3(m_targetDeviationX * ((contraption.GameplayRandom.Value() >= 0.5f) ? 1f : -1f), m_targetDistanceY, 0f);
			SoftJointLimitSpring limitSpring = joint.linearLimitSpring;
			const float punchLimitStiffness = 0.1f;
			limitSpring.spring = punchLimitStiffness;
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
			SpringBoxingGlove.State previousState = m_state;
			if (previousState != SpringBoxingGlove.State.Shoot)
			{
				if (previousState == SpringBoxingGlove.State.Winding)
				{
					const float retractedDistanceTolerance = 0.1f;
					if (Time.time - m_rewindStartTime > m_WindingTime || m_gloveObject.transform.localPosition.magnitude < retractedDistanceTolerance || m_gloveObject.transform.localPosition.y > 0f)
					{
						m_state = SpringBoxingGlove.State.WindedUp;
						m_enabled = false;
						InitializeBoxingGlove();
					}
				}
			}
			else if (Time.time - m_punchStartTime > m_ShootTime)
			{
				m_state = SpringBoxingGlove.State.Winding;
				m_rewindStartTime = Time.time;
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.springBoxingGloveWinding, transform.position);
				ConfigurableJoint joint = m_gloveObject.GetComponent<ConfigurableJoint>();
				joint.targetPosition = Vector3.zero;
				JointDrive yDrive = joint.yDrive;
				float damperScale = WindingDriveScale;
				const float windingDampingFraction = 0.25f;
				yDrive.positionDamper = damperScale * windingDampingFraction;
				yDrive.positionSpring = damperScale * m_targetDistanceY;
				joint.yDrive = yDrive;
				Collider gloveCollider = m_gloveObject.GetComponent<Collider>();
				if (gloveCollider)
				{
					gloveCollider.enabled = false;
				}
				Rigidbody gloveBody = m_gloveObject.GetComponent<Rigidbody>();
				if (gloveBody)
				{
					const float windingMass = 0.01f;
					gloveBody.mass = windingMass;
				}
			}
			if (m_state != SpringBoxingGlove.State.WindedUp && CachedRigidbody && m_gloveRigidbody)
			{
				Vector3 partPosition = transform.position;
				Vector3 glovePosition = m_gloveObject.transform.position;
				m_springVisualization.transform.rotation = Quaternion.LookRotation(Vector3.back, glovePosition - partPosition);
				Vector3 springScale = m_springVisualization.transform.localScale;
				springScale.y = Vector3.Distance(partPosition, glovePosition);
				m_springVisualization.transform.localScale = springScale;
				m_springVisualization.transform.position = 0.5f * (partPosition + glovePosition);
				Vector3 springPosition = m_springVisualization.transform.localPosition;
				springPosition.z = m_springVisualInitialZ;
				m_springVisualization.transform.localPosition = springPosition;
			}
		}

		private float m_springVisualInitialZ;

		private int m_gloveSolverIterations = -1;

		private GameObject m_visualization;

		private GameObject m_springVisualization;

		private GameObject m_gloveObject;

		private Rigidbody m_gloveRigidbody;

		private GameObject m_gloveVisualization;

		public GameObject m_BoxingGlovePrefab;

		private bool m_enabled;

		private bool m_canPunch = true;

		private SpringBoxingGlove.State m_state;

		public float m_targetDistanceY = DefaultTargetDistanceY;

		public float m_targetDeviationX = DefaultTargetDeviationX;

		public float m_WindingTime = 1f;

		public float m_ShootTime = 1f;

		public float m_SpringYDrive = DefaultSpringYDrive;

		public float m_SpringYDriveDamper = DefaultSpringYDriveDamper;

		public bool m_checkRotation;

		private float m_punchStartTime;

		private float m_rewindStartTime;

		private List<Joint> m_fixedJointsToBreak;

		private BasePart m_partInPunchDirection;

		private enum State
		{
			WindedUp,
			Shoot,
			Winding
		}
	}
}
