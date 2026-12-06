using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using RiseAndSwine.Presentation;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RiseAndSwine.Levels
{
	// Loads a level from its baked prefab (BakedLevel) instead of its binary data,
	// for a LevelLoader set to LevelLoader.DataSource.Baked. LevelLoader calls it
	// with the loading flag set, as it reads its binary data.
	//
	// A baked level that no longer fits what it was baked from must not load as a
	// different level. The table and the terrain data are checked before anything
	// is created (Validate), and every record with prefab overrides after it is
	// made. A level that fails before its first object loads its binary data
	// instead (LevelLoader), while both exist. One that fails after it stops with
	// an error, and the new root objects of the active scene are destroyed;
	// objects its code moved under an existing object or into
	// DontDestroyOnLoad survive, and so does what that code did to the rest of
	// the game (singletons, event subscriptions). Loading the binary data on top
	// would add a second level's worth of it, so the game stops there anyway. That is why everything that can be checked is checked before the
	// first object is created. Whether the baked level is still what the level
	// data and the templates would bake to is the rebake check's job
	// (LevelBakeTests), which runs on every pull request that changes either.
	//
	// The physics only stays the same if every object goes through what the
	// binary loader does to it, so this repeats LevelLoader's steps record by
	// record, in its order (never the whole prefab at once). Groups and records
	// without prefab overrides are made by LevelLoader's own code from the table
	// (terrain from the level data's terrain sections), exactly as from the
	// binary data. A record with prefab overrides is copied from its baked
	// object, which has the level's values but the template's place and engine
	// values, and is put through the binary loader's steps:
	//
	// 1. The copy wakes as the binary loader's copy of the template woke: at the
	//    template root's place at the scene root (Instantiate copies it bit for
	//    bit, as from the template), named "<template>(Clone)", by SetActive once
	//    it is there, so it sees no parent and no parent change.
	// 2. It is placed with the same Transform calls and values as LevelLoader.
	// 3. The engine values the level data sets are set in the data's order
	//    (LevelValues). PhysX keeps state from the place and shape a body had
	//    when it was created and moved: a door created where it ends up gets a
	//    different centre of mass and hinge anchor, in the last bits, than one
	//    created at the template's place and turned there.
	// 4. The record number (LevelLoader.MarkTemplate) and OnDataLoaded, as
	//    LevelLoader; lights the copy makes take the record (PointLightSource).
	//
	// What differs is what Awake and OnEnable see of MonoBehaviour fields on
	// those records: the level's values, where the binary loader's copies still
	// had the template's when they woke. tools/namecheck lists every such read
	// (LevelInitReads); none happens while a level loads.
	public static class BakedLevelLoader
	{
		public static BakedLevel LoadAsset(BundleDataObject reference)
		{
			GameObject prefab;
#if UNITY_EDITOR
			// The baked levels are not in the episode bundles yet: the baker refers
			// to them by their project path, which only the Editor can load. Once
			// the bundles carry them, m_bakedLevel holds the bare asset name and a
			// player loads them like any bundled asset.
			if (string.IsNullOrEmpty(reference.AssetBundle) && reference.AssetName.StartsWith("Assets/", StringComparison.Ordinal))
			{
				prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(reference.AssetName);
			}
			else
#endif
			{
				prefab = reference.LoadValue<GameObject>();
			}
			return prefab != null ? prefab.GetComponent<BakedLevel>() : null;
		}

		// What Validate checks: a baked level's table, or a changed copy of one.
		public sealed class Table
		{
			public string SceneName;
			public int TopLevelCount;
			public IReadOnlyList<BakedLevel.Record> Records;
			public IReadOnlyList<BakedLevel.Override> Overrides;
			public IReadOnlyList<BakedLevel.TerrainSection> TerrainSections;
			public byte[] Terrain;
			public IReadOnlyList<Object> References;

			public static Table Of(BakedLevel level) => new Table
			{
				SceneName = level.SceneName,
				TopLevelCount = level.TopLevelCount,
				Records = level.Records,
				Overrides = level.Overrides,
				TerrainSections = level.TerrainSections,
				Terrain = level.Terrain != null ? level.Terrain.bytes : Array.Empty<byte>(),
				References = level.References,
			};
		}

		// Loads the level and returns null, or returns why it could not. started
		// says whether it had begun to make the level's objects: then it destroyed
		// them again, but their code has run.
		public static string TryLoad(BakedLevel level, LevelLoader loader, out bool started)
		{
			started = false;
			Table table;
			string problem;
			try
			{
				table = Table.Of(level);
				problem = Validate(table, loader.SceneName);
			}
			catch (Exception exception)
			{
				return "its table could not be checked: " + exception;
			}
			if (problem != null)
			{
				return problem;
			}
			started = true;
			byte[] terrain = table.Terrain;
			// Whatever the load creates is a new root object of the active scene,
			// even one a record's code made before it failed.
			Scene scene = SceneManager.GetActiveScene();
			var before = new HashSet<GameObject>(scene.GetRootGameObjects());
			using (var stream = new MemoryStream(terrain, false))
			{
				var loading = new Loading(level, loader, new BinaryReader(stream));
				try
				{
					int index = 0;
					while (index < level.Records.Count)
					{
						index = loading.LoadRecord(index, null);
					}
					if (stream.Position != stream.Length)
					{
						throw new InvalidOperationException("its terrain data has " + (stream.Length - stream.Position) + " bytes no terrain record read");
					}
					return null;
				}
				catch (Exception exception)
				{
					loading.DestroyStaging();
					foreach (GameObject obj in scene.GetRootGameObjects())
					{
						if (!before.Contains(obj))
						{
							Object.DestroyImmediate(obj);
						}
					}
					return exception is InvalidOperationException ? exception.Message : exception.ToString();
				}
				finally
				{
					loading.DestroyStaging();
				}
			}
		}

		// What makes a table unloadable, checked before anything is created: the
		// level it was baked from, its groups and records (every record once, the
		// level's top-level count), the records with prefab overrides and their
		// objects, the engine values, and the terrain sections, their templates
		// and the textures they refer to; null when it can be loaded.
		public static string Validate(Table table, string loaderSceneName)
		{
			if (table.SceneName != loaderSceneName)
			{
				return "it is the baked level of " + table.SceneName + ", not of " + loaderSceneName;
			}
			IReadOnlyList<BakedLevel.Record> records = table.Records;
			IReadOnlyList<BakedLevel.Override> overrides = table.Overrides;
			IReadOnlyList<BakedLevel.TerrainSection> sections = table.TerrainSections;
			byte[] terrain = table.Terrain;
			if (records.Count == 0)
			{
				return "its table is empty";
			}
			int topLevelCount = table.TopLevelCount;
			int index = 0;
			int topLevel = 0;
			int overrideCount = 0;
			string problem = null;
			while (index < records.Count && problem == null)
			{
				index = ValidateRecord(records, overrides, index, 0, ref overrideCount, ref problem);
				topLevel++;
			}
			if (problem != null)
			{
				return problem;
			}
			if (topLevel != topLevelCount)
			{
				return "its table has " + topLevel + " records outside any group, but the level has " + topLevelCount;
			}
			if (overrideCount != overrides.Count)
			{
				return "it has " + overrides.Count + " baked objects for " + overrideCount + " records with prefab overrides";
			}
			// One section for each terrain record, in its order, together the
			// whole terrain data, each with the bytes the bake read from the level
			// data.
			int section = 0;
			int end = 0;
			for (int i = 0; i < records.Count; i++)
			{
				if (records[i].ChildCount != 0 || records[i].Data != LevelLoader.DataType.Terrain)
				{
					continue;
				}
				BakedLevel.TerrainSection data = section < sections.Count ? sections[section] : null;
				section++;
				string where = "terrain record " + i + " (" + records[i].Name + ")";
				if (data == null || data.Record != i || data.Start != end || data.End <= data.Start || data.End > terrain.Length)
				{
					return where + " has no section where the one before it ended";
				}
				if (BakedLevel.TerrainSection.HashOf(terrain, data.Start, data.End) != data.Hash)
				{
					return where + " does not have the terrain data it was baked from";
				}
				string reading = ValidateTerrain(records[i].Template, terrain, data, table.References);
				if (reading != null)
				{
					return where + " " + reading;
				}
				end = data.End;
			}
			if (section != sections.Count || end != terrain.Length)
			{
				return "its terrain data has " + terrain.Length + " bytes and " + sections.Count + " sections for " + section + " terrain records ending at " + end;
			}
			return null;
		}

		// The terrain reader (LevelLoader.ReadTerrain) can build this section on a
		// copy of this template: the template is a terrain with the children the
		// reader fills (their materials are made by e2dTerrain when the copy
		// wakes), the section reads to its end, and the textures it refers to by
		// index exist.
		private static string ValidateTerrain(GameObject template, byte[] terrain, BakedLevel.TerrainSection section, IReadOnlyList<Object> references)
		{
			Transform fill = template.transform.Find("_fill");
			Transform curve = template.transform.Find("_curve");
			if (template.GetComponent<e2dTerrain>() == null || fill == null || curve == null ||
				fill.GetComponent<MeshFilter>() == null || fill.GetComponent<Renderer>() == null || curve.GetComponent<MeshFilter>() == null)
			{
				return "has a template " + template.name + " that is not a terrain with _fill and _curve";
			}
			LevelLoader.TerrainScan scan;
			using (var stream = new MemoryStream(terrain, section.Start, section.End - section.Start, false))
			{
				try
				{
					scan = LevelLoader.ScanTerrain(new BinaryReader(stream));
				}
				catch (Exception exception) when (exception is EndOfStreamException || exception is InvalidDataException)
				{
					return "has a section the terrain reader cannot read";
				}
				if (stream.Position != stream.Length)
				{
					return "has a section the terrain reader stops reading " + (stream.Length - stream.Position) + " bytes before its end";
				}
			}
			if (references == null || references.Count == 0)
			{
				return "uses textures by index, but the level has no references";
			}
			foreach (int index in scan.FillTextures.Concat(scan.CurveTextures))
			{
				if (index < 0 || index >= references.Count)
				{
					return "refers to texture " + index + " of the level's " + references.Count;
				}
			}
			// The reader casts with `as`, which would leave the texture empty.
			foreach (int index in scan.FillTextures.Where(i => !(references[i] is Texture2D)))
			{
				return "uses reference " + index + " as its fill texture, which is not a Texture2D";
			}
			foreach (int index in scan.CurveTextures.Where(i => !(references[i] is Texture)))
			{
				return "uses reference " + index + " as a curve texture, which is not a Texture";
			}
			Transform collider = template.transform.Find(e2dConstants.COLLIDER_MESH_NAME);
			if (scan.Collision && (collider == null || collider.GetComponent<MeshCollider>() == null))
			{
				return "builds a collider, but its template " + template.name + " has no " + e2dConstants.COLLIDER_MESH_NAME + " with a MeshCollider";
			}
			return null;
		}

		private static int ValidateRecord(IReadOnlyList<BakedLevel.Record> records, IReadOnlyList<BakedLevel.Override> overrides, int index, int depth, ref int overrideCount, ref string problem)
		{
			BakedLevel.Record record = records[index];
			string where = "record " + index + " (" + record.Name + ")";
			if (depth > 64)
			{
				problem = where + " is nested deeper than any level";
				return records.Count;
			}
			if (record.ChildCount < 0)
			{
				problem = where + " has a negative number of children";
				return records.Count;
			}
			if (record.ChildCount > 0)
			{
				if (record.Template != null)
				{
					problem = where + " groups records but has a template";
					return records.Count;
				}
				int next = index + 1;
				for (int i = 0; i < record.ChildCount && problem == null; i++)
				{
					if (next >= records.Count)
					{
						problem = where + " groups " + record.ChildCount + " records, more than the table has after it";
						return records.Count;
					}
					next = ValidateRecord(records, overrides, next, depth + 1, ref overrideCount, ref problem);
				}
				return next;
			}
			if (record.Template == null)
			{
				problem = where + " has no template";
				return records.Count;
			}
			if (record.Data != LevelLoader.DataType.None && record.Data != LevelLoader.DataType.Terrain && record.Data != LevelLoader.DataType.PrefabOverrides)
			{
				problem = where + " has an unknown data type " + (int)record.Data;
				return records.Count;
			}
			if (record.Data == LevelLoader.DataType.PrefabOverrides)
			{
				BakedLevel.Override data = overrideCount < overrides.Count ? overrides[overrideCount] : null;
				overrideCount++;
				problem = data == null || data.Record != index || data.Object == null
					? where + " has no baked object"
					: ValidateOverride(record, data, where);
			}
			return index + 1;
		}

		// The baked object must still be its template with the level's values:
		// at the template root's place (Unity overrides it on every nested
		// instance, so a template moved since the bake does not move it), with
		// the template's children and components (the level data can only add
		// components), and in the Editor still an instance of the template.
		private static string ValidateOverride(BakedLevel.Record record, BakedLevel.Override data, string where)
		{
			GameObject template = record.Template;
			if (!SamePlace(template.transform, data.Object.transform))
			{
				return where + " does not start where its template " + template.name + " does";
			}
			string shape = SameShape(template.transform, data.Object.transform, ".");
			if (shape != null)
			{
				return where + " is not shaped like its template " + template.name + ": " + shape;
			}
#if UNITY_EDITOR
			if (UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(data.Object) != template)
			{
				return where + " is not an instance of its template " + template.name;
			}
#endif
			foreach (BakedLevel.EngineValue value in data.LevelValues)
			{
				Component target = value.Target;
				if (target == null)
				{
					return where + " sets " + value.Member + " on a component its template no longer has";
				}
				if (target.transform != data.Object.transform && !target.transform.IsChildOf(data.Object.transform))
				{
					return where + " sets " + value.Member + " on a component of another object";
				}
				if (!Holds(target, value.Member))
				{
					return where + " sets " + value.Member + " on a " + target.GetType().Name;
				}
			}
			return null;
		}

		// The same children, each with the template's components in its order;
		// components the level data added follow them.
		private static string SameShape(Transform template, Transform baked, string path)
		{
			if (template.childCount != baked.childCount)
			{
				return path + " has " + baked.childCount + " children, its template " + template.childCount;
			}
			Component[] a = template.GetComponents<Component>();
			Component[] b = baked.GetComponents<Component>();
			if (b.Length < a.Length)
			{
				return path + " lacks components of its template";
			}
			for (int i = 0; i < a.Length; i++)
			{
				if (a[i] == null || b[i] == null || a[i].GetType() != b[i].GetType())
				{
					return path + " has a " + (b[i] != null ? b[i].GetType().Name : "missing script") + " where its template has a " + (a[i] != null ? a[i].GetType().Name : "missing script");
				}
			}
			for (int i = 0; i < template.childCount; i++)
			{
				string child = SameShape(template.GetChild(i), baked.GetChild(i), path == "." ? template.GetChild(i).name : path + "/" + template.GetChild(i).name);
				if (child != null)
				{
					return child;
				}
			}
			return null;
		}

		// Whether the engine value is one this component has.
		private static bool Holds(Component component, BakedLevel.EngineMember member)
		{
			switch (member)
			{
				case BakedLevel.EngineMember.LocalPosition:
				case BakedLevel.EngineMember.LocalRotation:
				case BakedLevel.EngineMember.LocalScale:
					return component is Transform;
				case BakedLevel.EngineMember.BoxColliderCenter:
				case BakedLevel.EngineMember.BoxColliderSize:
					return component is BoxCollider;
				case BakedLevel.EngineMember.RigidbodyIsKinematic:
					return component is Rigidbody;
				case BakedLevel.EngineMember.BehaviourEnabled:
					return component is Behaviour;
				case BakedLevel.EngineMember.CameraBackgroundColor:
				case BakedLevel.EngineMember.CameraOrthographicSize:
					return component is Camera;
				case BakedLevel.EngineMember.ParticleStartLifetime:
				case BakedLevel.EngineMember.ParticleStartSpeed:
					return component is ParticleSystem;
			}
			return false;
		}

		private sealed class Loading
		{
			private readonly BakedLevel m_level;
			private readonly LevelLoader m_loader;
			private readonly BinaryReader m_terrain;
			private int m_overridesUsed;
			private int m_sectionsUsed;
			private GameObject m_staging;

			public Loading(BakedLevel level, LevelLoader loader, BinaryReader terrain)
			{
				m_level = level;
				m_loader = loader;
				m_terrain = terrain;
			}

			// Loads the record at index, and the records it groups; returns the
			// index of the next record.
			public int LoadRecord(int index, GameObject parent)
			{
				BakedLevel.Record record = m_level.Records[index];
				if (record.ChildCount > 0)
				{
					GameObject group = LevelLoader.CreateGroup(record.Name, parent, record.Position);
					int next = index + 1;
					for (int i = 0; i < record.ChildCount; i++)
					{
						next = LoadRecord(next, group);
					}
					return next;
				}
				if (record.Data == LevelLoader.DataType.PrefabOverrides)
				{
					LoadOverrides(index, record, parent);
				}
				else if (record.Data == LevelLoader.DataType.Terrain)
				{
					// Validate checked the section's bytes; the reader must start at
					// it and read exactly it.
					BakedLevel.TerrainSection section = m_level.TerrainSections[m_sectionsUsed++];
					if (m_terrain.BaseStream.Position != section.Start)
					{
						throw new InvalidOperationException("terrain record " + index + " (" + record.Name + ") starts at byte " + m_terrain.BaseStream.Position + " of its terrain data, not " + section.Start);
					}
					m_loader.LoadPrefabInstance(index, record.Template, record.Name, parent, record.Position, record.Euler, record.Scale, record.Data, m_terrain, m_level.References);
					if (m_terrain.BaseStream.Position != section.End)
					{
						throw new InvalidOperationException("terrain record " + index + " (" + record.Name + ") read " + (m_terrain.BaseStream.Position - section.Start) + " bytes of its " + (section.End - section.Start));
					}
				}
				else
				{
					m_loader.LoadPrefabInstance(index, record.Template, record.Name, parent, record.Position, record.Euler, record.Scale, record.Data, m_terrain, m_level.References);
				}
				return index + 1;
			}

			private void LoadOverrides(int index, BakedLevel.Record record, GameObject parent)
			{
				// As LevelLoader.LoadPrefabInstance.
				PointLightSource.RecordBeingLoaded = index;
				BakedLevel.Override data = m_level.Overrides[m_overridesUsed++];
				if (m_staging == null)
				{
					m_staging = new GameObject("BakedLevelLoaderInactiveRoot");
					m_staging.SetActive(false);
				}
				GameObject template = record.Template;
				// The copy wakes as the binary loader's copy of the template does:
				// at the scene root, named "<template>(Clone)", with no parent
				// change after it woke. It is made asleep below the inactive
				// staging object, keeps its template's active state, moves to the
				// root while it is inactive itself, and wakes there.
				GameObject obj = Object.Instantiate(data.Object, m_staging.transform, false);
				Transform transform = obj.transform;
				bool active = obj.activeSelf;
				obj.SetActive(false);
				obj.name = template.name + "(Clone)";
				transform.SetParent(null, false);
				obj.SetActive(active);
				obj.name = record.Name;
				if (parent != null)
				{
					transform.parent = parent.transform;
				}
				transform.position = record.Position;
				transform.rotation = Quaternion.Euler(record.Euler);
				transform.localScale = record.Scale;
				foreach (BakedLevel.EngineValue value in data.LevelValues)
				{
					Set(data.Object, obj, value, index);
				}
				if (!Same(transform.localPosition, data.FinalPosition) || !Same(transform.localScale, data.FinalScale) ||
					!Same(new Vector4(transform.localRotation.x, transform.localRotation.y, transform.localRotation.z, transform.localRotation.w),
						new Vector4(data.FinalRotation.x, data.FinalRotation.y, data.FinalRotation.z, data.FinalRotation.w)))
				{
					throw new InvalidOperationException("record " + index + " (" + record.Name + ") did not end where the binary loader put it in the bake");
				}
				LevelLoader.MarkTemplate(index, obj);
				MessageDispatch.Send<MonoBehaviour>(obj, LevelLoader.SendDataLoaded);
			}

			public void DestroyStaging()
			{
				if (m_staging != null)
				{
					Object.DestroyImmediate(m_staging);
					m_staging = null;
				}
			}
		}

		private static bool SamePlace(Transform a, Transform b)
		{
			return Same(a.localPosition, b.localPosition) && Same(a.localScale, b.localScale) &&
				Same(new Vector4(a.localRotation.x, a.localRotation.y, a.localRotation.z, a.localRotation.w),
					new Vector4(b.localRotation.x, b.localRotation.y, b.localRotation.z, b.localRotation.w));
		}

		private static bool Same(Vector4 a, Vector4 b)
		{
			return BitConverter.SingleToInt32Bits(a.x) == BitConverter.SingleToInt32Bits(b.x) &&
				BitConverter.SingleToInt32Bits(a.y) == BitConverter.SingleToInt32Bits(b.y) &&
				BitConverter.SingleToInt32Bits(a.z) == BitConverter.SingleToInt32Bits(b.z) &&
				BitConverter.SingleToInt32Bits(a.w) == BitConverter.SingleToInt32Bits(b.w);
		}

		// Sets an engine value on the copy: on the component at the place in the
		// copy where the value's target is in the baked object now, so a template
		// edit that moves or adds components moves the value with its target.
		private static void Set(GameObject baked, GameObject copy, BakedLevel.EngineValue value, int record)
		{
			Component target = value.Target;
			var path = new List<int>();
			for (Transform current = target.transform; current != baked.transform; current = current.parent)
			{
				path.Add(current.GetSiblingIndex());
			}
			Transform counterpart = copy.transform;
			for (int i = path.Count - 1; i >= 0; i--)
			{
				if (path[i] >= counterpart.childCount)
				{
					throw new InvalidOperationException("record " + record + " (" + copy.name + ") lost the object its " + value.Member + " is set on while it woke");
				}
				counterpart = counterpart.GetChild(path[i]);
			}
			Component[] components = counterpart.GetComponents<Component>();
			int index = Array.IndexOf(target.GetComponents<Component>(), target);
			if (index < 0 || index >= components.Length || components[index] == null || components[index].GetType() != target.GetType())
			{
				throw new InvalidOperationException("record " + record + " (" + copy.name + ") has no " + target.GetType().Name + " for its " + value.Member + " after it woke");
			}
			Write(components[index], value.Member, value.Value);
		}

		// The engine value ObjectDeserializer sets for this name, if it is one.
		public static bool TryGetMember(Component component, string name, out BakedLevel.EngineMember member)
		{
			switch (component)
			{
				case Transform _ when name == "m_LocalPosition":
					member = BakedLevel.EngineMember.LocalPosition;
					return true;
				case Transform _ when name == "m_LocalRotation":
					member = BakedLevel.EngineMember.LocalRotation;
					return true;
				case Transform _ when name == "m_LocalScale":
					member = BakedLevel.EngineMember.LocalScale;
					return true;
				case BoxCollider _ when name == "m_Center":
					member = BakedLevel.EngineMember.BoxColliderCenter;
					return true;
				case BoxCollider _ when name == "m_Size":
					member = BakedLevel.EngineMember.BoxColliderSize;
					return true;
				case Rigidbody _ when name == "isKinematic":
					member = BakedLevel.EngineMember.RigidbodyIsKinematic;
					return true;
				case Camera _ when name == "m_BackGroundColor":
					member = BakedLevel.EngineMember.CameraBackgroundColor;
					return true;
				case Camera _ when name == "orthographic size":
					member = BakedLevel.EngineMember.CameraOrthographicSize;
					return true;
				case Behaviour _ when name == "m_Enabled":
					member = BakedLevel.EngineMember.BehaviourEnabled;
					return true;
				case ParticleSystem _ when name == "InitialModule.startLifetime":
					member = BakedLevel.EngineMember.ParticleStartLifetime;
					return true;
				case ParticleSystem _ when name == "InitialModule.startSpeed":
					member = BakedLevel.EngineMember.ParticleStartSpeed;
					return true;
			}
			member = default;
			return false;
		}

		public static Vector4 Read(Component component, BakedLevel.EngineMember member)
		{
			switch (member)
			{
				case BakedLevel.EngineMember.LocalPosition:
					return ((Transform)component).localPosition;
				case BakedLevel.EngineMember.LocalRotation:
					Quaternion rotation = ((Transform)component).localRotation;
					return new Vector4(rotation.x, rotation.y, rotation.z, rotation.w);
				case BakedLevel.EngineMember.LocalScale:
					return ((Transform)component).localScale;
				case BakedLevel.EngineMember.BoxColliderCenter:
					return ((BoxCollider)component).center;
				case BakedLevel.EngineMember.BoxColliderSize:
					return ((BoxCollider)component).size;
				case BakedLevel.EngineMember.RigidbodyIsKinematic:
					return new Vector4(((Rigidbody)component).isKinematic ? 1f : 0f, 0f);
				case BakedLevel.EngineMember.BehaviourEnabled:
					return new Vector4(((Behaviour)component).enabled ? 1f : 0f, 0f);
				case BakedLevel.EngineMember.CameraBackgroundColor:
					return ((Camera)component).backgroundColor;
				case BakedLevel.EngineMember.CameraOrthographicSize:
					return new Vector4(((Camera)component).orthographicSize, 0f);
				case BakedLevel.EngineMember.ParticleStartLifetime:
					return new Vector4(((ParticleSystem)component).main.startLifetimeMultiplier, 0f);
				case BakedLevel.EngineMember.ParticleStartSpeed:
					return new Vector4(((ParticleSystem)component).main.startSpeedMultiplier, 0f);
			}
			throw new ArgumentOutOfRangeException(nameof(member));
		}

		public static void Write(Component component, BakedLevel.EngineMember member, Vector4 value)
		{
			switch (member)
			{
				case BakedLevel.EngineMember.LocalPosition:
					((Transform)component).localPosition = value;
					return;
				case BakedLevel.EngineMember.LocalRotation:
					((Transform)component).localRotation = new Quaternion(value.x, value.y, value.z, value.w);
					return;
				case BakedLevel.EngineMember.LocalScale:
					((Transform)component).localScale = value;
					return;
				case BakedLevel.EngineMember.BoxColliderCenter:
					((BoxCollider)component).center = value;
					return;
				case BakedLevel.EngineMember.BoxColliderSize:
					((BoxCollider)component).size = value;
					return;
				case BakedLevel.EngineMember.RigidbodyIsKinematic:
					((Rigidbody)component).isKinematic = value.x != 0f;
					return;
				case BakedLevel.EngineMember.BehaviourEnabled:
					((Behaviour)component).enabled = value.x != 0f;
					return;
				case BakedLevel.EngineMember.CameraBackgroundColor:
					((Camera)component).backgroundColor = value;
					return;
				case BakedLevel.EngineMember.CameraOrthographicSize:
					((Camera)component).orthographicSize = value.x;
					return;
				case BakedLevel.EngineMember.ParticleStartLifetime:
					ParticleSystem.MainModule lifetime = ((ParticleSystem)component).main;
					lifetime.startLifetimeMultiplier = value.x;
					return;
				case BakedLevel.EngineMember.ParticleStartSpeed:
					ParticleSystem.MainModule speed = ((ParticleSystem)component).main;
					speed.startSpeedMultiplier = value.x;
					return;
			}
			throw new ArgumentOutOfRangeException(nameof(member));
		}

		// The value ObjectDeserializer passes to the engine, in EngineValue's form.
		public static Vector4 Encode(object value)
		{
			switch (value)
			{
				case Vector3 v:
					return v;
				case Quaternion q:
					return new Vector4(q.x, q.y, q.z, q.w);
				case Color c:
					return c;
				case float f:
					return new Vector4(f, 0f);
				case bool b:
					return new Vector4(b ? 1f : 0f, 0f);
			}
			throw new ArgumentException("BakedLevelLoader: no engine value form for " + (value == null ? "null" : value.GetType().Name));
		}
	}
}
