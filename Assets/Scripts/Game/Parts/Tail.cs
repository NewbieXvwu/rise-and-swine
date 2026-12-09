using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class Tail : BasePart
	{
		// Points of the lift coefficient curve, against the angle of attack in degrees.
		private const float HalfTurn = 180f;

		private const float ReverseStallAngle = 135f;

		private const float RightAngle = 90f;

		private const float StallAngle = 45f;

		private const float SmallAngle = 10f;

		private const float PeakLift = 1.5f;

		// Position Z and rotation X and Y frozen: the tail moves in the level's plane.
		private const RigidbodyConstraints PlanarConstraints = (RigidbodyConstraints)56;

		private const float AngularDamping = 0.2f;

		// The wing direction is turned by this share of how far the tail is from its
		// rest angle.
		private const float WingTrim = 0.4f;

		private const float WingRestAngle = 30f;

		private const float MaxLiftForce = 100f;

		public override bool ValidatePart()
		{
			if (!WPFMonoBehaviour.levelManager.RequireConnectedContraption)
			{
				return true;
			}
			List<BasePart> neighbours = contraption.FindNeighbours(m_coordX, m_coordY);
			int connectedCount = 0;
			foreach (BasePart neighbour in neighbours)
			{
				if (neighbour.IsPartOfChassis())
				{
					connectedCount++;
				}
			}
			return connectedCount >= 1;
		}

		private void Start()
		{
			liftCoefficients.AddPoint(-HalfTurn, 0f);
			liftCoefficients.AddPoint(-ReverseStallAngle, -PeakLift);
			liftCoefficients.AddPoint(-RightAngle, 0f);
			liftCoefficients.AddPoint(-StallAngle, -PeakLift);
			liftCoefficients.AddPoint(-SmallAngle, 0f);
			liftCoefficients.AddPoint(SmallAngle, 1f);
			liftCoefficients.AddPoint(StallAngle, PeakLift);
			liftCoefficients.AddPoint(RightAngle, 0f);
			liftCoefficients.AddPoint(ReverseStallAngle, -PeakLift);
			liftCoefficients.AddPoint(HalfTurn, 0f);
		}

		public override void EnsureRigidbody()
		{
			if (CachedRigidbody == null)
			{
				CachedRigidbody = gameObject.AddComponent<Rigidbody>();
			}
			CachedRigidbody.constraints = PlanarConstraints;
			CachedRigidbody.mass = m_mass;
			CachedRigidbody.linearDamping = 1f;
			CachedRigidbody.angularDamping = AngularDamping;
			CachedRigidbody.interpolation = GraphicsOptions.ContraptionInterpolation;
		}

		public void FixedUpdate()
		{
			if (!contraption || !contraption.IsRunning)
			{
				return;
			}
			Vector3 airVelocity = CachedRigidbody.linearVelocity - WindVelocity;
			WindVelocity = Vector3.zero;
			Vector3 wingDirection = transform.right;
			float liftSign = (!IsFlipped()) ? 1f : -1f;
			float wingAngle = Vector3.Angle(new Vector3(liftSign, 0f, 0f), wingDirection);
			float angleSign = Mathf.Sign(Vector3.Cross(new Vector3(1f, 0f, 0f), wingDirection).z);
			wingAngle = angleSign * wingAngle;
			float angle = WingTrim * (wingAngle - WingRestAngle);
			wingDirection = Quaternion.AngleAxis(angle, transform.forward) * wingDirection;
			float attackSign = liftSign * Mathf.Sign(Vector3.Cross(airVelocity, wingDirection).z);
			float attackAngle = attackSign * Vector3.Angle(airVelocity, wingDirection);
			float liftCoefficient = liftCoefficients.Get(attackAngle);
			Vector3 liftDirection = Vector3.Cross(transform.forward, airVelocity.normalized);
			Vector3 liftForce = liftConstant * airVelocity.sqrMagnitude * liftCoefficient * liftDirection;
			liftForce = Vector3.ClampMagnitude(liftForce, MaxLiftForce);
			CachedRigidbody.AddForce(liftForce, ForceMode.Force);
		}

		public float liftConstant;

		private ResponseCurve liftCoefficients = new ResponseCurve();
	}
}
