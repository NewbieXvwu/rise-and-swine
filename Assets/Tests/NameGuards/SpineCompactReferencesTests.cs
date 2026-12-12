using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Tests.NameGuards;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Checks that the baked Spine prefabs' references are wired.</summary>
public sealed class SpineCompactReferencesTests : NameGuardTest
{
	private static readonly Dictionary<string, Type> s_referenceTypes = new()
	{
		["PPtr<$SpineCompactPlayback>"] = Type.GetType("RiseAndSwine.SpineBake.SpineCompactPlayback, Assembly-CSharp", true),
		["PPtr<$SpineBakedRenderer>"] = Type.GetType("RiseAndSwine.SpineBake.SpineBakedRenderer, Assembly-CSharp", true),
		["PPtr<$SpineCompactBoneOverride>"] = Type.GetType("RiseAndSwine.SpineBake.SpineCompactBoneOverride, Assembly-CSharp", true),
		["PPtr<$SpineCompactSpecialBone>"] = Type.GetType("RiseAndSwine.SpineBake.SpineCompactSpecialBone, Assembly-CSharp", true),
	};
	private static readonly FieldInfo s_runtimeData = s_referenceTypes["PPtr<$SpineCompactPlayback>"]
		.GetField("m_Data", BindingFlags.Instance | BindingFlags.NonPublic);

	[Test]
	public void CompactSpineReferencesAreWired()
	{
		var failures = new List<string>();
		NameGuardAssets.ForEachPrefab(NameGuardAssets.Paths(".prefab"),
			(path, root) => CheckHierarchy(path, root, failures));
		Assert.That(failures, Is.Empty, string.Join("\n", failures));
	}

	public static string CheckLoadedScenes()
	{
		var failures = new List<string>();
		for (int index = 0; index < SceneManager.sceneCount; index++)
		{
			Scene scene = SceneManager.GetSceneAt(index);
			if (scene.isLoaded)
			{
				foreach (GameObject root in scene.GetRootGameObjects())
				{
					CheckHierarchy(scene.path, root, failures);
				}
			}
		}
		foreach (Transform transform in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
		{
			Scene scene = transform.gameObject.scene;
			if (!scene.IsValid() || scene.name != "DontDestroyOnLoad") continue;
			foreach (GameObject root in scene.GetRootGameObjects())
			{
				CheckHierarchy(scene.name, root, failures);
			}
			break;
		}
		return failures.Count == 0 ? null : string.Join("\n", failures);
	}

	private static void CheckHierarchy(string path, GameObject root, List<string> failures)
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
			using var serialized = new SerializedObject(component);
			SerializedProperty property = serialized.GetIterator();
			while (property.Next(true))
			{
				if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
				bool optional = false;
				if (!s_referenceTypes.TryGetValue(property.type, out Type expected))
				{
					switch (type.Name, property.propertyPath)
					{
						case ("SpineCompactPlayback", "m_Clip"):
							expected = typeof(TextAsset);
								optional = s_runtimeData.GetValue(component) is byte[] { Length: > 0 };
							break;
						case ("SpineBakedRenderer", "Material"):
							expected = typeof(Material);
							break;
						case ("SpineCompactBoneOverride", "Source" or "ParentReference"):
							expected = typeof(Transform);
							optional = true;
							break;
						default:
								UnityEngine.Object reference = property.objectReferenceValue;
								// Not Unity's == null: a destroyed object the property still
								// returns keeps its managed type and must fail CheckReference.
								if (ReferenceEquals(reference, null) || !s_referenceTypes.ContainsValue(reference.GetType())) continue;
								expected = reference.GetType();
								break;
					}
				}
				CheckReference(path, component, property, expected, optional, failures);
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

}
