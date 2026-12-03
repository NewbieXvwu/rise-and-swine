using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// One attempt of the physics replay or the SimHost: the attempt's own physics
// scene, stepped once per frame at the usual 3D simulation phase, and the
// trajectory hash of the strict replay (tools/physics-replay/README.md).
internal sealed class ReplayAttempt
{
	private const ulong OffsetBasis = 14695981039346656037UL;
	private readonly Scene scene;
	private readonly bool statistical;
	private readonly float timestep;
	private readonly bool allowOutsideActors;
	private int lastStepFrame = -1;
	private int hostFrame = -1;
	private int lastHostFrame = -1;
	private readonly List<GameObject> roots = new();
	private readonly List<Rigidbody> bodies = new();
	private readonly List<ulong> bodyDigests = new();
	private readonly Collider[] outsideColliders = new Collider[1];

	// The attempt the inserted loop system steps, if any.
	internal static ReplayAttempt Current { get; set; }

	public int Steps { get; private set; }
	public ulong Hash { get; private set; } = OffsetBasis;

	// A statistical attempt only steps; it computes no hash.
	public ReplayAttempt(Scene scene, bool statistical, float timestep, bool allowOutsideActors = false)
	{
		this.scene = scene;
		this.statistical = statistical;
		this.timestep = timestep;
		this.allowOutsideActors = allowOutsideActors;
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
		foreach (var expression in pig.m_expressions)
		{
			var sounds = expression.sound;
			if (sounds == null || sounds.All(sound => sound))
			{
				continue;
			}
			var replacement = sounds.FirstOrDefault(sound => sound);
			expression.sound = replacement ? sounds.Select(sound => sound ? sound : replacement).ToArray() : Array.Empty<AudioSource>();
		}
	}

	// The SimHost calls this before waiting for a frame; the fixed loop may run
	// several times before that frame is rendered, but must step only once.
	public void BeginHostFrame(int frame)
	{
		hostFrame = frame;
	}

	public void Step()
	{
		if (hostFrame >= 0)
		{
			if (lastHostFrame == hostFrame)
			{
				return;
			}
			lastHostFrame = hostFrame;
		}
		else if (lastStepFrame == Time.frameCount)
		{
			return;
		}
		else
		{
			lastStepFrame = Time.frameCount;
		}
		if (!allowOutsideActors)
		{
			RequireNoOutsideActors();
		}
		scene.GetPhysicsScene().Simulate(timestep);
		Steps++;
		if (statistical)
		{
			return;
		}
		bodyDigests.Clear();
		scene.GetRootGameObjects(roots);
		foreach (var root in roots)
		{
			if (!root.activeInHierarchy)
			{
				continue;
			}
			root.GetComponentsInChildren(false, bodies);
			foreach (var body in bodies)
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
				bodyDigests.Add(digest);
			}
		}

		// Unity can return scene roots in different orders across fresh reloads.
		bodyDigests.Sort();
		ulong trajectory = Hash;
		Add(ref trajectory, Steps);
		Add(ref trajectory, bodyDigests.Count);
		foreach (ulong digest in bodyDigests)
		{
			Add(ref trajectory, unchecked((int)digest));
			Add(ref trajectory, unchecked((int)(digest >> 32)));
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
			if (body.gameObject.scene != scene)
			{
				outside = body;
			}
		}
		if (GamePhysics.DefaultSceneHasCollider(Vector3.zero, Vector3.one * 1e6f, outsideColliders))
		{
			outside = outsideColliders[0];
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
				hash = (hash ^ (byte)word) * 1099511628211UL;
				word >>= 8;
			}
		}
	}
}
