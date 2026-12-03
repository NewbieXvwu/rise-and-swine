using System;
using System.Collections.Generic;
using UnityEngine;

// The root of a level prefab made by the Editor level baker
// (Assets/Editor/LevelBake) from a level's binary data. The root is inactive;
// below it are the level's objects as the binary loader (LevelLoader) leaves
// them before it sends OnDataLoaded, and Records lists them in the order that
// loader creates them. BakedLevelLoader instantiates them one record at a
// time in that order, never the whole prefab at once.
public sealed class BakedLevel : MonoBehaviour
{
	// The level this was baked from (LevelLoader.SceneName).
	public string SceneName => m_sceneName;

	public IReadOnlyList<Record> Records => m_records;

	// The baker fills a new prefab with these.
	public void Initialize(string sceneName, List<Record> records)
	{
		m_sceneName = sceneName;
		m_records = records;
	}

	[SerializeField]
	private string m_sceneName;

	[SerializeField]
	private List<Record> m_records = new List<Record>();

	// One record of the binary level data, in the loader's depth-first order:
	// a record's index here is DynamicObject.LoaderRecord.
	[Serializable]
	public sealed class Record
	{
		// The object under the baked root, with the level's values. Its name
		// is the record's name.
		public GameObject Object;

		// More than zero for a record that only groups the ChildCount records
		// after it (and their children); the binary loader creates it empty.
		public int ChildCount;

		// Where the level data places the record, as the binary loader sets
		// it: position and rotation in world space, scale local.
		public Vector3 Position;

		public Vector3 Euler;

		public Vector3 Scale = Vector3.one;

		// For a prefab record, the template prefab the binary loader copies:
		// its name (during Awake and OnEnable the copy is called
		// "<template>(Clone)"; Challenge sorts the level's challenges by name in
		// Awake) and its root's local place, where the copy wakes.
		public string TemplateName;

		public Vector3 TemplatePosition;

		public Quaternion TemplateRotation = Quaternion.identity;

		public Vector3 TemplateScale = Vector3.one;

		// The engine values the record's prefab overrides change, as they were
		// on the template (set before the copy wakes) and as the binary loader
		// sets them after it woke, in its order. PhysX keeps state from the
		// place and shape a body had when it was created, so the copy must go
		// through the same values as the binary loader's, not start from the
		// level's.
		public List<EngineValue> TemplateValues = new List<EngineValue>();

		public List<EngineValue> LevelValues = new List<EngineValue>();

		// The record had prefab overrides, so the binary loader sent the
		// object OnDataLoaded right after reading it.
		public bool SendsDataLoaded;

		// Terrain colliders (indices into GetComponentsInChildren<MeshCollider>
		// with inactive objects) that the binary loader enables at the end of
		// the record, once their mesh and place are set. They are baked
		// disabled.
		public int[] LateColliders = Array.Empty<int>();
	}

	// One engine value of a component in a record: the component is the
	// Component'th of the object at Path (sibling indices from the record's
	// object). Value holds a Vector3 in xyz, a Quaternion or a Color in xyzw,
	// a float in x and a bool as x = 0 or 1.
	[Serializable]
	public sealed class EngineValue
	{
		public int[] Path = Array.Empty<int>();

		public int Component;

		public EngineMember Member;

		public Vector4 Value;
	}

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
