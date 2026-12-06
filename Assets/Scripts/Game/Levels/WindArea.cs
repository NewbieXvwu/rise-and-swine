using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;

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
						basePart.WindVelocity = 4f * a.normalized * m_windPowerFactor;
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
			for (float num = bounds.min.y; num <= bounds.max.y; num += 8f)
			{
				for (float num2 = bounds.min.x; num2 <= bounds.max.x; num2 += 8f)
				{
					GizmoUtils.DrawArrow(new Vector3(num2, num, transform.position.z), WindDirection());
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
