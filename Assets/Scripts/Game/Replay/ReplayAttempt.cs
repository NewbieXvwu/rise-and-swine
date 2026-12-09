using System;
using System.Collections.Generic;
using System.Linq;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RiseAndSwine.Replay
{
	// One attempt of the physics replay or the SimHost: the attempt's own physics
	// scene, stepped once per frame at the usual 3D simulation phase, and the
	// trajectory hash of the strict replay (tools/physics-replay/README.md).
	internal sealed class ReplayAttempt
	{
		// The trajectory hash is 64-bit FNV-1a over the bytes of each value.
		private const ulong OffsetBasis = 14695981039346656037UL;

		private const ulong FnvPrime = 1099511628211UL;

		private const int BitsPerByte = 8;

		// A body digest is hashed as two ints, low word first, then the high word.
		private const int HighWordShift = 32;

		// Half extent of the box that looks for colliders in the default scene: large
		// enough to cover any level.
		private const float OutsideSearchHalfExtent = 1e6f;

		private readonly Scene m_scene;
		private readonly bool m_statistical;
		private readonly float m_timestep;
		private readonly bool m_allowOutsideActors;
		private int m_hostFrame = -1;
		private int m_lastHostFrame = -1;
		private readonly List<GameObject> m_roots = new();
		private readonly List<Rigidbody> m_bodies = new();
		private readonly List<ulong> m_bodyDigests = new();
		private readonly Collider[] m_outsideColliders = new Collider[1];

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			Current = null;
		}

		// The attempt the inserted loop system steps, if any.
		internal static ReplayAttempt Current { get; set; }

		public int Steps { get; private set; }
		public ulong Hash { get; private set; } = OffsetBasis;

		// A statistical attempt only steps; it computes no hash.
		public ReplayAttempt(Scene scene, bool statistical, float timestep, bool allowOutsideActors = false)
		{
			m_scene = scene;
			m_statistical = statistical;
			m_timestep = timestep;
			m_allowOutsideActors = allowOutsideActors;
		}

		// Puts the attempt's simulation step just before Unity's own 3D physics
		// phase, which does nothing while Physics.simulationMode is Script.
		internal static bool InsertPhysicsStep(ref PlayerLoopSystem loop)
		{
			var systems = loop.subSystemList;
			if (systems == null)
			{
				return false;
			}
			int physics = Array.FindIndex(systems, system => system.type == typeof(FixedUpdate.PhysicsFixedUpdate));
			if (physics >= 0)
			{
				var updated = systems.ToList();
				updated.Insert(physics, new PlayerLoopSystem { type = typeof(ReplayAttempt), updateDelegate = StepCurrent });
				loop.subSystemList = updated.ToArray();
				return true;
			}
			for (int i = 0; i < systems.Length; i++)
			{
				if (InsertPhysicsStep(ref systems[i]))
				{
					return true;
				}
			}
			return false;
		}

		private static void StepCurrent()
		{
			if (Current != null && Physics.simulationMode == SimulationMode.Script)
			{
				Current.Step();
			}
		}

		public static void RepairMissingExpressionAudio(Pig pig)
		{
			// One extracted fear sound points to a missing prefab. Preserve the
			// selection size and the expression update on this replay instance.
			foreach (var expression in pig.ExpressionEntries)
			{
				var sounds = expression.Sound;
				if (sounds == null || sounds.All(sound => sound))
				{
					continue;
				}
				var replacement = sounds.FirstOrDefault(sound => sound);
				expression.Sound = replacement ? sounds.Select(sound => sound ? sound : replacement).ToArray() : Array.Empty<AudioSource>();
			}
		}

		// The SimHost calls this before waiting for a frame; the fixed loop may run
		// several times before that frame is rendered, but must step only once.
		public void BeginHostFrame(int frame)
		{
			m_hostFrame = frame;
		}

		public void Step()
		{
			// FixedUpdate may run several times before the host frame begins, and
			// several times within it. Only the host frame's first call steps.
			if (m_hostFrame < 0 || m_lastHostFrame == m_hostFrame)
			{
				return;
			}
			m_lastHostFrame = m_hostFrame;
			if (!m_allowOutsideActors)
			{
				RequireNoOutsideActors();
			}
			m_scene.GetPhysicsScene().Simulate(m_timestep);
			Steps++;
			if (m_statistical)
			{
				return;
			}
			m_bodyDigests.Clear();
			m_scene.GetRootGameObjects(m_roots);
			foreach (var root in m_roots)
			{
				if (!root.activeInHierarchy)
				{
					continue;
				}
				root.GetComponentsInChildren(false, m_bodies);
				foreach (var body in m_bodies)
				{
					// The camera's kinematic listener only detects audio zones.
					if (body.isKinematic && body.TryGetComponent<ListenerPosition>(out _))
					{
						continue;
					}
					ulong digest = OffsetBasis;
					foreach (char character in body.name)
					{
						Add(ref digest, character);
					}
					Add(ref digest, -1);
					Add(ref digest, body.position);
					var rotation = body.rotation;
					Add(ref digest, rotation.x);
					Add(ref digest, rotation.y);
					Add(ref digest, rotation.z);
					Add(ref digest, rotation.w);
					Add(ref digest, body.linearVelocity);
					Add(ref digest, body.angularVelocity);
					m_bodyDigests.Add(digest);
				}
			}

			// Unity can return scene roots in different orders across fresh reloads.
			m_bodyDigests.Sort();
			ulong trajectory = Hash;
			Add(ref trajectory, Steps);
			Add(ref trajectory, m_bodyDigests.Count);
			foreach (ulong digest in m_bodyDigests)
			{
				Add(ref trajectory, unchecked((int)digest));
				Add(ref trajectory, unchecked((int)(digest >> HighWordShift)));
			}
			Hash = trajectory;
		}

		// Anything with physics outside the attempt's scene would be in another
		// PhysX scene and would no longer touch the level, unlike in the game.
		// Everything outside it is in the default scene, which must stay empty.
		private void RequireNoOutsideActors()
		{
			Component outside = null;
			foreach (var body in Object.FindObjectsByType<Rigidbody>())
			{
				if (body.gameObject.scene != m_scene)
				{
					outside = body;
				}
			}
			if (GamePhysics.DefaultSceneHasCollider(Vector3.zero, Vector3.one * OutsideSearchHalfExtent, m_outsideColliders))
			{
				outside = m_outsideColliders[0];
			}
			if (outside)
			{
				throw new InvalidOperationException($"{outside.GetType().Name} {outside.name} is outside the replay scene, in {outside.gameObject.scene.name}.");
			}
		}

		private static void Add(ref ulong hash, Vector3 vector)
		{
			Add(ref hash, vector.x);
			Add(ref hash, vector.y);
			Add(ref hash, vector.z);
		}

		private static void Add(ref ulong hash, float value) => Add(ref hash, BitConverter.SingleToInt32Bits(value));

		private static void Add(ref ulong hash, int value)
		{
			unchecked
			{
				var word = (uint)value;
				for (int i = 0; i < sizeof(int); i++)
				{
					hash = (hash ^ (byte)word) * FnvPrime;
					word >>= BitsPerByte;
				}
			}
		}
	}
}
