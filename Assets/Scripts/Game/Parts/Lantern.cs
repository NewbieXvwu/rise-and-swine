using System;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class Lantern : PointLight
	{
		public override void Awake()
		{
			base.Awake();
			PointLightSource lightSource = this.lightSource;
			lightSource.onLightTurnOff += new Action(OnLightOff);
			PointLightSource lightSource2 = this.lightSource;
			lightSource2.onLightTurnOn += new Action(OnLightOn);
		}

		private void OnDestroy()
		{
			if (this.lightSource == null)
			{
				return;
			}
			PointLightSource lightSource = this.lightSource;
			lightSource.onLightTurnOff -= new Action(OnLightOff);
			PointLightSource lightSource2 = this.lightSource;
			lightSource2.onLightTurnOn -= new Action(OnLightOn);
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
				lightCollider = GetComponentInChildren<SphereCollider>();
			}
		}

		private void Update()
		{
			if (!enableFlicker || lightTransform == null)
			{
				return;
			}
			float num = RiseAndSwine.Core.FloatMath.Sin(Time.realtimeSinceStartup * mainSinSpeed) * RiseAndSwine.Core.FloatMath.Sin(Time.realtimeSinceStartup * subSinSpeed) * flicker;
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
}
