using System;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>
	/// The single-precision math functions as the shipped IL2CPP player computes
	/// them, on every scripting backend. Game code calls these instead of the
	/// Mathf and MathF functions of the same names (tools/namecheck/FloatMathChecks.cs).
	///
	/// IL2CPP compiles a call to UnityEngine.Mathf.Sin, Cos, Tan, Asin, Acos, Atan,
	/// Atan2, Pow, Exp, Log or Log10 into the C float function (sinf, ..., powf,
	/// expf); the table is in Unity.IL2CPP.dll. Mono and CoreCLR run Mathf's own
	/// body, (float)Math.X((double)x), which for some inputs differs in the last
	/// bit, and a wheel's wobble or a rope's stretch was enough to change whole
	/// replays (.agents/notes/proposed/architecture/2026-12-05-desktop-scripting-backend.md).
	/// On CoreCLR MathF calls the same C float functions. Mono keeps Mathf: the
	/// Editor's replay baselines were recorded with it.
	/// </summary>
	public static class FloatMath
	{
		// Not AggressiveInlining: IL2CPP would then inline these into the caller's
		// C++, where clang could fold or simplify a call with constant arguments
		// differently from the call it was measured with (a plain powf call).
		public static float Sin(float f) =>
#if ENABLE_CORECLR
			MathF.Sin(f);
#else
			Mathf.Sin(f);
#endif

		public static float Cos(float f) =>
#if ENABLE_CORECLR
			MathF.Cos(f);
#else
			Mathf.Cos(f);
#endif

		public static float Tan(float f) =>
#if ENABLE_CORECLR
			MathF.Tan(f);
#else
			Mathf.Tan(f);
#endif

		public static float Asin(float f) =>
#if ENABLE_CORECLR
			MathF.Asin(f);
#else
			Mathf.Asin(f);
#endif

		public static float Acos(float f) =>
#if ENABLE_CORECLR
			MathF.Acos(f);
#else
			Mathf.Acos(f);
#endif

		public static float Atan(float f) =>
#if ENABLE_CORECLR
			MathF.Atan(f);
#else
			Mathf.Atan(f);
#endif

		public static float Atan2(float y, float x) =>
#if ENABLE_CORECLR
			MathF.Atan2(y, x);
#else
			Mathf.Atan2(y, x);
#endif

		// IL2CPP compiled Mathf.Pow with a constant exponent of 0.5, 1 or 2 as
		// sqrtf, x or x * x (clang simplifies powf there), which this call no
		// longer sees; write those as Mathf.Sqrt(x), x and x * x.
		public static float Pow(float f, float p) =>
#if ENABLE_CORECLR
			MathF.Pow(f, p);
#else
			Mathf.Pow(f, p);
#endif

		public static float Exp(float f) =>
#if ENABLE_CORECLR
			MathF.Exp(f);
#else
			Mathf.Exp(f);
#endif

		public static float Log(float f) =>
#if ENABLE_CORECLR
			MathF.Log(f);
#else
			Mathf.Log(f);
#endif

		public static float Log10(float f) =>
#if ENABLE_CORECLR
			MathF.Log10(f);
#else
			Mathf.Log10(f);
#endif
	}
}
