using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class SpineCompactReferencesTests : NameGuardTest
{
	private static readonly Type Playback = Type.GetType("SpineCompactPlayback, Assembly-CSharp", true);
	private static readonly Type Renderer = Type.GetType("SpineBakedRenderer, Assembly-CSharp", true);
	private static readonly Type BoneOverride = Type.GetType("SpineCompactBoneOverride, Assembly-CSharp", true);
	private static readonly Type AnimationLoop = Type.GetType("AnimationLoop, Assembly-CSharp", true);
	private static readonly HashSet<Type> CompactTypes = new()
	{
		Playback,
		Renderer,
		BoneOverride,
		Type.GetType("SpineCompactSpecialBone, Assembly-CSharp", true),
	};

	[Test]
	public void CompactSpineReferencesAreWired()
	{
		var fields = new Dictionary<Type, Dictionary<string, Type>>();
		var failures = new List<string>();
		NameGuardAssets.ForEachPrefab(NameGuardAssets.Paths(".prefab"),
			(path, root) => CheckHierarchy(path, root, fields, failures));
		Assert.That(failures, Is.Empty, string.Join("\n", failures));
	}

	// Called by the Play Mode smoke test with the scene the game already loaded.
	public static string CheckLoadedScene(GameObject[] roots)
	{
		var fields = new Dictionary<Type, Dictionary<string, Type>>();
		var failures = new List<string>();
		foreach (GameObject root in roots)
		{
			CheckHierarchy(root.scene.path, root, fields, failures);
		}
		return failures.Count == 0 ? null : string.Join("\n", failures);
	}

	private static void CheckHierarchy(string path, GameObject root, Dictionary<Type, Dictionary<string, Type>> cache, List<string> failures)
	{
		foreach (MonoBehaviour component in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (component == null) continue;
			Type type = component.GetType();
			if (type.Namespace == "Spine.Unity")
			{
				failures.Add(path + ": " + NameGuardAssets.HierarchyPath(component.transform) + " still has " + type.Name + ".");
				continue;
			}
			if (!cache.TryGetValue(type, out var fields))
			{
				fields = ReadCompactFields(type);
				cache.Add(type, fields);
			}
			if (fields.Count == 0) continue;
			using var serialized = new SerializedObject(component);
			SerializedProperty property = serialized.GetIterator();
			while (property.Next(true))
			{
				if (property.depth != 0 || !fields.TryGetValue(property.name, out Type expected)) continue;
				bool optional = (type == BoneOverride && property.name == "ParentReference") ||
					(type == AnimationLoop && property.name == "compactAnimation" &&
					 serialized.FindProperty("skeletonAnimation").objectReferenceValue != null);
				if (property.isArray)
				{
					for (int i = 0; i < property.arraySize; i++)
					{
						CheckReference(path, component, property.GetArrayElementAtIndex(i), expected, false, failures);
					}
				}
				else
				{
					CheckReference(path, component, property, expected, optional, failures);
				}
			}
		}
	}

	private static void CheckReference(string path, MonoBehaviour owner, SerializedProperty property, Type expected, bool optional, List<string> failures)
	{
		UnityEngine.Object value = property.objectReferenceValue;
		if (value != null && expected.IsInstanceOfType(value)) return;
		if (value == null && optional && !property.objectReferenceEntityIdValue.IsValid()) return;
		failures.Add(path + ": " + NameGuardAssets.HierarchyPath(owner.transform) + " " +
			owner.GetType().Name + "." + property.propertyPath + " must resolve to " + expected.Name +
			(value == null ? "." : ", found " + value.GetType().Name + "."));
	}

	private static Dictionary<string, Type> ReadCompactFields(Type componentType)
	{
		var fields = new Dictionary<string, Type>(StringComparer.Ordinal);
		for (Type type = componentType; type != typeof(MonoBehaviour) && type != null; type = type.BaseType)
		{
			foreach (FieldInfo field in type.GetFields(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
			{
				if (field.IsInitOnly || field.IsDefined(typeof(NonSerializedAttribute), false) ||
					(!field.IsPublic && !field.IsDefined(typeof(SerializeField), false))) continue;
				Type target = field.FieldType;
				if (target.IsArray) target = target.GetElementType();
				else if (target.IsGenericType && target.GetGenericTypeDefinition() == typeof(List<>)) target = target.GetGenericArguments()[0];
				bool internalReference = (type == Playback && field.Name == "m_Clip") ||
					(type == Renderer && field.Name == "Material") ||
					(type == BoneOverride && (field.Name == "Source" || field.Name == "ParentReference"));
				if (internalReference || CompactTypes.Contains(target)) fields.Add(field.Name, target);
			}
		}
		return fields;
	}
}
