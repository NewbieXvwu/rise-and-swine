using System;
using System.Reflection;
using RiseAndSwine.Replay;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>The physics scene queries game code makes.</summary>
	// The scene queries game code makes. In the game each method is exactly the
	// Physics call with the same parameters.
	//
	// The physics replay and the SimHost run every attempt in a new physics scene,
	// because PhysX results depend on every actor the scene has held before (see
	// tools/physics-replay/README.md). The level's colliders are then not in the
	// default scene that Physics queries, so while an attempt runs these calls go
	// to its scene (ReplayFixture.Scene), with the defaults the Physics overloads
	// pass. In the game the scene is null.
	public static class GamePhysics
	{
		private static Func<PhysicsScene, Vector3, float, int, QueryTriggerInteraction, Collider[]> overlapSphere;
		private static Func<PhysicsScene, Vector3, float, int, QueryTriggerInteraction, bool> checkSphere;

		public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hitInfo)
		{
			if (ReplayFixture.Scene is PhysicsScene scene)
			{
				return scene.Raycast(origin, direction, out hitInfo, float.PositiveInfinity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal);
			}
			return Physics.Raycast(origin, direction, out hitInfo);
		}

		public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hitInfo, float maxDistance)
		{
			if (ReplayFixture.Scene is PhysicsScene scene)
			{
				return scene.Raycast(origin, direction, out hitInfo, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal);
			}
			return Physics.Raycast(origin, direction, out hitInfo, maxDistance);
		}

		public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hitInfo, float maxDistance, int layerMask)
		{
			if (ReplayFixture.Scene is PhysicsScene scene)
			{
				return scene.Raycast(origin, direction, out hitInfo, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal);
			}
			return Physics.Raycast(origin, direction, out hitInfo, maxDistance, layerMask);
		}

		public static bool Raycast(Ray ray, out RaycastHit hitInfo)
		{
			if (ReplayFixture.Scene is PhysicsScene scene)
			{
				return scene.Raycast(ray.origin, ray.direction, out hitInfo, float.PositiveInfinity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal);
			}
			return Physics.Raycast(ray, out hitInfo);
		}

		public static bool Raycast(Ray ray, out RaycastHit hitInfo, float maxDistance, int layerMask)
		{
			if (ReplayFixture.Scene is PhysicsScene scene)
			{
				return scene.Raycast(ray.origin, ray.direction, out hitInfo, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal);
			}
			return Physics.Raycast(ray, out hitInfo, maxDistance, layerMask);
		}

		public static bool SphereCast(Vector3 origin, float radius, Vector3 direction, out RaycastHit hitInfo, float maxDistance, int layerMask)
		{
			if (ReplayFixture.Scene is PhysicsScene scene)
			{
				return scene.SphereCast(origin, radius, direction, out hitInfo, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal);
			}
			return Physics.SphereCast(origin, radius, direction, out hitInfo, maxDistance, layerMask);
		}

		public static Collider[] OverlapSphere(Vector3 position, float radius)
		{
			if (ReplayFixture.Scene is PhysicsScene scene)
			{
				// PhysicsScene has no allocating overlap. This is the native query
				// Physics.OverlapSphere makes, so the colliders come in the same order.
				overlapSphere ??= Bind<Func<PhysicsScene, Vector3, float, int, QueryTriggerInteraction, Collider[]>>("OverlapSphere_Internal");
				return overlapSphere(scene, position, radius, Physics.AllLayers, QueryTriggerInteraction.UseGlobal);
			}
			return Physics.OverlapSphere(position, radius);
		}

		public static bool CheckSphere(Vector3 position, float radius, int layerMask)
		{
			if (ReplayFixture.Scene is PhysicsScene scene)
			{
				checkSphere ??= Bind<Func<PhysicsScene, Vector3, float, int, QueryTriggerInteraction, bool>>("CheckSphere_Internal");
				return checkSphere(scene, position, radius, layerMask, QueryTriggerInteraction.UseGlobal);
			}
			return Physics.CheckSphere(position, radius, layerMask);
		}

		// The replay harness's invariant: nothing with a collider sits in the
		// default physics scene. The default scene is where a query would look if
		// it escaped the attempt's scene, so a stray collider there would no longer
		// touch the level. In the game this is never called.
		internal static bool DefaultSceneHasCollider(Vector3 center, Vector3 halfExtents, Collider[] results)
		{
			return Physics.defaultPhysicsScene.OverlapBox(center, halfExtents, results,
				Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Collide) != 0;
		}

		private static T Bind<T>(string name) where T : Delegate
		{
			var method = typeof(Physics).GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
			if (method == null)
			{
				throw new MissingMethodException($"Physics.{name} was not found; the replay cannot query its physics scene.");
			}
			return (T)Delegate.CreateDelegate(typeof(T), method);
		}
	}
}
