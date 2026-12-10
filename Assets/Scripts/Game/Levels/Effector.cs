using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class Effector : WPFMonoBehaviour
	{
		private const float DegreesToRadians = 0.0174532924f;

		// A wind with linear fadeout weakens with distance, but no further than this.
		private const float MaxFadeoutDistance = 100f;

		// A bumper bumps what hits it within about 45 degrees of its face.
		private const float MaxBumpNormalDot = 0.707f;

		// Defaults of the serialized tuning; the level's values take precedence.
		private const float DefaultRange = 5f;

		private const float DefaultStrength = 5f;

		private void Start()
		{
		}

		private void FixedUpdate()
		{
			foreach (GameObject gameObject in m_influenceList)
			{
				if (gameObject && gameObject.GetComponent<Rigidbody>())
				{
					switch (m_type)
					{
						case Effector.Type.Wind:
							if (m_hasLinearFadeout)
							{
								gameObject.GetComponent<Rigidbody>().AddForce((Vector3.right * FloatMath.Cos(m_angle * DegreesToRadians) + Vector3.up * FloatMath.Sin(m_angle * DegreesToRadians)) * m_strenght / Mathf.Clamp((gameObject.transform.position - transform.position).magnitude, 1f, MaxFadeoutDistance), ForceMode.Force);
							}
							else
							{
								gameObject.GetComponent<Rigidbody>().AddForce((Vector3.right * FloatMath.Cos(m_angle * DegreesToRadians) + Vector3.up * FloatMath.Sin(m_angle * DegreesToRadians)) * m_strenght, ForceMode.Force);
							}
							break;
						case Effector.Type.Magnet:
							gameObject.GetComponent<Rigidbody>().AddForce((transform.position + m_effectorCenterPoint - gameObject.transform.position).normalized * m_strenght, ForceMode.Acceleration);
							break;
						case Effector.Type.Formula:
							ApplyFormulaEffector(m_formulaType, gameObject.GetComponent<Rigidbody>());
							break;
					}
				}
			}
		}

		private void OnTriggerEnter(Collider c)
		{
			if (c.GetComponent<Rigidbody>())
			{
				if (m_interactionTypeList.Count == 0)
				{
					m_influenceList.Add(c.gameObject);
					return;
				}
				foreach (string type in m_interactionTypeList)
				{
					Component component = c.GetComponent(type);
					if ((component && m_interactionType == Effector.InteractionType.Include) || (!component && m_interactionType == Effector.InteractionType.Exclude))
					{
						m_influenceList.Add(c.gameObject);
					}
				}
			}
		}

		private void OnTriggerExit(Collider c)
		{
			m_influenceList.Remove(c.gameObject);
		}

		private void OnCollisionEnter(Collision c)
		{
			if (c.rigidbody)
			{
				Type type = m_type;
				if (type == Effector.Type.Bumper)
				{
					for (int i = 0; i < c.contactCount; i++)
					{
						ContactPoint contactPoint = c.GetContact(i);
						if (Vector3.Dot(contactPoint.normal, transform.up) <= MaxBumpNormalDot)
						{
							Bump(contactPoint.otherCollider.gameObject);
						}
					}
				}
			}
		}

		private void ApplyFormulaEffector(FormulaType type, Rigidbody rb)
		{
			switch (type)
			{
				case Effector.FormulaType.Sin:
					rb.AddForce((Vector3.right * FloatMath.Cos(m_angle * DegreesToRadians) + Vector3.up * FloatMath.Sin(m_angle * DegreesToRadians)) * m_strenght * FloatMath.Sin(Time.time), ForceMode.Force);
					break;
				case Effector.FormulaType.Cos:
					rb.AddForce((Vector3.right * FloatMath.Cos(m_angle * DegreesToRadians) + Vector3.up * FloatMath.Sin(m_angle * DegreesToRadians)) * m_strenght * FloatMath.Cos(Time.time), ForceMode.Force);
					break;
				case Effector.FormulaType.AbsSin:
					rb.AddForce((Vector3.right * FloatMath.Cos(m_angle * DegreesToRadians) + Vector3.up * FloatMath.Sin(m_angle * DegreesToRadians)) * m_strenght * Mathf.Abs(FloatMath.Cos(Time.time)), ForceMode.Force);
					break;
				case Effector.FormulaType.AbsCos:
					rb.AddForce((Vector3.right * FloatMath.Cos(m_angle * DegreesToRadians) + Vector3.up * FloatMath.Sin(m_angle * DegreesToRadians)) * m_strenght * Mathf.Abs(FloatMath.Cos(Time.time)), ForceMode.Force);
					break;
			}
		}

		private void Bump(GameObject go)
		{
			Vector3 vector = transform.up;
			vector = (go.transform.position - transform.position).normalized;
			Vector3 velocity = go.GetComponent<Rigidbody>().linearVelocity;
			float num = Vector3.Dot(vector, velocity);
			Vector3 b = vector * num;
			Vector3 a = velocity - b;
			num = Mathf.Max(m_strenght, Mathf.Abs(num));
			Vector3 velocity2 = a + vector * num;
			go.GetComponent<Rigidbody>().linearVelocity = velocity2;
			if (CachedPlayback)
			{
				CachedPlayback.Play();
			}
		}

		public Shape m_shape;

		public bool m_isTrigger = true;

		[HideInInspector]
		public float m_range = DefaultRange;

		[HideInInspector]
		public float m_strenght = DefaultStrength;

		[HideInInspector]
		public float m_angle;

		[HideInInspector]
		public FormulaType m_formulaType;

		[HideInInspector]
		public bool m_useVectorUpForDirection;

		[HideInInspector]
		public bool m_hasLinearFadeout;

		public InteractionType m_interactionType;

		public List<string> m_interactionTypeList = new List<string>();

		protected List<GameObject> m_influenceList = new List<GameObject>();

		[HideInInspector]
		public Vector3 m_effectorCenterPoint;

		public Type m_type;

		public enum Type
		{
			Wind,
			Magnet,
			Formula,
			Bumper
		}

		public enum Shape
		{
			Box,
			Circle,
			Capsule
		}

		public enum InteractionType
		{
			Include,
			Exclude
		}

		public enum FormulaType
		{
			Sin,
			Cos,
			AbsSin,
			AbsCos
		}
	}
}
