using System;
using UnityEngine;
using RiseAndSwine.Core;

namespace RiseAndSwine.Parts
{
	public class PoweredUmbrella : BasePart
	{
		// Local height of the canopy closed and open.
		private const float ClosedHeight = -0.05f;

		private const float OpenHeight = 0.25f;

		// Air pushes on the canopy this far above the part's centre, and each of
		// its two components is capped.
		private const float AirForceOffset = 0.2f;

		private const float MaxAirForce = 60f;

		// Easing exponents of the canopy animation while m_open is set and while it
		// is not.
		private const float OpenPhaseEasing = 3f;

		private const float ClosedPhaseEasing = 6f;

		// Narrowest width of the canopy.
		private const float MinScale = 0.4f;

		// The canopy moves down by this much per unit it is stretched.
		private const float StretchDrop = 0.45f;

		// While m_open is not set the umbrella pulls back with this share of its force.
		private const float ClosedPhaseForceFactor = 0.2f;

		// Power beyond one engine's worth grows the force less than linearly.
		private const float PowerExponent = 0.75f;

		// Phases per second for each unit of power.
		private const float PhasesPerSecondPerPower = 7f;

		// A powered canopy opens a little wider.
		private const float PoweredMaxScale = 1.1f;

		// Seconds per phase until InitializeEngine sets it from the power.
		private const float DefaultMoveTime = 0.25f;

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
			m_closedPosition = ClosedHeight * Vector3.up;
			m_closedPosition.z = m_visualization.transform.localPosition.z;
			m_openPosition = OpenHeight * Vector3.up;
			m_openPosition.z = m_visualization.transform.localPosition.z;
		}

		public override void InitializeEngine()
		{
			float powerFactor = contraption.GetEnginePowerFactor(this);
			m_hasPower = (powerFactor > 0f);
			if (powerFactor > 1f)
			{
				powerFactor = FloatMath.Pow(powerFactor, PowerExponent);
			}
			if (contraption.HasComponentEngine(ConnectedComponent))
			{
				m_openPosition = OpenHeight * Vector3.up;
				m_openPosition.z = m_visualization.transform.localPosition.z;
				float moveSpeed = PhasesPerSecondPerPower * powerFactor;
				m_moveTime = 1f / moveSpeed;
				m_maxScale = PoweredMaxScale;
			}
			else
			{
				m_openPosition = OpenHeight * Vector3.up;
				m_openPosition.z = m_visualization.transform.localPosition.z;
				float moveSpeed = PhasesPerSecondPerPower * powerFactor;
				m_moveTime = 1f / moveSpeed;
				m_maxScale = PoweredMaxScale;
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
				openProgress = FloatMath.Pow(openProgress, OpenPhaseEasing);
				scale.x = openProgress * MinScale + (1f - openProgress) * m_maxScale;
				scale.y = openProgress * 2f + (1f - openProgress) * 1f;
				visualizationPosition.y -= StretchDrop * (scale.y - 1f);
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
				Vector3 forcePosition = transform.position + AirForceOffset * transform.up;
				Vector3 airVelocity = CachedRigidbody.linearVelocity - WindVelocity;
				WindVelocity = Vector3.zero;
				float airflowDot = Vector3.Dot(transform.up, airVelocity.normalized);
				float axialSpeed = (airflowDot * airVelocity).magnitude;
				float crossSign = Mathf.Sign(Vector3.Cross(airVelocity, transform.right).z);
				float liftForce = crossSign * 1f * axialSpeed * axialSpeed;
				if (Mathf.Abs(liftForce) > MaxAirForce)
				{
					liftForce = MaxAirForce * Mathf.Sign(liftForce);
				}
				Vector3 forceDirection = transform.up;
				CachedRigidbody.AddForceAtPosition(liftForce * forceDirection, forcePosition, ForceMode.Force);
				airflowDot = Vector3.Dot(transform.right, airVelocity.normalized);
				axialSpeed = (airflowDot * airVelocity).magnitude;
				crossSign = Mathf.Sign(Vector3.Cross(transform.up, airVelocity).z);
				liftForce = crossSign * 0.5f * axialSpeed * axialSpeed;
				if (Mathf.Abs(liftForce) > MaxAirForce)
				{
					liftForce = MaxAirForce * Mathf.Sign(liftForce);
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
					openProgress = FloatMath.Pow(openProgress, OpenPhaseEasing);
					visualizationScale.x = openProgress * MinScale + (1f - openProgress) * m_maxScale;
					visualizationScale.y = openProgress * 2f + (1f - openProgress) * 1f;
					visualizationPosition.y -= StretchDrop * (visualizationScale.y - 1f);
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
					closeProgress = FloatMath.Pow(closeProgress, ClosedPhaseEasing);
					closedVisualizationScale.x = closeProgress * m_maxScale + (1f - closeProgress) * MinScale;
					closedVisualizationScale.y = closeProgress * 1f + (1f - closeProgress) * 2f;
					closedVisualizationPosition.y -= StretchDrop * (closedVisualizationScale.y - 1f);
					m_visualization.transform.localScale = closedVisualizationScale;
					m_visualization.transform.localPosition = closedVisualizationPosition;
					float closeForce = -ClosedPhaseForceFactor * m_maximumForce;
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

		private float m_moveTime = DefaultMoveTime;

		private Vector3 m_closedPosition;

		private Vector3 m_openPosition;

		private bool m_hasPower;

		private float m_maxScale = 1f;
	}
}
