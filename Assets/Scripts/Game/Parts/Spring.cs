using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using RiseAndSwine.Core;

namespace RiseAndSwine.Parts
{
	/// <summary>The spring part, drawn as a coil stretched between its two connection points.</summary>
	public class Spring : BasePart
	{
		public override void Awake()
		{
			base.Awake();
			m_visualization = transform.Find("SpringVisualization").gameObject;
			m_jointBroken = false;
		}

		private void Update()
		{
			if (CachedRigidbody && m_connectedBody)
			{
				Vector3 localConnection = transform.TransformPoint(m_localConnectionPoint);
				Vector3 remoteConnection = m_connectedBody.transform.TransformPoint(m_remoteConnectionPoint);
				Vector3 visualizationScale = m_visualization.transform.localScale;
				visualizationScale.y = Vector3.Distance(localConnection, remoteConnection);
				m_visualization.transform.localScale = visualizationScale;
				m_visualization.transform.position = 0.5f * (localConnection + remoteConnection);
				Vector3 connectionDelta = remoteConnection - localConnection;
				const float degreesPerRadian = 57.29578f;
				const float springSpriteAngleOffsetDegrees = 90f;
				float visualizationAngle = FloatMath.Atan2(connectionDelta.y, connectionDelta.x) * degreesPerRadian + springSpriteAngleOffsetDegrees;
				m_visualization.transform.rotation = Quaternion.Euler(0f, 0f, visualizationAngle);
			}
		}

		protected new IEnumerator OnJointBreak(float breakForce)
		{
			base.OnJointBreak(breakForce);
			yield return null;
			if (m_springJoint == null)
			{
				CreateSpringBody(BasePart.Direction.Down);
			}
			yield break;
		}

		public override void EnsureRigidbody()
		{
			base.EnsureRigidbody();
			CachedRigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
		}

		private void FixedUpdate()
		{
			if (m_jointBroken || transform == null || m_connectedBody == null)
			{
				return;
			}
			Vector3 localConnection = transform.TransformPoint(m_localConnectionPoint);
			Vector3 remoteConnection = m_connectedBody.transform.TransformPoint(m_remoteConnectionPoint);
			const float maxConnectionLength = 3f;
			if (Vector3.Distance(localConnection, remoteConnection) > maxConnectionLength && !contraption.HasSuperGlue)
			{
				List<Joint> fixedJoints = contraption.FindPartFixedJoints(this);
				for (int jointIndex = 0; jointIndex < fixedJoints.Count; jointIndex++)
				{
					Destroy(fixedJoints[jointIndex]);
				}
				HandleJointBreak(float.MaxValue, true);
				m_jointBroken = true;
			}
		}

		public override Joint CustomConnectToPart(BasePart part)
		{
			ConfigurableJoint configurableJoint = gameObject.AddJoint<ConfigurableJoint>();
			configurableJoint.connectedBody = part.CachedRigidbody;
			configurableJoint.angularXMotion = ConfigurableJointMotion.Locked;
			configurableJoint.angularYMotion = ConfigurableJointMotion.Locked;
			configurableJoint.angularZMotion = ConfigurableJointMotion.Locked;
			configurableJoint.xMotion = ConfigurableJointMotion.Locked;
			configurableJoint.yMotion = ConfigurableJointMotion.Limited;
			configurableJoint.zMotion = ConfigurableJointMotion.Locked;
			configurableJoint.enablePreprocessing = false;
			configurableJoint.configuredInWorldSpace = true;
			configurableJoint.breakForce = SpringBreakForce;
			SoftJointLimitSpring linearLimitSpring = configurableJoint.linearLimitSpring;
			linearLimitSpring.spring = SpringLimitStiffness;
			linearLimitSpring.damper = SpringDamping;
			configurableJoint.linearLimitSpring = linearLimitSpring;
			SoftJointLimit linearLimit = configurableJoint.linearLimit;
			linearLimit.limit = SpringLimit;
			linearLimit.bounciness = SpringBounciness;
			configurableJoint.linearLimit = linearLimit;
			m_connectedBody = part.CachedRigidbody;
			m_localConnectionPoint = new Vector3(0f, 0.5f, 0f);
			m_remoteConnectionPoint = part.transform.InverseTransformPoint(transform.position - 0.5f * transform.up);
			m_springJoint = configurableJoint;
			return configurableJoint;
		}

		public void CreateSpringBody(BasePart.Direction direction)
		{
			GameObject endpoint = Instantiate<GameObject>(m_endPointPrefab, transform.position, transform.rotation);
			ConfigurableJoint configurableJoint = base.gameObject.AddJoint<ConfigurableJoint>();
			configurableJoint.connectedBody = endpoint.GetComponent<Rigidbody>();
			configurableJoint.angularXMotion = ConfigurableJointMotion.Locked;
			configurableJoint.angularYMotion = ConfigurableJointMotion.Locked;
			configurableJoint.angularZMotion = ConfigurableJointMotion.Locked;
			configurableJoint.xMotion = ConfigurableJointMotion.Locked;
			configurableJoint.yMotion = ConfigurableJointMotion.Limited;
			configurableJoint.zMotion = ConfigurableJointMotion.Locked;
			configurableJoint.enablePreprocessing = false;
			configurableJoint.configuredInWorldSpace = true;
			SoftJointLimitSpring linearLimitSpring = configurableJoint.linearLimitSpring;
			linearLimitSpring.spring = SpringLimitStiffness;
			linearLimitSpring.damper = SpringDamping;
			configurableJoint.linearLimitSpring = linearLimitSpring;
			SoftJointLimit linearLimit = configurableJoint.linearLimit;
			linearLimit.limit = SpringLimit;
			linearLimit.bounciness = SpringBounciness;
			configurableJoint.linearLimit = linearLimit;
			endpoint.transform.parent = transform;
			if (m_connectedBody == null)
			{
				m_connectedBody = endpoint.GetComponent<Rigidbody>();
				m_localConnectionPoint = new Vector3(0f, 0.5f, 0f);
				m_remoteConnectionPoint = endpoint.transform.InverseTransformPoint(transform.position - 0.5f * transform.up);
			}
			else
			{
				Vector3 newPosition = m_connectedBody.position + (transform.position - m_connectedBody.position).normalized * 0.5f;
				m_connectedBody = endpoint.GetComponent<Rigidbody>();
				m_connectedBody.position = newPosition;
				m_localConnectionPoint = new Vector3(0f, 0.5f, 0f);
				m_remoteConnectionPoint = endpoint.transform.InverseTransformPoint(transform.position - 0.5f * transform.up);
			}
		}

		private const float SpringLimitStiffness = 250f;

		private const float SpringDamping = 20f;

		private const float SpringLimit = 0.1f;

		private const float SpringBounciness = 1f;

		private const float SpringBreakForce = 250f;

		public GameObject m_endPointPrefab;

		private Rigidbody m_connectedBody;

		private GameObject m_visualization;

		private Vector3 m_localConnectionPoint;

		private Vector3 m_remoteConnectionPoint;

		private bool m_jointBroken;

		private Joint m_springJoint;
	}
}
