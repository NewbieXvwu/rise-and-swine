using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class Effector : WPFMonoBehaviour
	{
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
								gameObject.GetComponent<Rigidbody>().AddForce((Vector3.right * RiseAndSwine.Core.FloatMath.Cos(m_angle * 0.0174532924f) + Vector3.up * RiseAndSwine.Core.FloatMath.Sin(m_angle * 0.0174532924f)) * m_strenght / Mathf.Clamp((gameObject.transform.position - transform.position).magnitude, 1f, 100f), ForceMode.Force);
							}
							else
							{
								gameObject.GetComponent<Rigidbody>().AddForce((Vector3.right * RiseAndSwine.Core.FloatMath.Cos(m_angle * 0.0174532924f) + Vector3.up * RiseAndSwine.Core.FloatMath.Sin(m_angle * 0.0174532924f)) * m_strenght, ForceMode.Force);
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
						if (Vector3.Dot(contactPoint.normal, transform.up) <= 0.707f)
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
					rb.AddForce((Vector3.right * RiseAndSwine.Core.FloatMath.Cos(m_angle * 0.0174532924f) + Vector3.up * RiseAndSwine.Core.FloatMath.Sin(m_angle * 0.0174532924f)) * m_strenght * RiseAndSwine.Core.FloatMath.Sin(Time.time), ForceMode.Force);
					break;
				case Effector.FormulaType.Cos:
					rb.AddForce((Vector3.right * RiseAndSwine.Core.FloatMath.Cos(m_angle * 0.0174532924f) + Vector3.up * RiseAndSwine.Core.FloatMath.Sin(m_angle * 0.0174532924f)) * m_strenght * RiseAndSwine.Core.FloatMath.Cos(Time.time), ForceMode.Force);
					break;
				case Effector.FormulaType.AbsSin:
					rb.AddForce((Vector3.right * RiseAndSwine.Core.FloatMath.Cos(m_angle * 0.0174532924f) + Vector3.up * RiseAndSwine.Core.FloatMath.Sin(m_angle * 0.0174532924f)) * m_strenght * Mathf.Abs(RiseAndSwine.Core.FloatMath.Cos(Time.time)), ForceMode.Force);
					break;
				case Effector.FormulaType.AbsCos:
					rb.AddForce((Vector3.right * RiseAndSwine.Core.FloatMath.Cos(m_angle * 0.0174532924f) + Vector3.up * RiseAndSwine.Core.FloatMath.Sin(m_angle * 0.0174532924f)) * m_strenght * Mathf.Abs(RiseAndSwine.Core.FloatMath.Cos(Time.time)), ForceMode.Force);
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
		public float m_range = 5f;

		[HideInInspector]
		public float m_strenght = 5f;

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
