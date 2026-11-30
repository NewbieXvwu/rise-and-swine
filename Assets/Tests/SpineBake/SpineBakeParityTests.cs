using System;
using NUnit.Framework;

/// <summary>
/// The parity probe lives in the predefined Editor assembly because only that
/// assembly can see the Spine runtime and the baked renderer helper together.
/// An asmdef test cannot reference a predefined assembly, so call it through
/// reflection, as the animation converter test already does.
/// </summary>
public sealed class SpineBakeParityTests
{
	[Test]
	public void PilotBakesMatchTheSpineReference()
	{
		Type parity = Type.GetType("SpineBakeParity, Assembly-CSharp-Editor");
		Assert.IsNotNull(parity, "SpineBakeParity was not found in Assembly-CSharp-Editor");
		var method = parity.GetMethod("RunAll");
		Assert.IsNotNull(method, "SpineBakeParity.RunAll");
		string error = (string)method.Invoke(null, null);
		Assert.IsNull(error, error);
	}
}
