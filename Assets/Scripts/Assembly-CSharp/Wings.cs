using System;
using System.Collections.Generic;
using UnityEngine;

public class Wings : BasePart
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

	protected override void OnFlipped()
	{
		Transform transform = base.transform.Find("WingSprite");
		if (transform)
		{
			transform.localPosition = new Vector3(transform.localPosition.x, transform.localPosition.y, -transform.localPosition.z);
		}
	}

	public override void ChangeVisualConnections()
	{
		bool flag = contraption.CanConnectTo(this, BasePart.Direction.Up) || contraption.CanConnectTo(this, BasePart.Direction.Left) || contraption.CanConnectTo(this, BasePart.Direction.Right);
		bool flag2 = contraption.CanConnectTo(this, BasePart.Direction.Down) || contraption.CanConnectTo(this, BasePart.Direction.Left) || contraption.CanConnectTo(this, BasePart.Direction.Right);
		bool active = flag;
		bool flag3 = flag2 || !flag;
		transform.Find("TopFrameSprite").gameObject.SetActive(active);
		transform.Find("BottomFrameSprite").gameObject.SetActive(flag3);
		Vector3 center = GetComponent<BoxCollider>().center;
		Vector3 size = GetComponent<BoxCollider>().size;
		if (!flag3)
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
		Vector3 right = transform.right;
		float num = (!IsFlipped()) ? 1f : -1f;
		float num2 = num * Mathf.Sign(Vector3.Cross(vector, right).z);
		float x = num2 * Vector3.Angle(vector, right);
		float num3 = liftCoefficients.Get(x);
		Vector3 a = Vector3.Cross(transform.forward, vector.normalized);
		Vector3 vector2 = liftConstant * vector.sqrMagnitude * num3 * a;
		vector2 = Vector3.ClampMagnitude(vector2, 100f);
		CachedRigidbody.AddForce(vector2, ForceMode.Force);
	}

	public float liftConstant = 0.8f;

	public float dragConstant = 0.8f;

	private ResponseCurve liftCoefficients = new ResponseCurve();
}
