using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if I6_HARMONY
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
#endif
using UnityEngine;

public static class I6Probe
{
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Run()
	{
		int exit = 0;
		try
		{
			Debug.Log($"I6 Runtime {Application.unityVersion} {RuntimeInformation.FrameworkDescription} {RuntimeInformation.ProcessArchitecture} {typeof(object).Assembly.FullName}");
			FloatProbes();
			Debug.Log("I6 Floats complete");
#if I6_HARMONY
			string[] args = Environment.GetCommandLineArgs();
			int index = Array.IndexOf(args, "-i6Mods");
			// Unity 7.0 evidence spike: Harmony's Cecil-built shared-state
			// assembly references mscorlib 4.0.0.0, a facade Unity's CoreCLR
			// player does not ship. -i6Facade <mscorlib.dll> resolves it from
			// the .NET runtime pack to test whether that is the only gap.
			int facade = Array.IndexOf(args, "-i6Facade");
			if (facade >= 0)
			{
				string facadePath = args[facade + 1];
				AppDomain.CurrentDomain.AssemblyResolve += (_, request) =>
					new AssemblyName(request.Name).Name == "mscorlib" ? Assembly.LoadFrom(facadePath) : null;
				Debug.Log($"I6 Facade mscorlib from {facadePath}");
			}
			if (index >= 0)
				exit = HarmonyProbes(args[index + 1], args[index + 2]);
#endif
		}
		catch (Exception error)
		{
			Debug.LogError(error);
			exit = 1;
		}
		Debug.Log($"I6 Exit {exit}");
		Application.Quit(exit);
	}

	private static void FloatProbes()
	{
		// Runtime inputs keep the operations in the emitted method bodies.
		var inputs = new (float A, float B, float C)[]
		{
			(1.25f, 0.16f, 0.02f),
			(3.21345f, -7.89901f, 0.016666668f),
			(0.9f, 1.0000001f, 0.9999999f),
			(8.125f, -7.9999995f, 8f),
			(-0.2345678f, 655.03125f, -0.125f),
			(0.00000011920929f, -0.00000011920929f, 16777216f)
		};

		for (int i = 0; i < inputs.Length; i++)
		{
			var (a, b, c) = inputs[i];
			Bits(i, "Contraption.power", Power(a, b));
			Vector3 position = new Vector3(a, b, c);
			Vector3 velocity = new Vector3(b, c, a);
			VectorBits(i, "BasePart.previousPosition", PreviousPosition(position, velocity, c));
			Bits(i, "BasePart.contactSpeed", ContactSpeed(velocity, position));
			Bits(i, "StickyWheel.force", WheelForce(a, b, c));
			Bits(i, "MotorWheel.fakeAngle", WheelAngle(a, b));
			VectorBits(i, "Effector.force", EffectorForce(a, b));
			DoubleBits(i, "GrapplingHook.maximumDistance", HookDistance(c));
			Bits(i, "GrapplingHook.exceedsMaximum", (double)a > HookDistance(c) ? 1f : 0f);
		}

		float delta = inputs[inputs.Length - 1].A;
		Bits(0, "diagnostic.multiplyAdd", MultiplyAdd(1f + delta, 1f - delta, -1f));
		Bits(0, "diagnostic.intermediate", AddSubtract(inputs[inputs.Length - 1].C, 1f));
	}

	// Keep the game expressions intact, with engine state passed in as arguments.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static float Power(float power, float consumption) => power - 0.9f * consumption;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static Vector3 PreviousPosition(Vector3 position, Vector3 velocity, float dt) => position - velocity * dt;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static float ContactSpeed(Vector3 velocity, Vector3 normal) => Vector3.Dot(velocity, normal);

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static float WheelForce(float thrust, float maximumForce, float forceFactor) => thrust * maximumForce * forceFactor;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static float WheelAngle(float eulerZ, float angle) => -eulerZ + Mathf.Sin(2f * angle * 0.0174532924f) * 8f;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static Vector3 EffectorForce(float angle, float strength) =>
		(Vector3.right * Mathf.Cos(angle * 0.0174532924f) + Vector3.up * Mathf.Sin(angle * 0.0174532924f)) * strength;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static double HookDistance(float maximum) => 1.1 * (double)maximum;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static float MultiplyAdd(float a, float b, float c) => a * b + c;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static float AddSubtract(float a, float b) => (a + b) - a;

	private static void Bits(int sample, string expression, float value) =>
		Debug.Log($"I6 FP {expression} {sample} {BitConverter.SingleToInt32Bits(value):x8}");

	private static void DoubleBits(int sample, string expression, double value) =>
		Debug.Log($"I6 FP {expression} {sample} {BitConverter.DoubleToInt64Bits(value):x16}");

	private static void VectorBits(int sample, string expression, Vector3 value)
	{
		Bits(sample, expression + ".x", value.x);
		Bits(sample, expression + ".y", value.y);
		Bits(sample, expression + ".z", value.z);
	}

#if I6_HARMONY
	private static int HarmonyProbes(string harmonyPath, string modPath)
	{
		var dynamicSupport = typeof(RuntimeFeature).GetProperty("IsDynamicCodeSupported");
		Debug.Log($"I6 Dynamic support {dynamicSupport?.GetValue(null)}");
		var emitted = new DynamicMethod("I6Dynamic", typeof(int), Type.EmptyTypes);
		var il = emitted.GetILGenerator();
		il.Emit(OpCodes.Ldc_I4, 42);
		il.Emit(OpCodes.Ret);
		Debug.Log($"I6 Dynamic result {((Func<int>)emitted.CreateDelegate(typeof(Func<int>)))()}");

		var harmony = Assembly.LoadFrom(harmonyPath);
		var mod = Assembly.LoadFrom(modPath);
		Debug.Log($"I6 Assemblies {harmony.FullName} {mod.FullName}");
		var install = (Func<MethodInfo, Func<int[]>>)mod.GetType("I6Patches", true)
			.GetMethod("Install").CreateDelegate(typeof(Func<MethodInfo, Func<int[]>>));

		const int calls = 100_000;
		bool ok = Check(install, nameof(Early), Early, false, calls);
		ok &= Check(install, nameof(Late), Late, true, calls);

		HotLoop(3, calls);
		Thread.Sleep(100);
		Debug.Log($"I6 Unpatched {nameof(HotTarget)} {HotLoop(3, calls) / calls}");
		ok &= Check(install, nameof(HotTarget), static value => HotLoop(value, calls) / calls, false, 1, calls);

		ok &= Check(install, nameof(Generic), Generic<int>, false, 1);
		DiagnoseSharedState(modPath);
		return ok ? 0 : 2;
	}

	// Unity 7.0 evidence spike: Harmony's HarmonySharedState builds an assembly
	// with Cecil, loads it from bytes and reads its public static fields. Log
	// what that assembly looks like here, and whether a byte-loaded copy of the
	// mod keeps its static fields, to tell a loader problem from a Harmony one.
	private static void DiagnoseSharedState(string modPath)
	{
		const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
		var contexts = Type.GetType("System.Runtime.Loader.AssemblyLoadContext, System.Runtime.Loader")
			?? Type.GetType("System.Runtime.Loader.AssemblyLoadContext");
		var getContext = contexts?.GetMethod("GetLoadContext", BindingFlags.Public | BindingFlags.Static);
		string Context(Assembly assembly) => getContext?.Invoke(null, new object[] { assembly })?.ToString() ?? "?";
		try
		{
			var copy = Assembly.Load(System.IO.File.ReadAllBytes(modPath));
			var field = copy.GetType("I6Patches")?.GetField("prefix", BindingFlags.NonPublic | BindingFlags.Static);
			Debug.Log($"I6 Diag byte-load {copy.FullName} dynamic={copy.IsDynamic} context={Context(copy)} prefixField={(field != null)}");
		}
		catch (Exception error)
		{
			Debug.Log($"I6 Diag byte-load failure {error.GetType().Name}: {error.Message}");
		}
		foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
		{
			if (!assembly.GetName().Name.Contains("HarmonySharedState") && !assembly.GetName().Name.StartsWith("0Harmony"))
				continue;
			Debug.Log($"I6 Diag assembly {assembly.FullName} dynamic={assembly.IsDynamic} context={Context(assembly)} " +
				$"references=[{string.Join(", ", Array.ConvertAll(assembly.GetReferencedAssemblies(), r => r.FullName))}]");
			if (!assembly.GetName().Name.Contains("HarmonySharedState"))
				continue;
			try
			{
				foreach (var type in assembly.GetTypes())
				{
					var fields = type.GetFields(all);
					Debug.Log($"I6 Diag type '{type.FullName}' fields=[{string.Join(", ", Array.ConvertAll(fields, f => $"{f.Attributes} {f.FieldType.Name} {f.Name}"))}]");
				}
			}
			catch (ReflectionTypeLoadException error)
			{
				Debug.Log($"I6 Diag types failure {error.GetType().Name}: {error.Message}");
				foreach (var loader in error.LoaderExceptions)
				{
					if (loader != null)
						Debug.Log($"I6 Diag loader {loader.GetType().Name}: {loader.Message}");
				}
			}
			catch (Exception error)
			{
				Debug.Log($"I6 Diag types failure {error.GetType().Name}: {error.Message}");
			}
		}
	}

	private static bool Check(Func<MethodInfo, Func<int[]>> install, string name, Func<int, int> invoke,
		bool warm, int calls, int targetCallsPerInvoke = 1)
	{
		if (warm)
		{
			Warm(invoke, calls);
			Debug.Log($"I6 Unpatched {name} {invoke(3)}");
		}

		var target = typeof(I6Probe).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
		if (target.IsGenericMethodDefinition)
			target = target.MakeGenericMethod(typeof(int));
		Func<int[]> counters;
		try
		{
			counters = install(target);
		}
		catch (Exception error)
		{
			Debug.LogError($"I6 Install failure {name} {error}");
			return false;
		}

		int first = invoke(3);
		Warm(invoke, calls);
		int last = invoke(3);
		int[] hits = counters();
		Debug.Log($"I6 Hook {name} first={first} last={last} prefix={hits[0]} postfix={hits[1]} transpiler={hits[2]}");
		return first == 17 && last == 17 && hits[0] == (2 * calls + 2) * targetCallsPerInvoke
			&& hits[1] == hits[0] && hits[2] >= 1;
	}

	private static void Warm(Func<int, int> invoke, int calls)
	{
		int sum = 0;
		for (int i = 0; i < calls; i++)
			sum += invoke(3);
		Thread.Sleep(100);
		for (int i = 0; i < calls; i++)
			sum += invoke(3);
		GC.KeepAlive(sum);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int Early(int value) => value * 2;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int Late(int value) => value * 2;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int Generic<T>(int value) => value * 2;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int HotLoop(int value, int calls)
	{
		int total = 0;
		for (int i = 0; i < calls; i++)
			total += HotTarget(value);
		return total;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int HotTarget(int value) => value * 2;
#endif
}
