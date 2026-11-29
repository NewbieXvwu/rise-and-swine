#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;

public sealed class PhysicsReplayTests
{
	[UnityTest]
	public IEnumerator Strict() => Run(false);

	[UnityTest]
	public IEnumerator Statistical() => Run(true);

	private static IEnumerator Run(bool statistical)
	{
		// Test asmdefs cannot reference the predefined Assembly-CSharp.
		var type = Type.GetType("PhysicsReplay, Assembly-CSharp", throwOnError: true);
		var run = (Func<bool, IEnumerator>)Delegate.CreateDelegate(typeof(Func<bool, IEnumerator>), type.GetMethod("Run"));
		Assert.That(run, Is.Not.Null);
		return run(statistical);
	}
}
#endif
