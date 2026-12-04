using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

// Loads a level from its baked prefab (BakedLevel) instead of its binary data,
// for a LevelLoader set to LevelLoader.DataSource.Baked. LevelLoader calls it
// with the loading flag set, as it reads its binary data.
//
// The physics only stays the same if every object goes through what the
// binary loader does to it, so this repeats LevelLoader's steps record by
// record, in its order (never the whole prefab at once):
//
// 1. The copy wakes as the binary loader's copy of the template woke: at the
//    template root's place at the scene root, named "<template>(Clone)", with
//    the template's engine values (BakedLevel.Record.TemplateValues).
// 2. It is placed with the same Transform calls and values as LevelLoader.
// 3. The engine values the level data sets are set again in the data's
//    order (LevelValues). PhysX keeps state from the place and shape a body
//    had when it was created and moved: a door created where it ends up gets
//    a different centre of mass and hinge anchor, in the last bits, than one
//    created at the template's place and turned there.
// 4. DynamicObject.LoaderRecord, OnDataLoaded for a record that had prefab
//    overrides, and terrain colliders enabled at the end, as LevelLoader.
//
// What differs is what Awake and OnEnable see of MonoBehaviour fields: the
// level's values, where the binary loader's copies still had the template's
// when they woke. The baker's report lists those fields per type.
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

	public static void Load(BakedLevel level)
	{
		IReadOnlyList<BakedLevel.Record> records = level.Records;
		GameObject staging = null;
		try
		{
			int index = 0;
			while (index < records.Count)
			{
				index = LoadRecord(records, index, null, ref staging);
			}
		}
		finally
		{
			if (staging != null)
			{
				Object.DestroyImmediate(staging);
			}
		}
	}

	// Loads the record at index, and the records it groups; returns the index
	// of the next record.
	private static int LoadRecord(IReadOnlyList<BakedLevel.Record> records, int index, GameObject parent, ref GameObject staging)
	{
		BakedLevel.Record record = records[index];
		if (record.ChildCount > 0)
		{
			// As LevelLoader.ReadParentObject.
			GameObject group = new GameObject();
			group.name = record.Object.name;
			if (parent != null)
			{
				group.transform.parent = parent.transform;
			}
			group.transform.position = record.Position;
			int next = index + 1;
			for (int i = 0; i < record.ChildCount; i++)
			{
				next = LoadRecord(records, next, group, ref staging);
			}
			return next;
		}

		if (staging == null)
		{
			staging = new GameObject("BakedLevelLoaderInactiveRoot");
			staging.SetActive(false);
		}
		GameObject obj = Object.Instantiate(record.Object, staging.transform, false);
		Transform transform = obj.transform;
		transform.localPosition = record.TemplatePosition;
		transform.localRotation = record.TemplateRotation;
		transform.localScale = record.TemplateScale;
		foreach (BakedLevel.EngineValue value in record.TemplateValues)
		{
			Set(obj, value);
		}
		obj.name = record.TemplateName + "(Clone)";
		transform.SetParent(null, false);
		obj.name = record.Object.name;
		if (parent != null)
		{
			transform.parent = parent.transform;
		}
		transform.position = record.Position;
		transform.rotation = Quaternion.Euler(record.Euler);
		transform.localScale = record.Scale;
		foreach (BakedLevel.EngineValue value in record.LevelValues)
		{
			Set(obj, value);
		}
		RequirePlacedAsBaked(record, obj);
		LevelLoader.MarkTemplate(index, obj);
		if (record.SendsDataLoaded)
		{
			MessageDispatch.Send<MonoBehaviour>(obj, LevelLoader.SendDataLoaded);
		}
		if (record.LateColliders.Length > 0)
		{
			MeshCollider[] colliders = obj.GetComponentsInChildren<MeshCollider>(true);
			TerrainColliderCooking.Apply(obj);
			foreach (int collider in record.LateColliders)
			{
				colliders[collider].enabled = true;
			}
		}
		return index + 1;
	}

	// The copy must end where the baker saw the binary loader's copy: the same
	// local values, bit for bit, on every transform the record moves.
	private static void RequirePlacedAsBaked(BakedLevel.Record record, GameObject obj)
	{
		if (!SamePlace(record.Object.transform, obj.transform))
		{
			Debug.LogError("BakedLevelLoader: " + record.Object.name + " did not end where the baker placed it; rebake the level.");
			return;
		}
		foreach (BakedLevel.EngineValue value in record.LevelValues)
		{
			if (value.Member <= BakedLevel.EngineMember.LocalScale && !SamePlace(Find(record.Object, value.Path), Find(obj, value.Path)))
			{
				Debug.LogError("BakedLevelLoader: a child of " + record.Object.name + " did not end where the baker placed it; rebake the level.");
				return;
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

	private static Transform Find(GameObject root, int[] path)
	{
		Transform transform = root.transform;
		foreach (int child in path)
		{
			transform = transform.GetChild(child);
		}
		return transform;
	}

	private static void Set(GameObject root, BakedLevel.EngineValue value)
	{
		Write(Find(root, value.Path).GetComponents<Component>()[value.Component], value.Member, value.Value);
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
