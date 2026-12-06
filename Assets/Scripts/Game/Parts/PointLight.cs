using System;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class PointLight : BasePart
	{
		public override void Awake()
		{
			base.Awake();
			activeSprite.SetActive(activated);
			inactiveSprite.SetActive(!activated);
			lightSource = GetComponent<PointLightSource>();
		}

		public override bool CanBeEnabled()
		{
			return true;
		}

		public override bool HasOnOffToggle()
		{
			return true;
		}

		public override bool IsEnabled()
		{
			return activated;
		}

		public override bool IsIntegralPart()
		{
			return false;
		}

		public override bool CanBeEnclosed()
		{
			return true;
		}

		public override void OnDetach()
		{
			base.OnDetach();
		}

		protected override void OnTouch()
		{
			activated = !activated;
			activeSprite.SetActive(activated);
			inactiveSprite.SetActive(!activated);
			if (lightSource)
			{
				lightSource.isEnabled = activated;
			}
			if (CachedRigidbody)
			{
				CachedRigidbody.WakeUp();
			}
		}

		public GameObject activeSprite;

		public GameObject inactiveSprite;

		protected bool activated;

		protected PointLightSource lightSource;
	}
}
