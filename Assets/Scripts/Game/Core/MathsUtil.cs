using UnityEngine;

namespace RiseAndSwine.Core
{
	public static class MathsUtil
	{
		// Coefficients of the Catmull-Rom basis (times two) for the two inner
		// control points: b weighs 3i^3 - 5i^2 + 2, c weighs -3i^3 + 4i^2 + i.
		private const float InnerCubicCoefficient = 3f;

		private const float SecondPointSquareCoefficient = 5f;

		private const float ThirdPointSquareCoefficient = 4f;

		public static float CatmullRomInterpolate(float a, float b, float c, float d, float i)
		{
			return a * ((-i + 2f) * i - 1f) * i * 0.5f + b * ((InnerCubicCoefficient * i - SecondPointSquareCoefficient) * i * i + 2f) * 0.5f + c * ((-InnerCubicCoefficient * i + ThirdPointSquareCoefficient) * i + 1f) * i * 0.5f + d * ((i - 1f) * i * i) * 0.5f;
		}

		public static Vector3 CatmullRomInterpolate(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float i)
		{
			return new Vector3(MathsUtil.CatmullRomInterpolate(a.x, b.x, c.x, d.x, i), MathsUtil.CatmullRomInterpolate(a.y, b.y, c.y, d.y, i), MathsUtil.CatmullRomInterpolate(a.z, b.z, c.z, d.z, i));
		}

		public static float EasingInQuad(float t, float b, float c, float d)
		{
			t /= d;
			return c * t * t + b;
		}

		public static float EasingOutQuad(float t, float b, float c, float d)
		{
			t /= d;
			return -c * t * (t - 2f) + b;
		}

		public static float EaseInOutQuad(float t, float b, float c, float d)
		{
			t /= d / 2f;
			if (t < 1f)
			{
				return c / 2f * t * t + b;
			}
			t -= 1f;
			return -c / 2f * (t * (t - 2f) - 1f) + b;
		}
	}
}
