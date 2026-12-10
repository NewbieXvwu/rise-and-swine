#if UNITY_EDITOR || RS_PLAYER_REPLAY
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Core
{
	// The physics state of a replay attempt as text, for PHYSICS_REPLAY_TRACE
	// (tools/physics-replay/README.md): before the first step every rigidbody,
	// collider and joint of the scene with the values PhysX gets, and after each
	// step every active body's pose and velocities. Floats are written as their
	// bits, so a diff of two runs shows the first value that differs.
	public static class PhysicsTrace
	{
		// 64-bit FNV-1a offset basis and prime, for the mesh digest.
		private const ulong FnvOffsetBasis = 14695981039346656037UL;

		private const ulong FnvPrime = 1099511628211UL;

		public static void WriteSnapshot(Scene scene, TextWriter writer, string heading = "before step 1")
		{
			writer.WriteLine("# " + heading);
			foreach (Transform transform in Transforms(scene))
			{
				string path = Path(transform);
				GameObject obj = transform.gameObject;
				bool header = false;
				foreach (Component component in obj.GetComponents<Component>())
				{
					string line = Describe(component);
					if (line == null)
					{
						continue;
					}
					if (!header)
					{
						writer.WriteLine($"{path} active={obj.activeInHierarchy} layer={obj.layer} pos={V(transform.position)} rot={Q(transform.rotation)} scale={V(transform.lossyScale)}");
						header = true;
					}
					writer.WriteLine("  " + line);
				}
			}
		}

		public static void WriteBodies(Scene scene, int step, TextWriter writer)
		{
			writer.WriteLine($"# after step {step}");
			// The bodies in the order of Transforms: a game object has at most
			// one Rigidbody, and GetComponentsInChildren walks the hierarchy
			// depth first as it does for the transforms. Every step of every
			// attempt writes this, so it does not visit the thousands of
			// objects that have no body.
			foreach (Rigidbody body in Roots(scene).SelectMany(root => root.GetComponentsInChildren<Rigidbody>(true)))
			{
				if (body.gameObject.activeInHierarchy)
				{
					writer.WriteLine($"{Path(body.transform)} pos={V(body.position)} rot={Q(body.rotation)} v={V(body.linearVelocity)} w={V(body.angularVelocity)} kin={body.isKinematic} sleeping={body.IsSleeping()}");
				}
			}
		}

		// Every transform, roots by name (scene root order can change between
		// reloads), each hierarchy depth first.
		private static IEnumerable<Transform> Transforms(Scene scene)
		{
			return Roots(scene).SelectMany(root => root.GetComponentsInChildren<Transform>(true));
		}

		private static IEnumerable<GameObject> Roots(Scene scene)
		{
			return scene.GetRootGameObjects().OrderBy(root => root.name, StringComparer.Ordinal);
		}

		private static string Describe(Component component)
		{
			switch (component)
			{
				case Rigidbody b:
					return $"Rigidbody kin={b.isKinematic} mass={F(b.mass)} com={V(b.centerOfMass)} inertia={V(b.inertiaTensor)} inertiaRot={Q(b.inertiaTensorRotation)} " +
						$"pos={V(b.position)} rot={Q(b.rotation)} v={V(b.linearVelocity)} w={V(b.angularVelocity)} damping={F(b.linearDamping)}/{F(b.angularDamping)} " +
						$"gravity={b.useGravity} constraints={b.constraints} detect={b.detectCollisions} sleeping={b.IsSleeping()} solver={b.solverIterations}/{b.solverVelocityIterations} " +
						$"interpolation={b.interpolation} detection={b.collisionDetectionMode} maxW={F(b.maxAngularVelocity)} sleepThreshold={F(b.sleepThreshold)}";
				case Collider c:
					string shape;
					switch (c)
					{
						case BoxCollider box:
							shape = $"center={V(box.center)} size={V(box.size)}";
							break;
						case SphereCollider sphere:
							shape = $"center={V(sphere.center)} radius={F(sphere.radius)}";
							break;
						case CapsuleCollider capsule:
							shape = $"center={V(capsule.center)} radius={F(capsule.radius)} height={F(capsule.height)} direction={capsule.direction}";
							break;
						case MeshCollider mesh:
							shape = $"convex={mesh.convex} cooking={(int)mesh.cookingOptions} mesh={MeshDigest(mesh.sharedMesh)}";
							break;
						default:
							shape = string.Empty;
							break;
					}
					return $"{c.GetType().Name} enabled={c.enabled} trigger={c.isTrigger} bounds={V(c.bounds.min)}..{V(c.bounds.max)} material={(c.sharedMaterial ? c.sharedMaterial.name : "none")} offset={F(c.contactOffset)} {shape}";
				case Joint j:
					string joint = $"{j.GetType().Name} connected={(j.connectedBody ? Path(j.connectedBody.transform) : "world")} anchor={V(j.anchor)} connectedAnchor={V(j.connectedAnchor)} axis={V(j.axis)} " +
						$"auto={j.autoConfigureConnectedAnchor} break={F(j.breakForce)}/{F(j.breakTorque)} collide={j.enableCollision} preprocess={j.enablePreprocessing} massScale={F(j.massScale)}/{F(j.connectedMassScale)}";
					if (j is HingeJoint hinge)
					{
						joint += $" limits={hinge.useLimits}:{F(hinge.limits.min)},{F(hinge.limits.max)},{F(hinge.limits.bounciness)},{F(hinge.limits.bounceMinVelocity)},{F(hinge.limits.contactDistance)}" +
							$" motor={hinge.useMotor}:{F(hinge.motor.targetVelocity)},{F(hinge.motor.force)},{hinge.motor.freeSpin}" +
							$" spring={hinge.useSpring}:{F(hinge.spring.spring)},{F(hinge.spring.damper)},{F(hinge.spring.targetPosition)} extended={hinge.extendedLimits}";
					}
					else if (j is SpringJoint spring)
					{
						joint += $" spring={F(spring.spring)} damper={F(spring.damper)} distance={F(spring.minDistance)}..{F(spring.maxDistance)} tolerance={F(spring.tolerance)}";
					}
					else if (j is ConfigurableJoint configurable)
					{
						joint += Configurable(configurable);
					}
					return joint;
			}
			return null;
		}

		// Every setting of a ConfigurableJoint that PhysX gets.
		private static string Configurable(ConfigurableJoint j) =>
			$" secondaryAxis={V(j.secondaryAxis)} motion={j.xMotion},{j.yMotion},{j.zMotion} angularMotion={j.angularXMotion},{j.angularYMotion},{j.angularZMotion}" +
			$" linearLimit={Limit(j.linearLimit)} linearLimitSpring={LimitSpring(j.linearLimitSpring)}" +
			$" angularX={Limit(j.lowAngularXLimit)}..{Limit(j.highAngularXLimit)} angularXSpring={LimitSpring(j.angularXLimitSpring)}" +
			$" angularY={Limit(j.angularYLimit)} angularZ={Limit(j.angularZLimit)} angularYZSpring={LimitSpring(j.angularYZLimitSpring)}" +
			$" drives={Drive(j.xDrive)},{Drive(j.yDrive)},{Drive(j.zDrive)} angularDrives={Drive(j.angularXDrive)},{Drive(j.angularYZDrive)},{Drive(j.slerpDrive)} rotationDrive={j.rotationDriveMode}" +
			$" target={V(j.targetPosition)}/{V(j.targetVelocity)}/{Q(j.targetRotation)}/{V(j.targetAngularVelocity)}" +
			$" projection={j.projectionMode}:{F(j.projectionDistance)},{F(j.projectionAngle)} worldSpace={j.configuredInWorldSpace} swapBodies={j.swapBodies}";

		private static string Limit(SoftJointLimit limit) => $"{F(limit.limit)}:{F(limit.bounciness)}:{F(limit.contactDistance)}";

		private static string LimitSpring(SoftJointLimitSpring spring) => $"{F(spring.spring)}:{F(spring.damper)}";

		private static string Drive(JointDrive drive) => $"{F(drive.positionSpring)}:{F(drive.positionDamper)}:{F(drive.maximumForce)}:{drive.useAcceleration}";

		private static string MeshDigest(Mesh mesh)
		{
			if (mesh == null)
			{
				return "none";
			}
			ulong hash = FnvOffsetBasis;
			foreach (Vector3 vertex in mesh.vertices)
			{
				hash = (hash ^ (uint)BitConverter.SingleToInt32Bits(vertex.x)) * FnvPrime;
				hash = (hash ^ (uint)BitConverter.SingleToInt32Bits(vertex.y)) * FnvPrime;
				hash = (hash ^ (uint)BitConverter.SingleToInt32Bits(vertex.z)) * FnvPrime;
			}
			foreach (int index in mesh.triangles)
			{
				hash = (hash ^ (uint)index) * FnvPrime;
			}
			return $"{mesh.vertexCount}v:{hash:x16}";
		}

		private static string Path(Transform transform)
		{
			var names = new List<string>();
			for (Transform t = transform; t != null; t = t.parent)
			{
				// A root's index depends on the order the scene got its roots.
				names.Add(t.parent == null ? t.name : t.name + "[" + t.GetSiblingIndex().ToString(CultureInfo.InvariantCulture) + "]");
			}
			names.Reverse();
			return string.Join("/", names);
		}

		private static string F(float value) => BitConverter.SingleToInt32Bits(value).ToString("x8", CultureInfo.InvariantCulture);

		private static string V(Vector3 v) => $"({F(v.x)},{F(v.y)},{F(v.z)})";

		private static string Q(Quaternion q) => $"({F(q.x)},{F(q.y)},{F(q.z)},{F(q.w)})";
	}
}
#endif
