using System;
using System.Runtime.CompilerServices;
using UnityEngine;
#if UNITY_EDITOR || RS_PLAYER_REPLAY
using System.Globalization;
using System.IO;
using System.Text;
#endif

namespace RiseAndSwine.Core
{
	/// <summary>
	/// DIAGNOSTIC (diag/coreclr-mathf-divergence): the single-precision math the
	/// shipped IL2CPP player computes, on every backend.
	///
	/// IL2CPP compiles a call to UnityEngine.Mathf.Sin/Cos/Tan/Asin/Acos/Atan/
	/// Atan2/Pow/Exp/Log/Log10 into the C float function (sinf, ..., powf, expf),
	/// from the intrinsic table in Unity.IL2CPP.dll. Mono and CoreCLR run the
	/// managed body instead, (float)Math.X((double)x), which rounds once more and
	/// differs from the float function in the last bit for some inputs. On
	/// CoreCLR, MathF.X calls the same C float function as IL2CPP.
	///
	/// With PHYSICS_REPLAY_TRACE set, every call whose three candidate results
	/// (Mathf, MathF, the double function rounded to float) are not the same bits
	/// is logged with its call site, so a trace shows which call made the
	/// backends diverge.
	/// </summary>
	public static class FloatMath
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static float Pick(float mathf, float mathF) =>
#if ENABLE_CORECLR
			mathF;
#else
			mathf;
#endif

		public static float Sin(float f, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
			Check("Sin", f, 0f, Mathf.Sin(f), MathF.Sin(f), (float)Math.Sin(f), file, line);

		public static float Cos(float f, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
			Check("Cos", f, 0f, Mathf.Cos(f), MathF.Cos(f), (float)Math.Cos(f), file, line);

		public static float Tan(float f, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
			Check("Tan", f, 0f, Mathf.Tan(f), MathF.Tan(f), (float)Math.Tan(f), file, line);

		public static float Asin(float f, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
			Check("Asin", f, 0f, Mathf.Asin(f), MathF.Asin(f), (float)Math.Asin(f), file, line);

		public static float Acos(float f, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
			Check("Acos", f, 0f, Mathf.Acos(f), MathF.Acos(f), (float)Math.Acos(f), file, line);

		public static float Atan(float f, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
			Check("Atan", f, 0f, Mathf.Atan(f), MathF.Atan(f), (float)Math.Atan(f), file, line);

		public static float Atan2(float y, float x, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
			Check("Atan2", y, x, Mathf.Atan2(y, x), MathF.Atan2(y, x), (float)Math.Atan2(y, x), file, line);

		public static float Pow(float f, float p, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
			Check("Pow", f, p, Mathf.Pow(f, p), MathF.Pow(f, p), (float)Math.Pow(f, p), file, line);

		public static float Exp(float f, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
			Check("Exp", f, 0f, Mathf.Exp(f), MathF.Exp(f), (float)Math.Exp(f), file, line);

		public static float Log(float f, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
			Check("Log", f, 0f, Mathf.Log(f), MathF.Log(f), (float)Math.Log(f), file, line);

		public static float Log10(float f, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
			Check("Log10", f, 0f, Mathf.Log10(f), MathF.Log10(f), (float)Math.Log10(f), file, line);

		private static float Check(string name, float a, float b, float mathf, float mathF, float wide, string file, int line)
		{
			float result = Pick(mathf, mathF);
#if UNITY_EDITOR || RS_PLAYER_REPLAY
			if (s_log != null && (Bits(mathf) != Bits(mathF) || Bits(mathF) != Bits(wide)))
			{
				if (s_lines++ < MaxLines)
				{
					s_log.Append(name).Append('\t').Append(Path.GetFileName(file)).Append(':').Append(line.ToString(CultureInfo.InvariantCulture))
						.Append("\targs=").Append(Hex(a)).Append(',').Append(Hex(b))
						.Append("\tMathf=").Append(Hex(mathf)).Append("\tMathF=").Append(Hex(mathF)).Append("\tdouble=").Append(Hex(wide))
						.Append("\tused=").Append(Hex(result)).Append('\n');
				}
			}
#endif
			return result;
		}

#if UNITY_EDITOR || RS_PLAYER_REPLAY
		private const int MaxLines = 200000;

		// Collected from the start of the process when PHYSICS_REPLAY_TRACE is set,
		// so calls made while a level loads are logged too.
		private static StringBuilder s_log = string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PHYSICS_REPLAY_TRACE")) ? null : new StringBuilder();

		private static string s_path;

		private static int s_lines;

		private static uint Bits(float value) => BitConverter.ToUInt32(BitConverter.GetBytes(value), 0);

		private static string Hex(float value) => Bits(value).ToString("x8", CultureInfo.InvariantCulture);

		// Starts the log of a replay attempt (its trace path plus ".math.tsv"),
		// writing the calls made before it as step 0.
		public static void StartDiagnostics(string tracePath)
		{
			if (s_log == null || tracePath == null)
			{
				return;
			}
			s_path = tracePath + ".math.tsv";
#if ENABLE_CORECLR
			const string picked = "MathF (ENABLE_CORECLR)";
#else
			const string picked = "Mathf";
#endif
			File.WriteAllText(s_path, $"# FloatMath uses {picked}; runtime {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}\n");
			FlushDiagnostics(0);
			s_lines = 0;
		}

		// Appends the calls since the last flush, which fed physics step `step`.
		public static void FlushDiagnostics(int step)
		{
			if (s_log == null || s_path == null || s_log.Length == 0)
			{
				return;
			}
			var text = new StringBuilder();
			foreach (string entry in s_log.ToString().Split('\n'))
			{
				if (entry.Length > 0)
				{
					text.Append(step.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(entry).Append('\n');
				}
			}
			File.AppendAllText(s_path, text.ToString());
			s_log.Clear();
		}
#endif
	}
}
