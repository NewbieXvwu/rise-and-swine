using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseAndSwine.Levels
{
	/// <summary>A level baked from its binary level data.</summary>
	// The root of a level prefab made by the Editor level baker
	// (Assets/Editor/LevelBake) from a level's binary data. Records lists every
	// record of that data in the binary loader's order (an index here is
	// DynamicObject.LoaderRecord), and BakedLevelLoader creates them one at a time
	// in that order:
	//
	// - a group, empty, as LevelLoader creates it;
	// - a record without prefab overrides, as a copy of its template that
	//   LevelLoader's own code makes and places. A terrain record's meshes are
	//   built from its section of Terrain, which holds the level data's terrain
	//   sections as they were;
	// - a record with prefab overrides, from its object below this root: a nested
	//   instance of its template with the level's values as prefab overrides,
	//   except the engine values (Overrides).
	//
	// The root is inactive. Below it are the groups and the records with prefab
	// overrides, where the binary loader puts them; the other records exist only
	// in the table, which keeps the prefab small.
	public sealed class BakedLevel : MonoBehaviour
	{
		// The level this was baked from (LevelLoader.SceneName).
		public string SceneName => m_sceneName;

		public IReadOnlyList<Record> Records => m_records;

		// How many records the level data has at its top level, outside any
		// group; BakedLevelLoader checks the table's groups against it.
		public int TopLevelCount => m_topLevelCount;

		// One for each record with prefab overrides, in record order.
		public IReadOnlyList<Override> Overrides => m_overrides;

		// The terrain sections of the level data, one for each terrain record in
		// record order, each as LevelLoader reads it after the record's type byte;
		// null when the level has no terrain.
		public TextAsset Terrain => m_terrain;

		// Where each terrain record's section is in Terrain, in record order.
		public IReadOnlyList<TerrainSection> TerrainSections => m_terrainSections;

		// The assets the terrain sections refer to by index: the level loader's
		// references, in its order.
		public IReadOnlyList<Object> References => m_references;

		// The baker fills a new prefab with these.
		public void Initialize(string sceneName, int topLevelCount, List<Record> records, List<Override> overrides, TextAsset terrain, List<TerrainSection> terrainSections, List<Object> references)
		{
			m_terrainSections = terrainSections;
			m_sceneName = sceneName;
			m_topLevelCount = topLevelCount;
			m_records = records;
			m_overrides = overrides;
			m_terrain = terrain;
			m_references = references;
		}

		[SerializeField]
		private string m_sceneName;

		[SerializeField]
		private int m_topLevelCount;

		[SerializeField]
		private List<Record> m_records = new List<Record>();

		[SerializeField]
		private List<Override> m_overrides = new List<Override>();

		[SerializeField]
		private TextAsset m_terrain;

		[SerializeField]
		private List<TerrainSection> m_terrainSections = new List<TerrainSection>();

		[SerializeField]
		private List<Object> m_references = new List<Object>();

		/// <summary>One record of the binary level data: an object or a group, its template and where the level places it.</summary>
		[Serializable]
		public sealed class Record
		{
			public string Name;

			// More than zero for a record that only groups the ChildCount records
			// after it (and their children).
			public int ChildCount;

			// The prefab the record is a copy of; null for a group.
			public GameObject Template;

			// What the level data has for the record after its place.
			public LevelLoader.DataType Data;

			// Where the level data places the record, as the binary loader sets
			// it: position and rotation in world space, scale local. A group has
			// a position only.
			public Vector3 Position;

			public Vector3 Euler;

			public Vector3 Scale = Vector3.one;
		}

		/// <summary>A record with prefab overrides: its baked object and the engine values the level data sets on it.</summary>
		[Serializable]
		public sealed class Override
		{
			// The record's index in Records.
			public int Record;

			// The record's object below the baked root: its template with the
			// level's values, but the template's own place and engine values (the
			// Transform, collider, rigidbody, Behaviour.enabled, camera and
			// particle values the level data sets).
			public GameObject Object;

			// The engine values the level data sets, in its order. The binary
			// loader sets them after its copy of the template woke and was placed,
			// and PhysX keeps state from the place and shape a body had when it
			// was created and how it was moved, so BakedLevelLoader sets them at
			// the same point, not before the copy wakes.
			public List<EngineValue> LevelValues = new List<EngineValue>();

			// No final place is kept: placing a record goes through native
			// rotation math whose last bit differs between machines (Apple
			// Silicon and x64 Linux), so a place baked on one is not where
			// another's loader puts it. The parity tests load each level both
			// ways on the same machine instead (PhysicsReplayTests).
		}

		/// <summary>Where a terrain record's data is in the level's binary data, with a hash to check it against.</summary>
		// A terrain record's section of Terrain: from Start up to End, and the
		// FNV-1a hash of those bytes as the bake's reader read them from the level
		// data, so a section that moved or changed does not build a terrain.
		[Serializable]
		public sealed class TerrainSection
		{
			// FNV-1a, 64 bit.
			private const ulong FnvOffsetBasis = 14695981039346656037UL;

			private const ulong FnvPrime = 1099511628211UL;

			public int Record;

			public int Start;

			public int End;

			public long Hash;

			public static long HashOf(byte[] bytes, int start, int end)
			{
				ulong hash = FnvOffsetBasis;
				for (int i = start; i < end; i++)
				{
					hash = (hash ^ bytes[i]) * FnvPrime;
				}
				return unchecked((long)hash);
			}
		}

		/// <summary>A Transform, collider, rigidbody, Behaviour.enabled, camera or particle value that the level data sets on a component.</summary>
		// One engine value of a component in a record. Target is the component
		// in the record's baked object; the reference follows the template's
		// component when the template changes, where a path and an index would
		// point at whatever took their place. Value holds a Vector3 in xyz, a
		// Quaternion or a Color in xyzw, a float in x and a bool as x = 0 or 1.
		[Serializable]
		public sealed class EngineValue
		{
			public Component Target;

			public EngineMember Member;

			public Vector4 Value;
		}

		/// <summary>Which engine value an EngineValue sets.</summary>
		// The engine values level data sets (ObjectDeserializer's engine cases).
		// The baked prefab stores the numbers: never renumber them.
		public enum EngineMember
		{
			LocalPosition = 0,
			LocalRotation = 1,
			LocalScale = 2,
			BoxColliderCenter = 3,
			BoxColliderSize = 4,
			RigidbodyIsKinematic = 5,
			BehaviourEnabled = 6,
			CameraBackgroundColor = 7,
			CameraOrthographicSize = 8,
			ParticleStartLifetime = 9,
			ParticleStartSpeed = 10,
		}
	}
}
