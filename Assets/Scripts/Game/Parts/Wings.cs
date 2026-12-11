using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class Wings : BasePart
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

		protected override void OnFlipped()
		{
			Transform wingSprite = base.transform.Find("WingSprite");
			if (wingSprite)
			{
				wingSprite.localPosition = new Vector3(wingSprite.localPosition.x, wingSprite.localPosition.y, -wingSprite.localPosition.z);
			}
			else
			{
				Debug.LogError("Wings: no WingSprite child", this);
			}
		}

		public override void ChangeVisualConnections()
		{
			bool canConnectUp = contraption.CanConnectTo(this, BasePart.Direction.Up) || contraption.CanConnectTo(this, BasePart.Direction.Left) || contraption.CanConnectTo(this, BasePart.Direction.Right);
			bool canConnectDown = contraption.CanConnectTo(this, BasePart.Direction.Down) || contraption.CanConnectTo(this, BasePart.Direction.Left) || contraption.CanConnectTo(this, BasePart.Direction.Right);
			bool showTopFrame = canConnectUp;
			bool showBottomFrame = canConnectDown || !canConnectUp;
			transform.Find("TopFrameSprite").gameObject.SetActive(showTopFrame);
			transform.Find("BottomFrameSprite").gameObject.SetActive(showBottomFrame);
			Vector3 center = GetComponent<BoxCollider>().center;
			Vector3 size = GetComponent<BoxCollider>().size;
			if (!showBottomFrame)
			{
				GetComponent<BoxCollider>().center = new Vector3(center.x, 0.05f, center.z);
				GetComponent<BoxCollider>().size = new Vector3(size.x, 0.3f, size.z);
			}
			else
			{
				GetComponent<BoxCollider>().center = new Vector3(center.x, -0.15f, center.z);
				GetComponent<BoxCollider>().size = new Vector3(size.x, 0.6f, size.z);
			}
		}

		private void Start()
		{
			liftCoefficients.AddPoint(-180f, 0f);
			liftCoefficients.AddPoint(-135f, -0.2f);
			liftCoefficients.AddPoint(-90f, 0f);
			liftCoefficients.AddPoint(-45f, -0.2f);
			liftCoefficients.AddPoint(-10f, 0f);
			liftCoefficients.AddPoint(10f, 1.5f);
			liftCoefficients.AddPoint(15f, 1.75f);
			liftCoefficients.AddPoint(19f, 0.8f);
			liftCoefficients.AddPoint(22f, 0.1f);
			liftCoefficients.AddPoint(45f, 0.2f);
			liftCoefficients.AddPoint(90f, 0f);
			liftCoefficients.AddPoint(135f, -0.2f);
			liftCoefficients.AddPoint(180f, 0f);
		}

		public override void EnsureRigidbody()
		{
			if (CachedRigidbody == null)
			{
				CachedRigidbody = gameObject.AddComponent<Rigidbody>();
			}
			CachedRigidbody.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY;
			CachedRigidbody.mass = m_mass;
			CachedRigidbody.linearDamping = 1f;
			const float wingAngularDamping = 0.2f;
			CachedRigidbody.angularDamping = wingAngularDamping;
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
			float attackSign = liftSign * Mathf.Sign(Vector3.Cross(airVelocity, wingDirection).z);
			float attackAngle = attackSign * Vector3.Angle(airVelocity, wingDirection);
			float liftCoefficient = liftCoefficients.Get(attackAngle);
			Vector3 liftDirection = Vector3.Cross(transform.forward, airVelocity.normalized);
			Vector3 liftForce = liftConstant * airVelocity.sqrMagnitude * liftCoefficient * liftDirection;
			const float maxLiftForce = 100f;
			liftForce = Vector3.ClampMagnitude(liftForce, maxLiftForce);
			CachedRigidbody.AddForce(liftForce, ForceMode.Force);
		}

		public float liftConstant = 0.8f;

		public float dragConstant = 0.8f;

		private ResponseCurve liftCoefficients = new ResponseCurve();
	}
}
