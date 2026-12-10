using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	[ExecuteInEditMode]
	public class WindArea : MonoBehaviour
	{
		// Scale from the wind force direction to the wind velocity a part
		// reports (WindVelocity), used by particles and other wind effects.
		private const float WindVelocityScale = 4f;

		// Spacing of the arrows drawn as gizmos over the wind area, in world units.
		private const float GizmoArrowSpacing = 8f;

		private void Awake()
		{
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChangeEvent));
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
				windEnabled = true;
			}
			else
			{
				windEnabled = false;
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
				affectedParts.Add(component);
			}
		}

		private void OnTriggerExit(Collider other)
		{
			BasePart component = other.GetComponent<BasePart>();
			if (component)
			{
				affectedParts.Remove(component);
			}
		}

		private void FixedUpdate()
		{
			if (windEnabled)
			{
				Vector3 a = WindDirection();
				foreach (BasePart basePart in affectedParts)
				{
					if (basePart)
					{
						Rigidbody rigidbody = basePart.CachedRigidbody;
						if (rigidbody)
						{
							rigidbody.AddForce(a * m_windPowerFactor);
						}
						basePart.WindVelocity = WindVelocityScale * a.normalized * m_windPowerFactor;
					}
				}
			}
		}

		private void ResetToInitialState()
		{
			affectedParts.Clear();
		}

		private Vector3 WindDirection()
		{
			return windDirectionHandle - transform.position;
		}

		private void OnDrawGizmos()
		{
			Bounds bounds = GetComponent<BoxCollider>().bounds;
			for (float gizmoY = bounds.min.y; gizmoY <= bounds.max.y; gizmoY += GizmoArrowSpacing)
			{
				for (float gizmoX = bounds.min.x; gizmoX <= bounds.max.x; gizmoX += GizmoArrowSpacing)
				{
					GizmoUtils.DrawArrow(new Vector3(gizmoX, gizmoY, transform.position.z), WindDirection());
				}
			}
		}

		[SerializeField]
		public Vector3 windDirectionHandle = Vector3.up;

		public float m_windPowerFactor = 1f;

		public bool m_calculateParticleValues = true;

		private List<BasePart> affectedParts = new List<BasePart>();

		private bool windEnabled;
	}
}
