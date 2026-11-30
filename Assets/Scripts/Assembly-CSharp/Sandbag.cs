using System;
using UnityEngine;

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
		if (m_connectedPart && !m_connectedPart.IsPartOfChassis() && m_connectedPart.m_partType != BasePart.PartType.Pig)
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
		m_partType = BasePart.PartType.Sandbag;
		if (m_numberOfBalloons > 1)
		{
			GameObject gameObject = Instantiate<GameObject>(base.gameObject);
			gameObject.transform.position = transform.position;
			Sandbag component = gameObject.GetComponent<Sandbag>();
			component.m_numberOfBalloons = m_numberOfBalloons - 1;
			contraption.AddRuntimePart(component);
			gameObject.transform.parent = contraption.transform;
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
			Vector3 position = transform.position;
			transform.position = m_connectedPart.transform.position - Vector3.up * 0.5f;
			SpringJoint springJoint = gameObject.AddJoint<SpringJoint>();
			springJoint.connectedBody = m_connectedPart.CachedRigidbody;
			m_connectedLocalPos = m_connectedPart.transform.InverseTransformPoint(transform.position);
			int numberOfBalloons = m_numberOfBalloons;
			Vector3 b;
			float maxDistance;
			if (numberOfBalloons != 1)
			{
				if (numberOfBalloons != 2)
				{
					b = new Vector3(0f, -0.35f, -0.03f);
					maxDistance = 0.65f;
				}
				else
				{
					b = new Vector3(0.35f, -0.3f, -0.02f);
					maxDistance = 0.55f;
				}
			}
			else
			{
				b = new Vector3(-0.15f, -0.15f, -0.01f);
				maxDistance = 0.5f;
			}
			springJoint.minDistance = 0f;
			springJoint.maxDistance = maxDistance;
			springJoint.anchor = Vector3.up * 0.5f;
			springJoint.spring = 100f;
			springJoint.damper = 10f;
			transform.position = position + b;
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
			int numberOfBalloons2 = m_numberOfBalloons;
			Vector3 b2;
			if (numberOfBalloons2 != 1)
			{
				if (numberOfBalloons2 != 2)
				{
					b2 = new Vector3(0f, -0.35f, -0.03f);
				}
				else
				{
					b2 = new Vector3(0.35f, -0.3f, -0.02f);
				}
			}
			else
			{
				b2 = new Vector3(-0.15f, -0.15f, -0.01f);
			}
			transform.position += b2;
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
			SpringJoint component = GetComponent<SpringJoint>();
			contraption.ChangeOneShotPartAmount(BasePart.BaseType(m_partType), EffectDirection(), -1);
			gameObject.layer = LayerMask.NameToLayer("DroppedSandbag");
			if (component && component.connectedBody)
			{
				component.connectedBody.AddForce(5f * Vector3.up, ForceMode.Impulse);
				CachedRigidbody.AddForce(-4f * Vector3.up, ForceMode.Impulse);
			}
			if (component)
			{
				Destroy(component);
			}
			LineRenderer component2 = GetComponent<LineRenderer>();
			if (component2)
			{
				Destroy(component2);
			}
		}
	}

	public new void LateUpdate()
	{
		base.LateUpdate();
		SpringJoint component = GetComponent<SpringJoint>();
		if (!component)
		{
			return;
		}
		LineRenderer component2 = GetComponent<LineRenderer>();
		Vector3 position = transform.position + transform.up * 0.4f;
		if (component.connectedBody)
		{
			Vector3 position2 = component.connectedBody.transform.TransformPoint(m_connectedLocalPos);
			component2.SetPosition(0, position);
			component2.SetPosition(1, position2);
		}
	}

	public bool m_inWorldCoordinates = true;

	public Vector3 m_direction = Vector3.up;

	public int m_numberOfBalloons = 1;

	public bool m_dropped;

	public Material m_stringMaterial;

	public GameObject m_actualVisualizationNode;

	public GameObject m_gridVisualizationNode;

	protected BasePart m_connectedPart;

	protected Vector3 m_connectedLocalPos;
}
