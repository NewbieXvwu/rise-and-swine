using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class Tail : BasePart
	{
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
			liftCoefficients.AddPoint(-180f, 0f);
			liftCoefficients.AddPoint(-135f, -1.5f);
			liftCoefficients.AddPoint(-90f, 0f);
			liftCoefficients.AddPoint(-45f, -1.5f);
			liftCoefficients.AddPoint(-10f, 0f);
			liftCoefficients.AddPoint(10f, 1f);
			liftCoefficients.AddPoint(45f, 1.5f);
			liftCoefficients.AddPoint(90f, 0f);
			liftCoefficients.AddPoint(135f, -1.5f);
			liftCoefficients.AddPoint(180f, 0f);
		}

		public override void EnsureRigidbody()
		{
			if (CachedRigidbody == null)
			{
				CachedRigidbody = gameObject.AddComponent<Rigidbody>();
			}
			CachedRigidbody.constraints = (RigidbodyConstraints)56;
			CachedRigidbody.mass = m_mass;
			CachedRigidbody.linearDamping = 1f;
			CachedRigidbody.angularDamping = 0.2f;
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
			float angle = 0.4f * (wingAngle - 30f);
			wingDirection = Quaternion.AngleAxis(angle, transform.forward) * wingDirection;
			float attackSign = liftSign * Mathf.Sign(Vector3.Cross(airVelocity, wingDirection).z);
			float attackAngle = attackSign * Vector3.Angle(airVelocity, wingDirection);
			float liftCoefficient = liftCoefficients.Get(attackAngle);
			Vector3 liftDirection = Vector3.Cross(transform.forward, airVelocity.normalized);
			Vector3 liftForce = liftConstant * airVelocity.sqrMagnitude * liftCoefficient * liftDirection;
			liftForce = Vector3.ClampMagnitude(liftForce, 100f);
			CachedRigidbody.AddForce(liftForce, ForceMode.Force);
		}

		public float liftConstant;

		private ResponseCurve liftCoefficients = new ResponseCurve();
	}
}
