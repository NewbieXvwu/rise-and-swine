using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

// Loads a level from its baked prefab (BakedLevel) instead of its binary data,
// for a LevelLoader set to LevelLoader.DataSource.Baked. LevelLoader calls it
// with the loading flag set, as it reads its binary data.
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
//    bit, as from the template), named "<template>(Clone)".
// 2. It is placed with the same Transform calls and values as LevelLoader.
// 3. The engine values the level data sets are set in the data's order
//    (LevelValues). PhysX keeps state from the place and shape a body had
//    when it was created and moved: a door created where it ends up gets a
//    different centre of mass and hinge anchor, in the last bits, than one
//    created at the template's place and turned there.
// 4. DynamicObject.LoaderRecord and OnDataLoaded, as LevelLoader.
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
		// The pilot levels are not in the episode bundles yet: the baker refers
		// to them by their project path, which only the Editor can load.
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

	public static void Load(BakedLevel level, LevelLoader loader)
	{
		byte[] terrain = level.Terrain != null ? level.Terrain.bytes : Array.Empty<byte>();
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
				if (stream.Position != stream.Length || loading.OverridesUsed != level.Overrides.Count)
				{
					Debug.LogError("BakedLevelLoader: " + level.SceneName + " left terrain data or prefab overrides unused; rebake the level.");
				}
			}
			finally
			{
				loading.DestroyStaging();
			}
		}
	}

	private sealed class Loading
	{
		private readonly BakedLevel m_level;
		private readonly LevelLoader m_loader;
		private readonly BinaryReader m_terrain;
		private GameObject m_staging;

		public Loading(BakedLevel level, LevelLoader loader, BinaryReader terrain)
		{
			m_level = level;
			m_loader = loader;
			m_terrain = terrain;
		}

		public int OverridesUsed { get; private set; }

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
			else
			{
				m_loader.LoadPrefabInstance(index, record.Template, record.Name, parent, record.Position, record.Euler, record.Scale, record.Data, m_terrain, m_level.References);
			}
			return index + 1;
		}

		private void LoadOverrides(int index, BakedLevel.Record record, GameObject parent)
		{
			BakedLevel.Override data = OverridesUsed < m_level.Overrides.Count ? m_level.Overrides[OverridesUsed] : null;
			if (data == null || data.Record != index)
			{
				throw new InvalidOperationException("BakedLevelLoader: record " + index + " (" + record.Name + ") of " + m_level.SceneName + " has no baked object; rebake the level.");
			}
			OverridesUsed++;
			if (m_staging == null)
			{
				m_staging = new GameObject("BakedLevelLoaderInactiveRoot");
				m_staging.SetActive(false);
			}
			GameObject template = record.Template;
			GameObject obj = Object.Instantiate(data.Object, m_staging.transform, false);
			Transform transform = obj.transform;
			RequireTemplatePlace(template, obj);
			obj.name = template.name + "(Clone)";
			transform.SetParent(null, false);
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
				Set(data.Object, obj, value);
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

	// The copy must wake where a copy of the template wakes, bit for bit: the
	// baked object keeps the template root's place from the bake, so a
	// template moved since then needs a rebake.
	private static void RequireTemplatePlace(GameObject template, GameObject obj)
	{
		if (!SamePlace(template.transform, obj.transform))
		{
			Debug.LogError("BakedLevelLoader: " + obj.name + " does not start where its template " + template.name + " does; rebake the level.");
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
	private static void Set(GameObject baked, GameObject copy, BakedLevel.EngineValue value)
	{
		Component target = value.Target;
		var path = new List<int>();
		Transform current = target != null ? target.transform : null;
		for (; current != null && current != baked.transform; current = current.parent)
		{
			path.Add(current.GetSiblingIndex());
		}
		if (current == null)
		{
			Debug.LogError("BakedLevelLoader: an engine value of " + baked.name + " refers to a component its template no longer has; rebake the level.");
			return;
		}
		Transform counterpart = copy.transform;
		for (int i = path.Count - 1; i >= 0; i--)
		{
			counterpart = counterpart.GetChild(path[i]);
		}
		Write(counterpart.GetComponents<Component>()[Array.IndexOf(target.GetComponents<Component>(), target)], value.Member, value.Value);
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
