using System;
using NUnit.Framework;

// The light pool's order (PointLightContainer.SortInCreationOrder) in edit
// mode. The game code is in the predefined Assembly-CSharp, which an asmdef
// test cannot reference, so the checks are called through reflection
// (LightPoolOrderTestSupport). The replay checks the pools of loaded levels
// (PhysicsReplay.RequireLoadLightPool).
public sealed class LightPoolOrderTests
{
	private static readonly Type Support = Type.GetType("RiseAndSwine.TestSupport.LightPoolOrderTestSupport, Assembly-CSharp", throwOnError: true);

	// A light's place comes from when Unity made it and which level record
	// was loading then, not from when it woke.
	[Test]
	public void KeyIsTakenWhenMade()
	{
		string error = (string)Support.GetMethod("CheckKeyIsTakenWhenMade").Invoke(null, null);
		Assert.IsNull(error, error);
	}

	// The creation events the retail trace recorded give the pools the
	// original game built (docs/research/retail-light-order.md).
	[Test]
	public void RetailPoolsComeOutInOrder()
	{
		string error = (string)Support.GetMethod("CheckRetailPools").Invoke(null, null);
		Assert.IsNull(error, error);
	}
}
