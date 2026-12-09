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
	/// OnAfterDeserialize). Only assets are loaded and fields read by
	/// reflection: no game code runs and no object is made.
	/// </summary>
	public sealed class PartIdInterningTests
	{
		private const string GameDataPath = "Assets/ScriptableObject/GameData.asset";
		private const string PartsProperty = "m_parts";
		private const string BasePartType = "BasePart";
		private const string PartIdField = "m_partId";

		[Test]
		public void EveryPrefabPartIdIsInterned()
		{
			Object gameData = AssetDatabase.LoadAssetAtPath<Object>(GameDataPath);
			Assert.IsNotNull(gameData, GameDataPath + " was not found");
			SerializedProperty parts = new SerializedObject(gameData).FindProperty(PartsProperty);
			Assert.IsNotNull(parts, "GameData has no " + PartsProperty);
			Assert.Greater(parts.arraySize, 0, "GameData." + PartsProperty + " is empty");
			var problems = new List<string>();
			for (int index = 0; index < parts.arraySize; index++)
			{
				var prefab = (GameObject)parts.GetArrayElementAtIndex(index).objectReferenceValue;
				Component part = prefab.GetComponent(BasePartType);
				ResourceId id = PartIdInterningTests.PartIdOf(part);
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
