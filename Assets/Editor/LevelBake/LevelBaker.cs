using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Bakes a level's binary data into a level prefab (BakedLevel), the format
// that replaces it (docs/architecture/modding.md, I3).
//
// The baker does not reimplement the level format. It runs the game's own
// reader, LevelLoader and ObjectDeserializer, in edit mode in a scratch scene,
// through LevelLoader.IBakeSession, and saves what that reader builds:
//
// - Every record of the data becomes one object under the prefab's root, in
//   the reader's order, and BakedLevel lists them with what BakedLevelLoader
//   needs to repeat the reader's order of initialization.
// - A prefab record becomes a nested instance of its template prefab with the
//   level's values as prefab overrides, so references resolve to the same
//   assets and later changes to a template reach the level as they reach the
//   binary loader's copies. The instance is kept inactive while it is read,
//   so no Awake or OnEnable runs in the bake: what is saved is the template
//   plus the level's values, which the game's initializers then see once.
// - A terrain record is read the way the game reads it (its e2dTerrain runs
//   OnEnable) and saved as plain objects. Its meshes, materials and control
//   texture, which the game builds at run time, are saved in an asset next
//   to the prefab. e2dTerrain is saved disabled: on a terrain that already
//   has its meshes, its OnEnable would recreate the control textures from
//   curve data the level format never stored, and write them into the saved
//   materials.
//
// For every prefab record it also keeps what BakedLevelLoader needs to put
// the copy through the binary loader's steps: the template's root place and
// the engine values the data sets, before and after (see BakedLevelLoader).
//
// The bake reads copies only and fails if any source asset ends up modified.
// Its report (<level>.bake.md next to the prefab) accounts for every record
// and every name the data sets, including the override text the reader never
// reaches (the game never applies it either). The bake fails on anything a
// prefab cannot hold or BakedLevelLoader cannot repeat: a value that is not
// serialized or does not survive saving and loading the prefab, an engine
// value it cannot set again, a component the data adds that must not wake
// with its record, a reference between records, a template rotation the
// Transform setter would change on a record with physics, or anything the
// reader logs (a value or block it does not read, a name that matches
// nothing). A failed bake puts back the files it wrote and leaves the loader
// as it was; its report goes to Library/LevelBake.
public static class LevelBaker
{
	public const string PilotFolder = "Assets/LevelBaked/Pilot";

	// The three-level pilot: the level with the most terrain, the one whose
	// objects finish their setup in OnDataLoaded most (bridges, hinge doors
	// and their pressure button, a collectable, fans) and a race level.
	public static readonly string[] PilotLoaders =
	{
		"Assets/Resources/levels/episode_6/episode_6_level_iii_loader.prefab",
		"Assets/Resources/levels/episode_6/episode_6_level_24_loader.prefab",
		"Assets/Resources/levels/episode_race/level_race_02_loader.prefab",
	};

	// unity command script eval 'return LevelBaker.BakePilot();'
	public static string BakePilot()
	{
		var lines = new List<string>();
		foreach (string loader in PilotLoaders)
		{
			LevelBakeReport report = Bake(loader, PilotFolder);
			lines.Add(report.Summary);
		}
		return string.Join("\n", lines);
	}

	public static LevelBakeReport Bake(string loaderPath, string outputFolder)
	{
		GameObject loaderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(loaderPath);
		LevelLoader loader = loaderPrefab != null ? loaderPrefab.GetComponent<LevelLoader>() : null;
		Require(loader != null, $"{loaderPath} is not a level loader prefab.");
		string dataPath = DataPath(loader);
		TextAsset data = AssetDatabase.LoadAssetAtPath<TextAsset>(dataPath);
		Require(data != null, $"{loaderPath} names level data {dataPath}, which does not exist.");

		string levelName = Path.GetFileNameWithoutExtension(loaderPath);
		levelName = levelName.EndsWith("_loader", StringComparison.Ordinal) ? levelName.Substring(0, levelName.Length - "_loader".Length) : levelName;
		string prefabPath = $"{outputFolder}/{levelName}.prefab";
		string terrainFolder = $"{outputFolder}/{levelName}";
		string reportPath = Path.ChangeExtension(prefabPath, ".bake.md");
		var report = new LevelBakeReport(levelName, loaderPath, dataPath, prefabPath);

		EnsureFolder(outputFolder);
		List<Object> sources = SourceAssets(loaderPrefab, loader);
		Require(sources.All(source => !EditorUtility.IsDirty(source)), "A source asset of " + loaderPath + " has unsaved changes; save or revert them before baking.");

		// A bake keeps what it wrote only when it is verified: a bake that fails
		// or throws puts the prefab, the terrain assets and the report back as
		// they were, and points the loader at nothing new.
		Dictionary<string, byte[]> previous = Snapshot(prefabPath, terrainFolder, reportPath);
		bool kept = false;
		try
		{
			BakeInto(loaderPrefab, loader, data, levelName, prefabPath, terrainFolder, report);
			foreach (Object source in sources)
			{
				if (source != null && EditorUtility.IsDirty(source))
				{
					report.Fail("The bake modified the source asset " + AssetDatabase.GetAssetPath(source) + " (" + source.name + ").");
				}
			}
			EditorUtility.UnloadUnusedAssetsImmediate();
			if (report.Failures.Count == 0)
			{
				report.Write(reportPath);
				AssetDatabase.ImportAsset(reportPath);
				SetBakedLevelReference(loaderPath, prefabPath);
				kept = true;
			}
		}
		finally
		{
			if (!kept)
			{
				Restore(previous, prefabPath, terrainFolder, reportPath);
			}
		}
		if (!kept)
		{
			string failed = Path.Combine("Library", "LevelBake", Path.GetFileName(reportPath));
			Directory.CreateDirectory(Path.GetDirectoryName(failed));
			report.Write(failed);
			throw new InvalidOperationException("LevelBaker: " + report.Summary + "\n" + string.Join("\n", report.Failures) +
				"\nThe bake's files were put back as they were; its report is " + failed + ".");
		}
		return report;
	}

	// Reads the level in a scratch scene and saves the prefab and the terrain
	// assets, then compares the saved prefab with what the reader built.
	private static void BakeInto(GameObject loaderPrefab, LevelLoader loader, TextAsset data, string levelName, string prefabPath, string terrainFolder, LevelBakeReport report)
	{
		Scene previousActive = SceneManager.GetActiveScene();
		Scene scene = OpenScratchScene(out bool replacedUntitled);
		var session = new Session(scene);
		try
		{
			SceneManager.SetActiveScene(scene);
			LevelLoader reader = Object.Instantiate(loaderPrefab).GetComponent<LevelLoader>();
			var logs = new List<string>();
			Application.LogCallback onLog = (message, stack, type) =>
			{
				if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
				{
					logs.Add(message);
				}
			};
			Application.logMessageReceived += onLog;
			ObjectDeserializer.Observer = session;
			try
			{
				reader.ReadForBake(data.bytes, session);
			}
			finally
			{
				ObjectDeserializer.Observer = null;
				Application.logMessageReceived -= onLog;
				Object.DestroyImmediate(reader.gameObject);
			}
			foreach (string log in logs)
			{
				report.Fail("The reader logged an error: " + log);
			}

			GameObject root = session.BuildRoot(levelName);
			List<BakedLevel.Record> records = session.BuildRecords(report);
			root.AddComponent<BakedLevel>().Initialize(loader.SceneName, records);
			SaveTerrainAssets(session, terrainFolder, report);

			GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool success);
			Require(success && saved != null, "Unity could not save " + prefabPath + ".");
			report.VerifyRoundTrip(root, saved, session.Records);
		}
		finally
		{
			if (replacedUntitled)
			{
				EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			}
			else
			{
				if (previousActive.IsValid())
				{
					SceneManager.SetActiveScene(previousActive);
				}
				EditorSceneManager.CloseScene(scene, true);
			}
		}
	}

	// The files at these asset paths (a file, or a folder and every file in
	// it, each with its .meta) and their bytes.
	private static Dictionary<string, byte[]> Snapshot(params string[] paths)
	{
		var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
		foreach (string file in Files(paths))
		{
			files[file] = File.ReadAllBytes(file);
		}
		return files;
	}

	private static List<string> Files(string[] paths)
	{
		var files = new List<string>();
		foreach (string path in paths)
		{
			if (File.Exists(path))
			{
				files.Add(path);
			}
			if (Directory.Exists(path))
			{
				files.AddRange(Directory.GetFiles(path, "*", SearchOption.AllDirectories).Select(file => file.Replace('\\', '/')));
			}
			if (File.Exists(path + ".meta"))
			{
				files.Add(path + ".meta");
			}
		}
		return files;
	}

	// Puts the files at these paths back as the snapshot has them.
	private static void Restore(Dictionary<string, byte[]> snapshot, params string[] paths)
	{
		foreach (string file in Files(paths).Where(file => !snapshot.ContainsKey(file)))
		{
			File.Delete(file);
		}
		foreach (string path in paths.Where(path => Directory.Exists(path) && !snapshot.ContainsKey(path + ".meta")))
		{
			Directory.Delete(path, true);
		}
		foreach (KeyValuePair<string, byte[]> file in snapshot)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(file.Key));
			File.WriteAllBytes(file.Key, file.Value);
		}
		AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
	}

	// The reader creates objects in the active scene, so it gets a scratch
	// scene of its own. An untitled scene cannot stay open next to a new one
	// (batch mode starts with one); an empty one is replaced, and an empty one
	// comes back after the bake.
	private static Scene OpenScratchScene(out bool replacedUntitled)
	{
		Scene active = SceneManager.GetActiveScene();
		replacedUntitled = SceneManager.sceneCount == 1 && string.IsNullOrEmpty(active.path);
		Require(!replacedUntitled || active.rootCount == 0, "Save or close the untitled scene before baking.");
		return EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, replacedUntitled ? NewSceneMode.Single : NewSceneMode.Additive);
	}

	// Where BundleDataObject finds the level data in the Editor
	// (PhysicsReplay.LoadEpisodeAsset uses the same layout).
	private static string DataPath(LevelLoader loader)
	{
		return $"Assets/BundledAssets/{loader.LevelData.AssetBundle.ToLowerInvariant()}.unity3d/{loader.LevelData.AssetName}.bytes";
	}

	// The loader, its templates and every asset its data can reference.
	private static List<Object> SourceAssets(GameObject loaderPrefab, LevelLoader loader)
	{
		var sources = new List<Object> { loaderPrefab };
		foreach (Object source in loader.Prefabs.Cast<Object>().Concat(loader.References))
		{
			if (source != null && !sources.Contains(source))
			{
				sources.Add(source);
			}
		}
		return sources;
	}

	// The pilot levels are not in the episode bundles, so the loader refers to
	// its baked level by project path (BakedLevelLoader.LoadAsset). The level
	// keeps loading its binary data until its data source is switched.
	private static void SetBakedLevelReference(string loaderPath, string prefabPath)
	{
		GameObject loaderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(loaderPath);
		LevelLoader loader = loaderPrefab.GetComponent<LevelLoader>();
		if (loader.BakedLevel.AssetBundle == string.Empty && loader.BakedLevel.AssetName == prefabPath)
		{
			return;
		}
		loader.SetBakedLevel(new BundleDataObject(string.Empty, prefabPath));
		EditorUtility.SetDirty(loader);
		AssetDatabase.SaveAssetIfDirty(loaderPrefab);
	}

	// Meshes, materials and textures the reader built at run time (terrain)
	// go into one asset per terrain record next to the prefab. They keep
	// their names: MeshCombine groups ground meshes by material name.
	private static void SaveTerrainAssets(Session session, string folder, LevelBakeReport report)
	{
		if (AssetDatabase.IsValidFolder(folder))
		{
			AssetDatabase.DeleteAsset(folder);
		}
		foreach (Session.RecordInfo record in session.Records)
		{
			if (record.IsParent)
			{
				continue;
			}
			List<Object> generated = GeneratedObjects(record.Object);
			if (generated.Count == 0)
			{
				continue;
			}
			if (!record.IsTerrain)
			{
				report.Fail($"Record {record.Index} ({record.Object.name}) refers to objects built at run time that are not terrain: {string.Join(", ", generated.Select(o => o.GetType().Name))}.");
				continue;
			}
			EnsureFolder(folder);
			// The main object of the file is renamed after it by Unity, so it is
			// a mesh: nothing reads a mesh's name.
			generated.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
			string path = $"{folder}/terrain_{record.Index:000}.asset";
			AssetDatabase.CreateAsset(generated[0], path);
			for (int i = 1; i < generated.Count; i++)
			{
				AssetDatabase.AddObjectToAsset(generated[i], path);
			}
			AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadMainAssetAtPath(path));
			report.TerrainAsset(record, path, generated);
		}
	}

	private static int Rank(Object o) => o is Mesh ? 0 : o is Material ? 1 : 2;

	// The meshes, materials and textures the record's objects refer to that
	// exist only in memory, and the ones those refer to (a material's
	// textures), in the order they are found.
	private static List<Object> GeneratedObjects(GameObject root)
	{
		var found = new List<Object>();
		var queue = new Queue<Object>(root.GetComponentsInChildren<Component>(true).Where(c => c != null));
		while (queue.Count > 0)
		{
			SerializedProperty property = new SerializedObject(queue.Dequeue()).GetIterator();
			while (property.Next(true))
			{
				if (property.propertyType != SerializedPropertyType.ObjectReference)
				{
					continue;
				}
				Object target = property.objectReferenceValue;
				if ((target is Mesh || target is Material || target is Texture) && !EditorUtility.IsPersistent(target) && !found.Contains(target))
				{
					found.Add(target);
					queue.Enqueue(target);
				}
			}
		}
		return found;
	}

	private static void EnsureFolder(string folder)
	{
		if (AssetDatabase.IsValidFolder(folder))
		{
			return;
		}
		string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
		EnsureFolder(parent);
		AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
	}

	private static void Require(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException("LevelBaker: " + message);
		}
	}

	// Takes the reader's records and the names ObjectDeserializer sets, and
	// assembles the prefab's content from them.
	internal sealed class Session : LevelLoader.IBakeSession, ObjectDeserializer.IObserver
	{
		internal sealed class Member
		{
			public string Owner;        // the component (or value) type that has the member
			public string Name;         // the name in the level data
			public string Kind;         // field, property, [LevelDataName] field/property, engine, skipped
			public MemberInfo Info;
			public Component Component; // the component the value belongs to (for nested values, the outermost)
			public string Path;         // where in the record's hierarchy, for the report
			public bool Nested;         // set on a value inside a component's field
		}

		internal sealed class RecordInfo
		{
			public int Index;
			public string Name;
			public GameObject Object;
			public GameObject Template;
			public bool IsParent;
			public int ChildCount;
			public Vector3 Position;
			public LevelLoader.DataType DataType;
			public bool IsTerrain;
			public bool TemplateWasActive = true;
			public Vector3 Euler;
			public Vector3 Scale = Vector3.one;
			public Vector3 TemplatePosition;
			public Quaternion TemplateRotation = Quaternion.identity;
			public Vector3 TemplateScale = Vector3.one;
			public readonly List<BakedLevel.EngineValue> TemplateValues = new List<BakedLevel.EngineValue>();
			public readonly List<BakedLevel.EngineValue> LevelValues = new List<BakedLevel.EngineValue>();
			public readonly List<string> Unreplayable = new List<string>();
			public string Unread;
			public readonly List<Member> Members = new List<Member>();
			public readonly List<Component> AddedComponents = new List<Component>();
			public readonly List<string> Added = new List<string>();
			public readonly List<int> LateColliders = new List<int>();
		}

		public readonly List<RecordInfo> Records = new List<RecordInfo>();

		private readonly Scene m_scene;
		private readonly GameObject m_holder;
		private readonly Dictionary<GameObject, bool> m_wasActive = new Dictionary<GameObject, bool>();
		private List<Member> m_pending = new List<Member>();
		private List<Component> m_pendingAdded = new List<Component>();
		private List<(Component Component, BakedLevel.EngineMember Member, Vector4 Before, Vector4 Value)> m_pendingEngine = new List<(Component, BakedLevel.EngineMember, Vector4, Vector4)>();
		private readonly List<string> m_pendingUnreplayable = new List<string>();
		private Component m_lastComponent;
		private string m_lastMember;

		// Components the level data may add to a record. The binary loader
		// adds such a component after it placed the record, so its Awake and
		// OnEnable run at the record's place and name; BakedLevelLoader wakes
		// it with the rest of the record, at the template's. A component is
		// listed only when that cannot matter: CameraPreview's Awake is empty,
		// it has no OnEnable, and IngameCamera finds it in Start. It is the
		// only one the 277 levels add; any other fails the bake (a physics
		// component would be created at the wrong place).
		private static readonly HashSet<Type> s_addedComponentsThatMayWakeWithTheRecord = new HashSet<Type> { typeof(CameraPreview) };

		public Session(Scene scene)
		{
			m_scene = scene;
			m_holder = new GameObject("LevelBakerInactiveHolder");
			m_holder.SetActive(false);
			SceneManager.MoveGameObjectToScene(m_holder, scene);
		}

		public GameObject InstantiateTemplate(GameObject template)
		{
			// Inactive from the start, so no Awake or OnEnable runs on it here.
			var instance = (GameObject)PrefabUtility.InstantiatePrefab(template, m_holder.transform);
			m_wasActive[instance] = instance.activeSelf;
			instance.SetActive(false);
			instance.transform.SetParent(null, false);
			return instance;
		}

		public void ParentRead(int record, GameObject obj, Vector3 position, int childCount)
		{
			Records.Add(new RecordInfo { Index = record, Name = obj.name, Object = obj, IsParent = true, ChildCount = childCount, Position = position });
		}

		public void PrefabRead(int record, GameObject obj, GameObject template, LevelLoader.DataType dataType, Vector3 position, Vector3 euler, Vector3 localScale, string unread)
		{
			var info = new RecordInfo
			{
				Index = record,
				Name = obj.name,
				Object = obj,
				Template = template,
				DataType = dataType,
				IsTerrain = template.GetComponent<e2dTerrain>() != null,
				Position = position,
				Euler = euler,
				Scale = localScale,
				TemplatePosition = template.transform.localPosition,
				TemplateRotation = template.transform.localRotation,
				TemplateScale = template.transform.localScale,
				Unread = unread,
			};
			foreach (var set in m_pendingEngine)
			{
				var value = new BakedLevel.EngineValue
				{
					Path = SiblingPath(obj.transform, set.Component.transform),
					Component = Array.IndexOf(set.Component.GetComponents<Component>(), set.Component),
					Member = set.Member,
				};
				bool rootPlace = set.Component == obj.transform;
				bool first = !info.TemplateValues.Any(v => v.Member == value.Member && v.Component == value.Component && v.Path.SequenceEqual(value.Path));
				if (first && !rootPlace)
				{
					info.TemplateValues.Add(new BakedLevel.EngineValue { Path = value.Path, Component = value.Component, Member = value.Member, Value = set.Before });
				}
				value.Value = set.Value;
				info.LevelValues.Add(value);
			}
			info.Unreplayable.AddRange(m_pendingUnreplayable);
			m_pendingEngine = new List<(Component, BakedLevel.EngineMember, Vector4, Vector4)>();
			m_pendingUnreplayable.Clear();
			if (m_wasActive.TryGetValue(obj, out bool active))
			{
				info.TemplateWasActive = active;
			}
			foreach (Member member in m_pending)
			{
				member.Path = member.Component != null ? RelativePath(obj.transform, member.Component.transform) : string.Empty;
			}
			info.Members.AddRange(m_pending);
			info.AddedComponents.AddRange(m_pendingAdded);
			info.Added.AddRange(m_pendingAdded.Select(c => $"{c.GetType().Name} on `{RelativePath(obj.transform, c.transform)}`"));
			m_pending = new List<Member>();
			m_pendingAdded = new List<Component>();
			m_lastComponent = null;
			Records.Add(info);
		}

		public void Applied(object target, string name, MemberInfo member)
		{
			Add(target, name, member, member == null ? "engine" : Kind(target, name, member));
		}

		public void Skipped(object target, string name)
		{
			Add(target, name, null, "skipped");
		}

		public void ComponentAdded(Component component)
		{
			m_pendingAdded.Add(component);
		}

		public void EngineSet(Component component, string name, object value)
		{
			if (!BakedLevelLoader.TryGetMember(component, name, out BakedLevel.EngineMember member))
			{
				m_pendingUnreplayable.Add($"{component.GetType().Name}.{name}");
				return;
			}
			m_pendingEngine.Add((component, member, BakedLevelLoader.Read(component, member), BakedLevelLoader.Encode(value)));
		}

		private void Add(object target, string name, MemberInfo member, string kind)
		{
			bool nested = !(target is Component);
			if (!nested)
			{
				m_lastComponent = (Component)target;
				m_lastMember = name;
			}
			m_pending.Add(new Member
			{
				Owner = target.GetType().Name,
				Name = nested && m_lastMember != null ? m_lastMember + "/" + name : name,
				Kind = kind,
				Info = member,
				Component = m_lastComponent,
				Nested = nested,
			});
		}

		private static string Kind(object target, string name, MemberInfo member)
		{
			bool alias = member.Name != name && !(target is Keyframe);
			string type = member is FieldInfo ? "field" : "property";
			return alias ? "[LevelDataName] " + type : type;
		}

		// Puts the records under one inactive root in the reader's order and
		// returns it. Terrain is detached from e2d first (see the class
		// comment), and the nested instances get back the active state of
		// their template, which cannot wake them under the inactive root.
		public GameObject BuildRoot(string name)
		{
			Records.Sort((a, b) => a.Index.CompareTo(b.Index));
			foreach (RecordInfo record in Records.Where(r => r.IsTerrain))
			{
				foreach (e2dTerrain terrain in record.Object.GetComponentsInChildren<e2dTerrain>(true))
				{
					// OnDisable destroys the curve mesh's control textures; the
					// materials keep them.
					terrain.CurveMesh?.ControlTextures.Clear();
					terrain.enabled = false;
				}
				MeshCollider[] colliders = record.Object.GetComponentsInChildren<MeshCollider>(true);
				for (int i = 0; i < colliders.Length; i++)
				{
					if (colliders[i].enabled)
					{
						record.LateColliders.Add(i);
						colliders[i].enabled = false;
					}
				}
			}
			var root = new GameObject(name);
			SceneManager.MoveGameObjectToScene(root, m_scene);
			root.SetActive(false);
			foreach (RecordInfo record in Records)
			{
				if (record.Object.transform.parent == null)
				{
					record.Object.transform.SetParent(root.transform, false);
				}
			}
			foreach (RecordInfo record in Records.Where(r => !r.IsParent && !r.IsTerrain))
			{
				record.Object.SetActive(record.TemplateWasActive);
			}
			foreach (RecordInfo record in Records.Where(r => !r.IsParent && !r.IsTerrain))
			{
				foreach (Transform t in record.Object.GetComponentsInChildren<Transform>(true))
				{
					PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
					foreach (Component component in t.GetComponents<Component>())
					{
						if (component != null)
						{
							PrefabUtility.RecordPrefabInstancePropertyModifications(component);
						}
					}
				}
			}
			Object.DestroyImmediate(m_holder);
			return root;
		}

		public List<BakedLevel.Record> BuildRecords(LevelBakeReport report)
		{
			var records = new List<BakedLevel.Record>();
			for (int i = 0; i < Records.Count; i++)
			{
				RecordInfo record = Records[i];
				if (record.Index != i)
				{
					report.Fail($"The reader skipped record {i}.");
				}
				foreach (string unreplayable in record.Unreplayable)
				{
					report.Fail($"Record {record.Index} ({record.Name}): the level data sets the engine value {unreplayable}, which BakedLevelLoader cannot set again.");
				}
				foreach (Component added in record.AddedComponents.Where(c => c != null && !s_addedComponentsThatMayWakeWithTheRecord.Contains(c.GetType())))
				{
					report.Fail($"Record {record.Index} ({record.Name}): the level data adds a {added.GetType().Name}, which the binary loader creates after it placed the record and BakedLevelLoader would wake with the template's place and name.");
				}
				// BakedLevelLoader sets the template's rotations with the Transform
				// setter, which normalizes them; Instantiate copies them as they are. A
				// rotation that changes there wakes the copy turned by a bit, which only
				// matters to PhysX (the place a body or collider is created at).
				foreach (Quaternion rotation in record.TemplateValues.Where(v => v.Member == BakedLevel.EngineMember.LocalRotation)
					.Select(v => new Quaternion(v.Value.x, v.Value.y, v.Value.z, v.Value.w)).Append(record.TemplateRotation))
				{
					if (!IsNormalized(rotation))
					{
						if (record.Object.GetComponentsInChildren<Component>(true).Any(c => c is Rigidbody || c is Collider || c is Joint))
						{
							report.Fail($"Record {record.Index} ({record.Name}): the template rotation {Bits(rotation)} changes when Unity sets it, and the record has physics, so its copy would not wake where the binary loader's did.");
						}
						else
						{
							report.Note($"Record {record.Index} ({record.Name}): its template rotation {Bits(rotation)} changes in the last bit when Unity sets it, so its copy wakes turned by that bit; it has no rigidbody, collider or joint.");
						}
					}
				}
				records.Add(new BakedLevel.Record
				{
					Object = record.Object,
					ChildCount = record.ChildCount,
					Position = record.Position,
					Euler = record.Euler,
					Scale = record.Scale,
					TemplateName = record.Template != null ? record.Template.name : string.Empty,
					TemplatePosition = record.TemplatePosition,
					TemplateRotation = record.TemplateRotation,
					TemplateScale = record.TemplateScale,
					TemplateValues = new List<BakedLevel.EngineValue>(record.TemplateValues),
					LevelValues = new List<BakedLevel.EngineValue>(record.LevelValues),
					SendsDataLoaded = record.DataType == LevelLoader.DataType.PrefabOverrides,
					LateColliders = record.LateColliders.ToArray(),
				});
			}
			return records;
		}

		private static string Bits(Quaternion q) =>
			$"({BitConverter.SingleToInt32Bits(q.x):x8},{BitConverter.SingleToInt32Bits(q.y):x8},{BitConverter.SingleToInt32Bits(q.z):x8},{BitConverter.SingleToInt32Bits(q.w):x8})";

		// Whether Unity stores this rotation as it is: the Transform setter
		// normalizes, where Instantiate copies the template's value unchanged.
		private static bool IsNormalized(Quaternion rotation)
		{
			var probe = new GameObject("LevelBakerRotationProbe") { hideFlags = HideFlags.HideAndDontSave };
			try
			{
				probe.transform.localRotation = rotation;
				Quaternion stored = probe.transform.localRotation;
				return BitConverter.SingleToInt32Bits(stored.x) == BitConverter.SingleToInt32Bits(rotation.x) &&
					BitConverter.SingleToInt32Bits(stored.y) == BitConverter.SingleToInt32Bits(rotation.y) &&
					BitConverter.SingleToInt32Bits(stored.z) == BitConverter.SingleToInt32Bits(rotation.z) &&
					BitConverter.SingleToInt32Bits(stored.w) == BitConverter.SingleToInt32Bits(rotation.w);
			}
			finally
			{
				Object.DestroyImmediate(probe);
			}
		}

		internal static int[] SiblingPath(Transform root, Transform target)
		{
			var path = new List<int>();
			for (Transform t = target; t != null && t != root; t = t.parent)
			{
				path.Add(t.GetSiblingIndex());
			}
			path.Reverse();
			return path.ToArray();
		}

		internal static string RelativePath(Transform root, Transform target)
		{
			var names = new List<string>();
			for (Transform t = target; t != null && t != root; t = t.parent)
			{
				names.Add(t.name);
			}
			names.Reverse();
			return names.Count == 0 ? "." : string.Join("/", names);
		}
	}
}
