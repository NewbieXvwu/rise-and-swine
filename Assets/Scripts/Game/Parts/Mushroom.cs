using System;
using RiseAndSwine.Presentation;

namespace RiseAndSwine.Parts
{
	public class Mushroom : PointLight
	{
		public override void Awake()
		{
			activeSprite.SetActive(activated);
			inactiveSprite.SetActive(!activated);
			lightSource = GetComponent<PointLightSource>();
			lightSource.isEnabled = activated;
		}

		public override bool HasOnOffToggle()
		{
			return false;
		}

		public override bool CanBeEnabled()
		{
			return false;
		}

		public override bool IsEnabled()
		{
			return false;
		}

		public override void PostInitialize()
		{
			activated = true;
			activeSprite.SetActive(activated);
			inactiveSprite.SetActive(!activated);
			lightSource.isEnabled = activated;
			base.PostInitialize();
		}

		protected override void OnTouch()
		{
		}
	}
}
