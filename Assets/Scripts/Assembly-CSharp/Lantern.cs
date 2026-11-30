using System;
using UnityEngine;

public class Lantern : PointLight
{
	public override void Awake()
	{
		base.Awake();
		PointLightSource lightSource = this.lightSource;
		lightSource.onLightTurnOff = (Action)Delegate.Combine(lightSource.onLightTurnOff, new Action(OnLightOff));
		PointLightSource lightSource2 = this.lightSource;
		lightSource2.onLightTurnOn = (Action)Delegate.Combine(lightSource2.onLightTurnOn, new Action(OnLightOn));
	}

	private void OnDestroy()
	{
		if (this.lightSource == null)
		{
			return;
		}
		PointLightSource lightSource = this.lightSource;
		lightSource.onLightTurnOff = (Action)Delegate.Remove(lightSource.onLightTurnOff, new Action(OnLightOff));
		PointLightSource lightSource2 = this.lightSource;
		lightSource2.onLightTurnOn = (Action)Delegate.Remove(lightSource2.onLightTurnOn, new Action(OnLightOn));
	}

	private void OnLightOff()
	{
		enableFlicker = false;
	}

	private void OnLightOn()
	{
		enableFlicker = true;
		originalSize = lightSource.size;
		if (lightTransform == null)
		{
			lightTransform = lightSource.lightTransform;
		}
		if (lightCollider == null)
		{
			lightCollider = base.GetComponentInChildren<SphereCollider>();
		}
	}

	private void Update()
	{
		if (!enableFlicker || lightTransform == null)
		{
			return;
		}
		float num = Mathf.Sin(Time.realtimeSinceStartup * mainSinSpeed) * Mathf.Sin(Time.realtimeSinceStartup * subSinSpeed) * flicker;
		lightTransform.localScale = new Vector3(originalSize + num, originalSize + num, lightTransform.localScale.z);
		lightCollider.radius = originalSize + num;
	}

	[SerializeField]
	private float mainSinSpeed;

	[SerializeField]
	private float subSinSpeed;

	[SerializeField]
	private float flicker;

	private float originalSize;

	private bool enableFlicker;

	private Transform lightTransform;

	private SphereCollider lightCollider;
}
