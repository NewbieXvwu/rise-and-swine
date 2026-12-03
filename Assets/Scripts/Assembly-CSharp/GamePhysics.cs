using UnityEngine;
#if UNITY_EDITOR || RS_PLAYER_REPLAY
using System;
using System.Reflection;
#endif

// The scene queries game code makes. In the game each method is exactly the
// Physics call with the same parameters.
//
// The Editor physics replay runs every attempt in a new physics scene, because
// PhysX results depend on every actor the scene has held before (see
// tools/physics-replay/README.md). The level's colliders are then not in the
// default scene that Physics queries, so while an attempt runs these calls go
// to its scene, with the defaults the Physics overloads pass.
public static class GamePhysics
{
#if UNITY_EDITOR || RS_PLAYER_REPLAY
	private static Func<PhysicsScene, Vector3, float, int, QueryTriggerInteraction, Collider[]> overlapSphere;
	private static Func<PhysicsScene, Vector3, float, int, QueryTriggerInteraction, bool> checkSphere;

	internal static PhysicsScene? ReplayScene { get; set; }
#endif

	public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hitInfo)
	{
#if UNITY_EDITOR || RS_PLAYER_REPLAY
		if (ReplayScene is PhysicsScene scene)
		{
			return scene.Raycast(origin, direction, out hitInfo, float.PositiveInfinity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal);
		}
#endif
		return Physics.Raycast(origin, direction, out hitInfo);
	}

	public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hitInfo, float maxDistance)
	{
#if UNITY_EDITOR || RS_PLAYER_REPLAY
		if (ReplayScene is PhysicsScene scene)
		{
			return scene.Raycast(origin, direction, out hitInfo, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal);
		}
#endif
		return Physics.Raycast(origin, direction, out hitInfo, maxDistance);
	}

	public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hitInfo, float maxDistance, int layerMask)
	{
#if UNITY_EDITOR || RS_PLAYER_REPLAY
		if (ReplayScene is PhysicsScene scene)
		{
			return scene.Raycast(origin, direction, out hitInfo, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal);
		}
#endif
		return Physics.Raycast(origin, direction, out hitInfo, maxDistance, layerMask);
	}

	public static bool Raycast(Ray ray, out RaycastHit hitInfo)
	{
#if UNITY_EDITOR || RS_PLAYER_REPLAY
		if (ReplayScene is PhysicsScene scene)
		{
			return scene.Raycast(ray.origin, ray.direction, out hitInfo, float.PositiveInfinity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal);
		}
#endif
		return Physics.Raycast(ray, out hitInfo);
	}

	public static bool Raycast(Ray ray, out RaycastHit hitInfo, float maxDistance, int layerMask)
	{
#if UNITY_EDITOR || RS_PLAYER_REPLAY
		if (ReplayScene is PhysicsScene scene)
		{
			return scene.Raycast(ray.origin, ray.direction, out hitInfo, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal);
		}
#endif
		return Physics.Raycast(ray, out hitInfo, maxDistance, layerMask);
	}

	public static bool SphereCast(Vector3 origin, float radius, Vector3 direction, out RaycastHit hitInfo, float maxDistance, int layerMask)
	{
#if UNITY_EDITOR || RS_PLAYER_REPLAY
		if (ReplayScene is PhysicsScene scene)
		{
			return scene.SphereCast(origin, radius, direction, out hitInfo, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal);
		}
#endif
		return Physics.SphereCast(origin, radius, direction, out hitInfo, maxDistance, layerMask);
	}

	public static Collider[] OverlapSphere(Vector3 position, float radius)
	{
#if UNITY_EDITOR || RS_PLAYER_REPLAY
		if (ReplayScene is PhysicsScene scene)
		{
			// PhysicsScene has no allocating overlap. This is the native query
			// Physics.OverlapSphere makes, so the colliders come in the same order.
			overlapSphere ??= Bind<Func<PhysicsScene, Vector3, float, int, QueryTriggerInteraction, Collider[]>>("OverlapSphere_Internal");
			return overlapSphere(scene, position, radius, Physics.AllLayers, QueryTriggerInteraction.UseGlobal);
		}
#endif
		return Physics.OverlapSphere(position, radius);
	}

	public static bool CheckSphere(Vector3 position, float radius, int layerMask)
	{
#if UNITY_EDITOR || RS_PLAYER_REPLAY
		if (ReplayScene is PhysicsScene scene)
		{
			checkSphere ??= Bind<Func<PhysicsScene, Vector3, float, int, QueryTriggerInteraction, bool>>("CheckSphere_Internal");
			return checkSphere(scene, position, radius, layerMask, QueryTriggerInteraction.UseGlobal);
		}
#endif
		return Physics.CheckSphere(position, radius, layerMask);
	}

#if UNITY_EDITOR || RS_PLAYER_REPLAY
	private static T Bind<T>(string name) where T : Delegate
	{
		var method = typeof(Physics).GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
		if (method == null)
		{
			throw new MissingMethodException($"Physics.{name} was not found; the replay cannot query its physics scene.");
		}
		return (T)Delegate.CreateDelegate(typeof(T), method);
	}
#endif
}
