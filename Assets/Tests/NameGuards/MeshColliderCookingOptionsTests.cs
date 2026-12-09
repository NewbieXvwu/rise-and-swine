using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>Checks that mesh colliders keep the original game's cooking options.</summary>
	// Unity 6's asset reserialization enabled UseFastMidphase (bit 4, 14 -> 30) on
	// MeshCollider components. Retail (Unity 2017.4 / PhysX 3.3.3, and the Unity 2018
	// / PhysX 3.4 community port) predates UseFastMidphase and cooks terrain meshes
	// with BVH33 (CookForFasterSimulation | EnableMeshCleaning | WeldColocatedVertices
	// = 14); flipping 14 -> 30 changes 239 strict physics replay hashes and shifts
	// statistical outcomes on terrain-heavy contraptions.
	public class MeshColliderCookingOptionsTests : NameGuardTest
	{
		private const MeshColliderCookingOptions ExpectedCookingOptions =
			MeshColliderCookingOptions.CookForFasterSimulation |
			MeshColliderCookingOptions.EnableMeshCleaning |
			MeshColliderCookingOptions.WeldColocatedVertices;

		[Test]
		public void PrefabMeshCollidersExcludeUseFastMidphase()
		{
			int checkedCount = 0;
			List<string> problems = new List<string>();
			NameGuardAssets.ForEachPrefab(NameGuardAssets.Paths(".prefab"), (path, root) =>
			{
				checkedCount += CollectProblems(path, root, problems);
			});
			Assert.GreaterOrEqual(checkedCount, 18, "Expected at least 18 prefab MeshColliders (17 terrain + ConstructionGrid).");
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		[Test]
		public void CheckDetectsUseFastMidphase()
		{
			GameObject probe = new GameObject("CookingOptionsProbe");
			try
			{
				MeshCollider collider = probe.AddComponent<MeshCollider>();
				collider.cookingOptions = ExpectedCookingOptions | MeshColliderCookingOptions.UseFastMidphase;
				List<string> problems = new List<string>();
				int checkedCount = CollectProblems("Probe.prefab", probe, problems);
				Assert.AreEqual(1, checkedCount);
				Assert.AreEqual(1, problems.Count);
				StringAssert.Contains("has cookingOptions=30", problems[0]);
			}
			finally
			{
				Object.DestroyImmediate(probe);
			}
		}

		private static int CollectProblems(string path, GameObject root, List<string> problems)
		{
			int checkedCount = 0;
			foreach (MeshCollider collider in root.GetComponentsInChildren<MeshCollider>(true))
			{
				checkedCount++;
				if (collider.cookingOptions != ExpectedCookingOptions)
				{
					problems.Add(
						path + ": " + NameGuardAssets.HierarchyPath(collider.transform) +
						" has cookingOptions=" + (int)collider.cookingOptions +
						" (" + collider.cookingOptions + "), expected " + (int)ExpectedCookingOptions);
				}
			}
			return checkedCount;
		}
	}
}
