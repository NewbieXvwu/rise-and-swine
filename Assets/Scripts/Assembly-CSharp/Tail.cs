using System;
using System.Collections.Generic;
using UnityEngine;

public class Tail : BasePart
{
	public override bool ValidatePart()
	{
		if (!WPFMonoBehaviour.levelManager.RequireConnectedContraption)
		{
			return true;
		}
		List<BasePart> list = contraption.FindNeighbours(m_coordX, m_coordY);
		int num = 0;
		foreach (BasePart basePart in list)
		{
			if (basePart.IsPartOfChassis())
			{
				num++;
			}
		}
		return num >= 1;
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
		Vector3 vector = CachedRigidbody.linearVelocity - WindVelocity;
		WindVelocity = Vector3.zero;
		Vector3 vector2 = transform.right;
		float num = (!IsFlipped()) ? 1f : -1f;
		float num2 = Vector3.Angle(new Vector3(num, 0f, 0f), vector2);
		float num3 = Mathf.Sign(Vector3.Cross(new Vector3(1f, 0f, 0f), vector2).z);
		num2 = num3 * num2;
		float angle = 0.4f * (num2 - 30f);
		vector2 = Quaternion.AngleAxis(angle, transform.forward) * vector2;
		float num4 = num * Mathf.Sign(Vector3.Cross(vector, vector2).z);
		float x = num4 * Vector3.Angle(vector, vector2);
		float num5 = liftCoefficients.Get(x);
		Vector3 a = Vector3.Cross(transform.forward, vector.normalized);
		Vector3 vector3 = liftConstant * vector.sqrMagnitude * num5 * a;
		vector3 = Vector3.ClampMagnitude(vector3, 100f);
		CachedRigidbody.AddForce(vector3, ForceMode.Force);
	}

	public float liftConstant;

	private ResponseCurve liftCoefficients = new ResponseCurve();
}
