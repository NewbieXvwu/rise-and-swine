#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;

public sealed class PhysicsReplayTests
{
	[UnityTest]
	[Timeout(1_800_000)]
	public IEnumerator Strict() => Run(false);

	// Hours for all levels; run it on purpose (see tools/physics-replay/README.md).
	[UnityTest]
	[Explicit]
	[Timeout(43_200_000)]
	public IEnumerator Statistical() => Run(true);

	private static IEnumerator Run(bool statistical)
	{
		// Test asmdefs cannot reference the predefined Assembly-CSharp.
		var type = Type.GetType("PhysicsReplay, Assembly-CSharp", throwOnError: true);
		var run = (Func<bool, IEnumerator>)Delegate.CreateDelegate(typeof(Func<bool, IEnumerator>), type.GetMethod("Run"));
		return run(statistical);
	}
}
#endif
