using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Levels
{
	[ExecuteInEditMode]
	public class WindArea : MonoBehaviour
	{
		private void Awake()
		{
			EventManager.Connect(new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChangeEvent));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChangeEvent));
		}

		private void Start()
		{
		}

		private void ReceiveGameStateChangeEvent(GameStateChanged newState)
		{
			if (newState.state == LevelManager.GameState.Running)
			{
				m_windEnabled = true;
			}
			else
			{
				m_windEnabled = false;
			}
			if (newState.state == LevelManager.GameState.Building)
			{
				ResetToInitialState();
			}
		}

		private void OnTriggerEnter(Collider other)
		{
			BasePart component = other.GetComponent<BasePart>();
			if (component)
			{
				m_affectedParts.Add(component);
			}
		}

		private void OnTriggerExit(Collider other)
		{
			BasePart component = other.GetComponent<BasePart>();
			if (component)
			{
				m_affectedParts.Remove(component);
			}
		}

		private void FixedUpdate()
		{
			if (m_windEnabled)
			{
				Vector3 a = WindDirection();
				foreach (BasePart basePart in m_affectedParts)
				{
					if (basePart)
					{
						Rigidbody rigidbody = basePart.CachedRigidbody;
						if (rigidbody)
						{
							rigidbody.AddForce(a * m_windPowerFactor);
						}
						basePart.WindVelocity = 4f * a.normalized * m_windPowerFactor;
					}
				}
			}
		}

		private void ResetToInitialState()
		{
			m_affectedParts.Clear();
		}

		private Vector3 WindDirection()
		{
			return m_windDirectionHandle - transform.position;
		}

		private void OnDrawGizmos()
		{
			Bounds bounds = GetComponent<BoxCollider>().bounds;
			for (float gizmoY = bounds.min.y; gizmoY <= bounds.max.y; gizmoY += 8f)
			{
				for (float gizmoX = bounds.min.x; gizmoX <= bounds.max.x; gizmoX += 8f)
				{
					GizmoUtils.DrawArrow(new Vector3(gizmoX, gizmoY, transform.position.z), WindDirection());
				}
			}
		}

		[FormerlySerializedAs("windDirectionHandle")]
		[LevelDataName("windDirectionHandle")]
		[SerializeField]
		private Vector3 m_windDirectionHandle = Vector3.up;

		[SerializeField]
		private float m_windPowerFactor = 1f;

		[SerializeField]
		private bool m_calculateParticleValues = true;

		private List<BasePart> m_affectedParts = new List<BasePart>();

		private bool m_windEnabled;
	}
}
