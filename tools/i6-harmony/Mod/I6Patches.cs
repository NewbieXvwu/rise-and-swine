using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

public static class I6Patches
{
	private static int prefix;
	private static int postfix;
	private static int transpiler;

	public static Func<int[]> Install(MethodInfo target)
	{
		int startPrefix = prefix;
		int startPostfix = postfix;
		int startTranspiler = transpiler;
		var harmony = new Harmony("org.riseandswine.i6probe." + target.Name);
		harmony.Patch(target, prefix: Patch(nameof(Prefix)), postfix: Patch(nameof(Postfix)),
			transpiler: Patch(nameof(Transpiler)));
		return () => new[] { prefix - startPrefix, postfix - startPostfix, transpiler - startTranspiler };
	}

	private static HarmonyMethod Patch(string name) =>
		new HarmonyMethod(typeof(I6Patches).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));

	private static void Prefix(ref int value)
	{
		prefix++;
		value++;
	}

	private static void Postfix(ref int __result)
	{
		postfix++;
		__result += 5;
	}

	private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		transpiler++;
		foreach (var instruction in instructions)
		{
			if (instruction.opcode == OpCodes.Ldc_I4_2)
				instruction.opcode = OpCodes.Ldc_I4_3;
			yield return instruction;
		}
	}
}
