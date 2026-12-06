using System;
using NUnit.Framework;

namespace RiseAndSwine.Tests.PhysicsReplay
{
	/// <summary>
	/// The light pool's order (PointLightContainer.SortInCreationOrder) in edit
	/// mode. The game code is in the predefined Assembly-CSharp, which an asmdef
	/// test cannot reference, so the checks are called through reflection
	/// (LightPoolOrderTestSupport). The replay checks the pools of loaded levels
	/// (PhysicsReplay.RequireLoadLightPool).
	/// </summary>
	public sealed class LightPoolOrderTests
	{
		private static readonly Type s_support = Type.GetType("RiseAndSwine.TestSupport.LightPoolOrderTestSupport, Assembly-CSharp", throwOnError: true);

		// A light's place comes from when Unity made it and which level record
		// was loading then, not from when it woke.
		[Test]
		public void KeyIsTakenWhenMade()
		{
			string error = (string)s_support.GetMethod("CheckKeyIsTakenWhenMade").Invoke(null, null);
			Assert.IsNull(error, error);
		}

		// Lights made in the order the retail trace recorded come out in the
		// pools the original game built (docs/research/retail-light-order.md).
		// The creation order is made by hand, so this proves the key and the
		// sort, not the order in which the game makes LightManager's lights
		// within a batch.
		[Test]
		public void RetailPoolsComeOutInOrder()
		{
			string error = (string)s_support.GetMethod("CheckRetailPools").Invoke(null, null);
			Assert.IsNull(error, error);
		}
	}
}
