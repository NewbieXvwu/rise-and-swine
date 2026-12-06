using System;

namespace RiseAndSwine.SpineBake
{
	internal static class SpineCompactMath
	{
		private const int SinCount = 16384;
		private const int SinMask = SinCount - 1;
		private const float RadiansToIndex = 2607.59448f;
		private const float DegreesToIndex = 45.5111122f;
		private static readonly float[] s_sine = new float[SinCount];

		static SpineCompactMath()
		{
			for (int index = 0; index < SinCount; index++)
			{
				s_sine[index] = (float)Math.Sin(((float)index + 0.5f) / SinCount * 6.28318548f);
			}
			for (int degrees = 0; degrees < 360; degrees += 90)
			{
				s_sine[(int)((float)degrees * DegreesToIndex) & SinMask] = (float)Math.Sin((float)degrees * 0.0174532924f);
			}
		}

		public static float Sin(float radians) => s_sine[(int)(radians * RadiansToIndex) & SinMask];

		public static float Cos(float radians) => s_sine[(int)((radians + 1.57079637f) * RadiansToIndex) & SinMask];

		public static float SinDeg(float degrees) => s_sine[(int)(degrees * DegreesToIndex) & SinMask];

		public static float CosDeg(float degrees) => s_sine[(int)((degrees + 90f) * DegreesToIndex) & SinMask];

		public static float Atan2(float y, float x)
		{
			if (x == 0f)
			{
				if (y > 0f) return 1.57079637f;
				if (y == 0f) return 0f;
				return -1.57079637f;
			}
			float ratio = y / x;
			if (Math.Abs(ratio) >= 1f)
			{
				float angle = 1.57079637f - ratio / (ratio * ratio + 0.28f);
				return y >= 0f ? angle : angle - 3.14159274f;
			}
			float result = ratio / (1f + 0.28f * ratio * ratio);
			return x < 0f ? result + (y >= 0f ? 3.14159274f : -3.14159274f) : result;
		}
	}
}
