using RiseAndSwine.Presentation;

namespace RiseAndSwine.Parts
{
	public class AlienPointLight : PointLight
	{
		private void OnDestroy()
		{
			if (LightManager.Instance && LightManager.Instance.NightVisionOn)
			{
				LightManager.Instance.ToggleNightVision();
			}
		}

		protected override void OnTouch()
		{
			base.OnTouch();
			if (!contraption.HasNightVision && LightManager.Instance != null && (activated ^ LightManager.Instance.NightVisionOn))
			{
				LightManager.Instance.ToggleNightVision();
			}
		}
	}
}
