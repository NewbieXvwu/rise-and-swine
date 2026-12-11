using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.Tests.Parts
{
	/// <summary>
	/// Invariant 8 of the resource IDs note: the IDs the game compares are
	/// interned, so equality succeeds on the reference. Since I2-7a a part's
	/// ID comes from its prefab, so every prefab of GameData.m_parts must hold
	/// the interned string once Unity has loaded it (ResourceId interns in
	/// OnAfterDeserialize), skins included. Only assets are loaded and fields
	/// read by reflection: no game code runs and no object is made.
	/// </summary>
	public sealed class PartIdInterningTests
	{
		private const string GameDataPath = "Assets/ScriptableObject/GameData.asset";
		private const string PartsProperty = "m_parts";
		private const string CustomPartsProperty = "m_customParts";
		private const string SkinListProperty = "customParts";
		private const string BasePartType = "BasePart";
		private const string PartIdField = "m_partId";

		[Test]
		public void EveryPrefabPartIdIsInterned()
		{
			var problems = new List<string>();
			foreach (GameObject prefab in PartIdInterningTests.PartPrefabs())
			{
				ResourceId id = PartIdInterningTests.PartIdOf(prefab.GetComponent(BasePartType));
				string stored = id.ToString();
				if (!id.IsValid)
				{
					problems.Add(prefab.name + " has no valid ID ('" + stored + "')");
				}
				else if (!ReferenceEquals(stored, string.IsInterned(stored)))
				{
					problems.Add(prefab.name + ": '" + stored + "' is not the interned string");
				}
			}
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		// The skins of a part are prefabs of their own with the part's ID, each
		// deserialized into a string of its own. Interning the copy the callback
		// gets would put the first of them in the pool and leave the others as
		// they were; so every prefab with the same ID holding the same string
		// shows that the interned string was written back into the field.
		[Test]
		public void PrefabsWithTheSameIdShareOneString()
		{
			var first = new Dictionary<string, (string Value, string Prefab)>();
			var problems = new List<string>();
			int shared = 0;
			foreach (GameObject prefab in PartIdInterningTests.PartPrefabs())
			{
				string stored = PartIdInterningTests.PartIdOf(prefab.GetComponent(BasePartType)).ToString();
				if (!first.TryGetValue(stored, out var seen))
				{
					first[stored] = (stored, prefab.name);
					continue;
				}
				shared++;
				if (!ReferenceEquals(seen.Value, stored))
				{
					problems.Add(prefab.name + " and " + seen.Prefab + " hold '" + stored + "' in two strings");
				}
			}
			Assert.Greater(shared, 0, "no two part prefabs share an ID; the test shows nothing");
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		// The prefabs of GameData.m_parts and of every skin list in m_customParts.
		private static List<GameObject> PartPrefabs()
		{
			Object gameData = AssetDatabase.LoadAssetAtPath<Object>(GameDataPath);
			Assert.IsNotNull(gameData, GameDataPath + " was not found");
			var serialized = new SerializedObject(gameData);
			SerializedProperty parts = serialized.FindProperty(PartsProperty);
			Assert.IsNotNull(parts, "GameData has no " + PartsProperty);
			Assert.Greater(parts.arraySize, 0, "GameData." + PartsProperty + " is empty");
			var prefabs = new List<GameObject>();
			for (int index = 0; index < parts.arraySize; index++)
			{
				prefabs.Add(PartIdInterningTests.PrefabOf(parts.GetArrayElementAtIndex(index).objectReferenceValue));
			}
			SerializedProperty customParts = serialized.FindProperty(CustomPartsProperty);
			Assert.IsNotNull(customParts, "GameData has no " + CustomPartsProperty);
			for (int index = 0; index < customParts.arraySize; index++)
			{
				SerializedProperty list = customParts.GetArrayElementAtIndex(index).FindPropertyRelative(SkinListProperty);
				for (int skin = 0; skin < list.arraySize; skin++)
				{
					prefabs.Add(PartIdInterningTests.PrefabOf(list.GetArrayElementAtIndex(skin).objectReferenceValue));
				}
			}
			return prefabs;
		}

		// m_parts holds the prefabs, a skin list their part components.
		private static GameObject PrefabOf(Object reference)
		{
			GameObject prefab = reference as GameObject;
			if (prefab == null && reference is Component component)
			{
				prefab = component.gameObject;
			}
			Assert.IsNotNull(prefab, "GameData lists a part that is neither a prefab nor a component: " + reference);
			return prefab;
		}

		// The serialized field itself, not BasePart.Id, so no game code runs.
		private static ResourceId PartIdOf(Component part)
		{
			for (System.Type type = part.GetType(); type != null; type = type.BaseType)
			{
				FieldInfo field = type.GetField(PartIdField, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
				if (field != null)
				{
					return (ResourceId)field.GetValue(part);
				}
			}
			Assert.Fail(part.GetType().Name + " has no " + PartIdField);
			return ResourceId.None;
		}
	}
}
