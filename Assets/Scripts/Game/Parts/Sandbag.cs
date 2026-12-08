using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Parts
{
	public class Sandbag : BasePart
	{
		public override void Awake()
		{
			base.Awake();
			if (m_actualVisualizationNode && m_gridVisualizationNode)
			{
				m_actualVisualizationNode.SetActive(false);
				m_gridVisualizationNode.SetActive(true);
			}
		}

		public override bool IsIntegralPart()
		{
			return false;
		}

		public bool IsAttached()
		{
			return !m_dropped;
		}

		public override void Initialize()
		{
			if (m_actualVisualizationNode && m_gridVisualizationNode)
			{
				m_gridVisualizationNode.SetActive(false);
				m_actualVisualizationNode.SetActive(true);
			}
			m_connectedPart = contraption.FindPartAt(m_coordX, m_coordY + 1);
			if (m_connectedPart && !m_connectedPart.IsPartOfChassis() && m_connectedPart.Id != PartIds.Pig)
			{
				m_connectedPart = null;
			}
			if (m_connectedPart)
			{
				m_dropped = false;
				contraption.ChangeOneShotPartAmount(BasePart.BaseType(m_partType), EffectDirection(), 1);
			}
			else
			{
				m_dropped = true;
				gameObject.layer = LayerMask.NameToLayer("DroppedSandbag");
			}
			// Sandbag2 and Sandbag3 become Sandbag here: after they were counted
			// above, under their base type, and before the copies below are made
			// from this part (resource IDs note, invariant 2).
			Id = PartIds.Sandbag;
			if (m_sandbagCount > 1)
			{
				GameObject duplicate = Instantiate<GameObject>(base.gameObject);
				duplicate.transform.position = transform.position;
				Sandbag duplicateSandbag = duplicate.GetComponent<Sandbag>();
				duplicateSandbag.m_sandbagCount = m_sandbagCount - 1;
				contraption.AddRuntimePart(duplicateSandbag);
				duplicate.transform.parent = contraption.transform;
			}
			if (!gameObject.GetComponent<SphereCollider>())
			{
				SphereCollider sphereCollider = gameObject.AddComponent<SphereCollider>();
				sphereCollider.radius = 0.13f;
				sphereCollider.center = new Vector3(0f, -0.1f, 0f);
			}
			if (!CachedRigidbody)
			{
				CachedRigidbody = gameObject.AddComponent<Rigidbody>();
			}
			CachedRigidbody.mass = m_mass;
			CachedRigidbody.linearDamping = 1f;
			CachedRigidbody.angularDamping = 10f;
			CachedRigidbody.constraints = (RigidbodyConstraints)56;
			if (m_connectedPart)
			{
				Vector3 originalPosition = transform.position;
				transform.position = m_connectedPart.transform.position - Vector3.up * 0.5f;
				SpringJoint springJoint = gameObject.AddJoint<SpringJoint>();
				springJoint.connectedBody = m_connectedPart.CachedRigidbody;
				m_attachmentLocalPosition = m_connectedPart.transform.InverseTransformPoint(transform.position);
				int balloonCount = m_sandbagCount;
				Vector3 balloonOffset;
				float maxDistance;
				if (balloonCount != 1)
				{
					if (balloonCount != 2)
					{
						balloonOffset = new Vector3(0f, -0.35f, -0.03f);
						maxDistance = 0.65f;
					}
					else
					{
						balloonOffset = new Vector3(0.35f, -0.3f, -0.02f);
						maxDistance = 0.55f;
					}
				}
				else
				{
					balloonOffset = new Vector3(-0.15f, -0.15f, -0.01f);
					maxDistance = 0.5f;
				}
				springJoint.minDistance = 0f;
				springJoint.maxDistance = maxDistance;
				springJoint.anchor = Vector3.up * 0.5f;
				springJoint.spring = 100f;
				springJoint.damper = 10f;
				transform.position = originalPosition + balloonOffset;
				LineRenderer lineRenderer = gameObject.AddComponent<LineRenderer>();
				lineRenderer.material = m_stringMaterial;
				lineRenderer.positionCount = 2;
				lineRenderer.startWidth = 0.05f;
				lineRenderer.endWidth = 0.05f;
				lineRenderer.startColor = Color.black;
				lineRenderer.endColor = Color.black;
			}
			else
			{
				int balloonCount = m_sandbagCount;
				Vector3 balloonOffset;
				if (balloonCount != 1)
				{
					if (balloonCount != 2)
					{
						balloonOffset = new Vector3(0f, -0.35f, -0.03f);
					}
					else
					{
						balloonOffset = new Vector3(0.35f, -0.3f, -0.02f);
					}
				}
				else
				{
					balloonOffset = new Vector3(-0.15f, -0.15f, -0.01f);
				}
				transform.position += balloonOffset;
			}
		}

		protected override void OnTouch()
		{
			Drop();
		}

		public void Drop()
		{
			if (!m_dropped)
			{
				m_dropped = true;
				SpringJoint joint = GetComponent<SpringJoint>();
				contraption.ChangeOneShotPartAmount(BasePart.BaseType(m_partType), EffectDirection(), -1);
				gameObject.layer = LayerMask.NameToLayer("DroppedSandbag");
				if (joint && joint.connectedBody)
				{
					joint.connectedBody.AddForce(5f * Vector3.up, ForceMode.Impulse);
					CachedRigidbody.AddForce(-4f * Vector3.up, ForceMode.Impulse);
				}
				if (joint)
				{
					Destroy(joint);
				}
				LineRenderer line = GetComponent<LineRenderer>();
				if (line)
				{
					Destroy(line);
				}
			}
		}

		public new void LateUpdate()
		{
			base.LateUpdate();
			SpringJoint joint = GetComponent<SpringJoint>();
			if (!joint)
			{
				return;
			}
			LineRenderer line = GetComponent<LineRenderer>();
			Vector3 topPosition = transform.position + transform.up * 0.4f;
			if (joint.connectedBody)
			{
				Vector3 anchorPosition = joint.connectedBody.transform.TransformPoint(m_attachmentLocalPosition);
				line.SetPosition(0, topPosition);
				line.SetPosition(1, anchorPosition);
			}
		}

		public bool m_inWorldCoordinates = true;

		public Vector3 m_direction = Vector3.up;

		[FormerlySerializedAs("m_numberOfBalloons")]
		public int m_sandbagCount = 1;

		public bool m_dropped;

		public Material m_stringMaterial;

		public GameObject m_actualVisualizationNode;

		public GameObject m_gridVisualizationNode;

		protected BasePart m_connectedPart;

		protected Vector3 m_attachmentLocalPosition;
	}
}
