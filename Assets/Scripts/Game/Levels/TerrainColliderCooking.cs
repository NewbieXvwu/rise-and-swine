using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Levels
{
	/// <summary>Gives terrain colliders the PhysX cooking options the original game had.</summary>
	// Keeps terrain MeshColliders on PhysX BVH33 (without UseFastMidphase),
	// including colliders added dynamically at runtime by third-party e2dTerrain
	// scripts and scene-placed terrain instances.
	public static class TerrainColliderCooking
	{
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void RegisterSceneHook()
		{
			SceneManager.sceneLoaded -= OnSceneLoaded;
			SceneManager.sceneLoaded += OnSceneLoaded;
		}

		private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
		{
			if (!scene.IsValid())
			{
				return;
			}
			foreach (GameObject root in scene.GetRootGameObjects())
			{
				foreach (e2dTerrain terrain in root.GetComponentsInChildren<e2dTerrain>(true))
				{
					Apply(terrain);
				}
			}
		}

		public static void Apply(e2dTerrain terrain)
		{
			if (terrain != null)
			{
				Apply(terrain.gameObject);
			}
		}

		public static void Apply(GameObject root)
		{
			if (root == null)
			{
				return;
			}
			foreach (MeshCollider collider in root.GetComponentsInChildren<MeshCollider>(true))
			{
				Apply(collider);
			}
		}

		public static void Apply(MeshCollider collider)
		{
			if (collider != null)
			{
				collider.cookingOptions &= ~MeshColliderCookingOptions.UseFastMidphase;
			}
		}
	}
}
