using System;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class PoweredUmbrella : BasePart
	{
		public override bool CanBeEnabled()
		{
			return m_hasPower;
		}

		public override bool HasOnOffToggle()
		{
			return true;
		}

		public override bool IsEnabled()
		{
			return m_enabled;
		}

		public override bool IsPowered()
		{
			return true;
		}

		public override BasePart.Direction EffectDirection()
		{
			return BasePart.Rotate(BasePart.Direction.Up, m_gridRotation);
		}

		public override void Awake()
		{
			base.Awake();
			m_visualization = transform.Find("UmbrellaVisualization").gameObject;
			m_closedPosition = -0.05f * Vector3.up;
			m_closedPosition.z = m_visualization.transform.localPosition.z;
			m_openPosition = 0.25f * Vector3.up;
			m_openPosition.z = m_visualization.transform.localPosition.z;
		}

		public override void InitializeEngine()
		{
			float powerFactor = contraption.GetEnginePowerFactor(this);
			m_hasPower = (powerFactor > 0f);
			if (powerFactor > 1f)
			{
				powerFactor = RiseAndSwine.Core.FloatMath.Pow(powerFactor, 0.75f);
			}
			if (contraption.HasComponentEngine(ConnectedComponent))
			{
				m_openPosition = 0.25f * Vector3.up;
				m_openPosition.z = m_visualization.transform.localPosition.z;
				float moveSpeed = 7f * powerFactor;
				m_moveTime = 1f / moveSpeed;
				m_maxScale = 1.1f;
			}
			else
			{
				m_openPosition = 0.25f * Vector3.up;
				m_openPosition.z = m_visualization.transform.localPosition.z;
				float moveSpeed = 7f * powerFactor;
				m_moveTime = 1f / moveSpeed;
				m_maxScale = 1.1f;
				powerFactor *= 0.5f;
			}
			m_maximumForce = m_force * powerFactor;
		}

		public override void Initialize()
		{
			base.Initialize();
			if (m_open)
			{
				m_visualization.transform.localPosition = m_openPosition;
				Vector3 scale = m_visualization.transform.localScale;
				scale.x = m_maxScale;
				scale.y = 1f;
				m_visualization.transform.localScale = scale;
				m_timer = 0f;
				float openProgress = m_timer / m_moveTime;
				openProgress = Mathf.Min(openProgress, 1f);
				openProgress = Mathf.Min(openProgress, 1f);
				Vector3 visualizationPosition = Vector3.Lerp(m_openPosition, m_closedPosition, openProgress);
				scale = m_visualization.transform.localScale;
				openProgress = RiseAndSwine.Core.FloatMath.Pow(openProgress, 3f);
				scale.x = openProgress * 0.4f + (1f - openProgress) * m_maxScale;
				scale.y = openProgress * 2f + (1f - openProgress) * 1f;
				visualizationPosition.y -= 0.45f * (scale.y - 1f);
				m_visualization.transform.localScale = scale;
				m_visualization.transform.localPosition = visualizationPosition;
			}
			else
			{
				m_visualization.transform.localPosition = m_closedPosition;
			}
		}

		private void FixedUpdate()
		{
			if (!contraption || !contraption.IsRunning)
			{
				return;
			}
			if (m_open)
			{
				Vector3 forcePosition = transform.position + 0.2f * transform.up;
				Vector3 airVelocity = CachedRigidbody.linearVelocity - WindVelocity;
				WindVelocity = Vector3.zero;
				float airflowDot = Vector3.Dot(transform.up, airVelocity.normalized);
				float axialSpeed = (airflowDot * airVelocity).magnitude;
				float crossSign = Mathf.Sign(Vector3.Cross(airVelocity, transform.right).z);
				float liftForce = crossSign * 1f * axialSpeed * axialSpeed;
				if (Mathf.Abs(liftForce) > 60f)
				{
					liftForce = 60f * Mathf.Sign(liftForce);
				}
				Vector3 forceDirection = transform.up;
				CachedRigidbody.AddForceAtPosition(liftForce * forceDirection, forcePosition, ForceMode.Force);
				airflowDot = Vector3.Dot(transform.right, airVelocity.normalized);
				axialSpeed = (airflowDot * airVelocity).magnitude;
				crossSign = Mathf.Sign(Vector3.Cross(transform.up, airVelocity).z);
				liftForce = crossSign * 0.5f * axialSpeed * axialSpeed;
				if (Mathf.Abs(liftForce) > 60f)
				{
					liftForce = 60f * Mathf.Sign(liftForce);
				}
				forceDirection = transform.right;
				CachedRigidbody.AddForceAtPosition(liftForce * forceDirection, forcePosition, ForceMode.Force);
			}
			if (m_enabled)
			{
				m_timer += Time.deltaTime;
				if (m_open)
				{
					float openProgress = m_timer / m_moveTime;
					openProgress = Mathf.Min(openProgress, 1f);
					Vector3 visualizationPosition = Vector3.Lerp(m_openPosition, m_closedPosition, openProgress);
					Vector3 visualizationScale = m_visualization.transform.localScale;
					openProgress = RiseAndSwine.Core.FloatMath.Pow(openProgress, 3f);
					visualizationScale.x = openProgress * 0.4f + (1f - openProgress) * m_maxScale;
					visualizationScale.y = openProgress * 2f + (1f - openProgress) * 1f;
					visualizationPosition.y -= 0.45f * (visualizationScale.y - 1f);
					m_visualization.transform.localScale = visualizationScale;
					m_visualization.transform.localPosition = visualizationPosition;
					float umbrellaForce = m_maximumForce;
					CachedRigidbody.AddForce(umbrellaForce * transform.up, ForceMode.Force);
				}
				else
				{
					float closeProgress = m_timer / m_moveTime;
					closeProgress = Mathf.Min(closeProgress, 1f);
					Vector3 closedVisualizationPosition = Vector3.Lerp(m_closedPosition, m_openPosition, closeProgress);
					Vector3 closedVisualizationScale = m_visualization.transform.localScale;
					closeProgress = RiseAndSwine.Core.FloatMath.Pow(closeProgress, 6f);
					closedVisualizationScale.x = closeProgress * m_maxScale + (1f - closeProgress) * 0.4f;
					closedVisualizationScale.y = closeProgress * 1f + (1f - closeProgress) * 2f;
					closedVisualizationPosition.y -= 0.45f * (closedVisualizationScale.y - 1f);
					m_visualization.transform.localScale = closedVisualizationScale;
					m_visualization.transform.localPosition = closedVisualizationPosition;
					float closeForce = -0.2f * m_maximumForce;
					CachedRigidbody.AddForce(closeForce * transform.up, ForceMode.Force);
				}
				if (m_timer > m_moveTime)
				{
					m_timer = 0f;
					m_open = !m_open;
				}
			}
		}

		protected override void OnTouch()
		{
			if (!m_hasPower && !m_enabled)
			{
				return;
			}
			SetEnabled(!m_enabled);
		}

		public override void SetEnabled(bool enabled)
		{
			m_enabled = enabled;
			contraption.UpdateEngineStates(ConnectedComponent);
		}

		public float m_force;

		public bool m_enabled;

		private float m_maximumForce;

		private GameObject m_visualization;

		private bool m_open = true;

		private float m_timer;

		private float m_moveTime = 0.25f;

		private Vector3 m_closedPosition;

		private Vector3 m_openPosition;

		private bool m_hasPower;

		private const float MinScale = 0.4f;

		private float m_maxScale = 1f;
	}
}
