using System;

namespace RiseAndSwine.SpineBake
{
	internal static class SpineCompactMath
	{
		// A sine table of SinCount entries over a full turn, as in Spine's MathUtils.
		private const int SinCount = 16384;

		private const int SinMask = SinCount - 1;

		private const float RadiansToIndex = 2607.59448f;

		private const float DegreesToIndex = 45.5111122f;

		// Pi and its multiples, rounded to float.
		private const float HalfPi = 1.57079637f;

		private const float Pi = 3.14159274f;

		private const float TwoPi = 6.28318548f;

		private const float DegreesToRadians = 0.0174532924f;

		// Quarter turn in degrees, the phase shift from sine to cosine.
		private const float QuarterTurnDegrees = 90f;

		// The table entries at 0, 90, 180 and 270 degrees are overwritten with exact
		// values, so that right angles give exact results.
		private const int ExactAngleStep = 90;

		private const int FullTurnDegrees = 360;

		// Coefficient of the rational approximation of atan used by Spine's Atan2.
		private const float AtanCoefficient = 0.28f;

		private static readonly float[] s_sine = new float[SinCount];

		static SpineCompactMath()
		{
			for (int index = 0; index < SinCount; index++)
			{
				s_sine[index] = (float)Math.Sin(((float)index + 0.5f) / SinCount * TwoPi);
			}
			for (int degrees = 0; degrees < FullTurnDegrees; degrees += ExactAngleStep)
			{
				s_sine[(int)((float)degrees * DegreesToIndex) & SinMask] = (float)Math.Sin((float)degrees * DegreesToRadians);
			}
		}

		public static float Sin(float radians) => s_sine[(int)(radians * RadiansToIndex) & SinMask];

		public static float Cos(float radians) => s_sine[(int)((radians + HalfPi) * RadiansToIndex) & SinMask];

		public static float SinDeg(float degrees) => s_sine[(int)(degrees * DegreesToIndex) & SinMask];

		public static float CosDeg(float degrees) => s_sine[(int)((degrees + QuarterTurnDegrees) * DegreesToIndex) & SinMask];

		public static float Atan2(float y, float x)
		{
			if (x == 0f)
			{
				if (y > 0f) return HalfPi;
				if (y == 0f) return 0f;
				return -HalfPi;
			}
			float ratio = y / x;
			if (Math.Abs(ratio) >= 1f)
			{
				float angle = HalfPi - ratio / (ratio * ratio + AtanCoefficient);
				return y >= 0f ? angle : angle - Pi;
			}
			float result = ratio / (1f + AtanCoefficient * ratio * ratio);
			return x < 0f ? result + (y >= 0f ? Pi : -Pi) : result;
		}
	}
}
