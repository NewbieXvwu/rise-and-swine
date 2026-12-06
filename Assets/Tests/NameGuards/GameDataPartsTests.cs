using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// GameData.asset's part lists are identities stored by position. A skin is
/// saved as its position in its part's PartList (customPartIndex in contraption
/// XML, LastUsed_ in Settings.xml); lookups by part type take the first prefab
/// in m_parts; and random part draws walk m_parts and m_customParts in order.
/// The resource IDs note (I2) replaces the part enum without changing any of
/// these orders, so they are pinned in GameDataParts.txt. Read through
/// SerializedObject: the tests cannot reference Assembly-CSharp, and reading an
/// asset runs no game code.
/// </summary>
public class GameDataPartsTests : NameGuardTest
{
	private const string GameDataPath = "Assets/ScriptableObject/GameData.asset";
	private const string ExpectedPath = "Assets/Tests/NameGuards/GameDataParts.txt";

	[Test]
	public void PartListsMatchTheSnapshot()
	{
		List<string> expected = File.ReadAllLines(ExpectedPath)
			.Where(line => line.Length > 0 && !line.StartsWith("#"))
			.ToList();
		List<string> actual = GameDataPartsTests.PartLists();
		int first = 0;
		while (first < expected.Count && first < actual.Count && expected[first] == actual[first])
		{
			first++;
		}
		Assert.That(first == expected.Count && first == actual.Count,
			"GameData.asset's part lists differ from " + ExpectedPath + " at entry " + (first + 1) +
			": expected \"" + (first < expected.Count ? expected[first] : "(end)") +
			"\", found \"" + (first < actual.Count ? actual[first] : "(end)") +
			"\". Reordering them changes saved skins and the random part draws; update the snapshot only for a deliberate change.");
	}

	[Test]
	public void EveryPartTypeHasOnePrefab()
	{
		List<string> duplicates = GameDataPartsTests.PartLists()
			.Where(line => line.StartsWith("m_parts "))
			.Select(line => line.Split(' ')[2])
			.GroupBy(type => type)
			.Where(group => group.Count() > 1)
			.Select(group => group.Key + " (" + group.Count() + " prefabs)")
			.ToList();
		Assert.IsEmpty(duplicates, "GameData.m_parts has more than one prefab of a part type; lookups silently take the first:\n" + string.Join("\n", duplicates));
	}

	// The lines of GameDataParts.txt, read from the asset.
	private static List<string> PartLists()
	{
		Object gameData = AssetDatabase.LoadMainAssetAtPath(GameDataPath);
		Assert.IsNotNull(gameData, GameDataPath + " not found");
		List<string> lines = new List<string>();
		using (SerializedObject serialized = new SerializedObject(gameData))
		{
			SerializedProperty parts = serialized.FindProperty("m_parts");
			Assert.IsNotNull(parts, "GameData has no m_parts");
			for (int i = 0; i < parts.arraySize; i++)
			{
				GameObject prefab = parts.GetArrayElementAtIndex(i).objectReferenceValue as GameObject;
				Assert.IsNotNull(prefab, "GameData.m_parts[" + i + "] is not a prefab");
				lines.Add("m_parts " + prefab.name + " " + GameDataPartsTests.PartTypeOf(prefab));
			}
			SerializedProperty customParts = serialized.FindProperty("m_customParts");
			Assert.IsNotNull(customParts, "GameData has no m_customParts");
			for (int i = 0; i < customParts.arraySize; i++)
			{
				SerializedProperty entry = customParts.GetArrayElementAtIndex(i);
				string type = GameDataPartsTests.EnumName(entry.FindPropertyRelative("partType"));
				SerializedProperty list = entry.FindPropertyRelative("customParts");
				for (int j = 0; j < list.arraySize; j++)
				{
					Object part = list.GetArrayElementAtIndex(j).objectReferenceValue;
					Assert.IsNotNull(part, "GameData.m_customParts[" + i + "].customParts[" + j + "] is missing");
					// customPartIndex counts from 1; 0 is the part's own prefab.
					lines.Add("custom " + type + " " + (j + 1) + " " + part.name);
				}
			}
		}
		return lines;
	}

	// The part type the prefab's part component (BasePart) stores.
	private static string PartTypeOf(GameObject prefab)
	{
		foreach (MonoBehaviour component in prefab.GetComponents<MonoBehaviour>())
		{
			if (component == null)
			{
				continue;
			}
			using (SerializedObject serialized = new SerializedObject(component))
			{
				SerializedProperty partType = serialized.FindProperty("m_partType");
				if (partType != null)
				{
					return GameDataPartsTests.EnumName(partType);
				}
			}
		}
		Assert.Fail(prefab.name + " has no component with m_partType");
		return null;
	}

	private static string EnumName(SerializedProperty property)
	{
		Assert.AreEqual(SerializedPropertyType.Enum, property.propertyType, property.propertyPath + " is not an enum");
		return property.enumValueIndex >= 0 ? property.enumNames[property.enumValueIndex] : property.intValue.ToString();
	}
}
