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

		// Creation keys for PointLightSource and all four LightManager owners
		// come from when Unity made them and which level record was loading then,
		// not from when they woke.
		[Test]
		public void KeyIsTakenWhenMade()
		{
			string error = (string)s_support.GetMethod("CheckKeyIsTakenWhenMade").Invoke(null, null);
			Assert.IsNull(error, error);
		}

		// Sorting each LightManager owner batch newest-first with CreationKey
		// and sorting the final pool newest-light-first reproduces the pools the
		// original game built for episode_6_level_30, episode_6_level_32 and
		// the dark sandbox S-D (docs/research/retail-light-order.md).
		[Test]
		public void RetailPoolsComeOutInOrder()
		{
			string error = (string)s_support.GetMethod("CheckRetailPools").Invoke(null, null);
			Assert.IsNull(error, error);
		}

		// Sorting each owner query independently with CreationKey.SortDescending
		// preserves both within-batch owner creation order and cross-batch order
		// across all four LightManager batches (TNT, TNTBox, DynamicTNTBox, Rocket).
		[Test]
		public void OwnerBatchesFollowRetailCreationOrder()
		{
			string error = (string)s_support.GetMethod("CheckMixedBatchOrder").Invoke(null, null);
			Assert.IsNull(error, error);
		}
	}
}
