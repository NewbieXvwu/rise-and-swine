using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	// Physical pixels per logical point, for input thresholds that were written in
	// raw pixels on 1x screens (pan dead zones, double-click tolerance). On a 2x
	// Retina display those constants would otherwise be half as large as intended.
	public static class DisplayMetrics
	{
		// Logical points per inch the desktop OS lays out at: 96 on Windows and Linux,
		// about 110 on macOS screens.
		private const float DefaultPointsPerInch = 96f;

		private const float MacPointsPerInch = 110f;

		// No display goes beyond 4x; caps a bogus Screen.dpi.
		private const float MaxPixelsPerPoint = 4f;

		public static float PixelsPerPoint
		{
			get
			{
				if (!DeviceInfo.IsDesktop)
				{
					// Touch thresholds were tuned on the original mobile builds; keep them.
					return 1f;
				}
				float backingScale = TrackpadInput.BackingScale;
				if (backingScale > 0f)
				{
					return backingScale;
				}
				float dpi = Screen.dpi;
				if (dpi <= 0f)
				{
					return 1f;
				}
				RuntimePlatform platform = Application.platform;
				float pointsPerInch = (platform != RuntimePlatform.OSXPlayer && platform != RuntimePlatform.OSXEditor) ? DefaultPointsPerInch : MacPointsPerInch;
				return Mathf.Clamp(dpi / pointsPerInch, 1f, MaxPixelsPerPoint);
			}
		}

		public static float Scale(float logicalPixels)
		{
			return logicalPixels * DisplayMetrics.PixelsPerPoint;
		}
	}
}
