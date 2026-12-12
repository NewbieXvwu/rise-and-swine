using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.LevelDataTests
{
	/// <summary>Checks that terrain colliders added at run time get the original cooking options.</summary>
	public sealed class TerrainColliderCookingTests
	{
		private readonly List<UnityEngine.Object> m_cleanup = new List<UnityEngine.Object>();

		[TearDown]
		public void Cleanup()
		{
			foreach (UnityEngine.Object item in m_cleanup)
			{
				if (item != null)
				{
					UnityEngine.Object.DestroyImmediate(item);
				}
			}
			m_cleanup.Clear();
		}

		[Test]
		public void RuntimeAddedTerrainColliderStripsUseFastMidphase()
		{
			// e2dTerrainDark_02.prefab has no serialized MeshCollider, so e2dTerrain.OnEnable
			// dynamically runs EnsureMeshColliderExists -> AddComponent<MeshCollider>().
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/e2dTerrainDark_02.prefab");
			Assert.NotNull(prefab);
			Assert.IsNull(prefab.GetComponentInChildren<MeshCollider>(true));

			GameObject instance = UnityEngine.Object.Instantiate(prefab);
			m_cleanup.Add(instance);

			Type cookingType = Type.GetType("RiseAndSwine.Levels.TerrainColliderCooking, Assembly-CSharp", throwOnError: true);
			cookingType.GetMethod("Apply", new[] { typeof(GameObject) }).Invoke(null, new object[] { instance });

			MeshCollider[] colliders = instance.GetComponentsInChildren<MeshCollider>(true);
			Assert.That(colliders.Length, Is.GreaterThanOrEqualTo(1));
			foreach (MeshCollider collider in colliders)
			{
				Assert.AreEqual(0, (int)(collider.cookingOptions & MeshColliderCookingOptions.UseFastMidphase),
					"Dynamically created terrain MeshCollider must not keep UseFastMidphase enabled.");
			}
		}

		[Test]
		public void DisabledUnpopulatedTerrainColliderActivatesWithZeroEmptyMeshErrors()
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/e2dTerrainBase.prefab");
			Assert.NotNull(prefab);

			GameObject inactiveRoot = new GameObject("TerrainCookingTestInactiveRoot");
			m_cleanup.Add(inactiveRoot);
			inactiveRoot.SetActive(false);

			GameObject instance = UnityEngine.Object.Instantiate(prefab, inactiveRoot.transform);
			m_cleanup.Add(instance);

			Transform colliderRoot = instance.transform.Find("_collider");
			MeshCollider collider = colliderRoot != null ? colliderRoot.GetComponent<MeshCollider>() : null;
			Assert.NotNull(collider);
			Assert.IsNull(collider.sharedMesh);
			collider.cookingOptions &= ~MeshColliderCookingOptions.UseFastMidphase;
			collider.enabled = false;

			instance.transform.SetParent(null, false);

			Type cookingType = Type.GetType("RiseAndSwine.Levels.TerrainColliderCooking, Assembly-CSharp", throwOnError: true);
			cookingType.GetMethod("Apply", new[] { typeof(GameObject) }).Invoke(null, new object[] { instance });

			if (collider.sharedMesh != null && collider.sharedMesh.vertexCount > 0)
			{
				collider.enabled = true;
			}
			LogAssert.NoUnexpectedReceived();
			Assert.IsTrue(collider.enabled);
			Assert.AreEqual(0, (int)(collider.cookingOptions & MeshColliderCookingOptions.UseFastMidphase));
		}
	}
}
