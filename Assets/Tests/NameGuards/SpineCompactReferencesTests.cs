using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Serialization;

public sealed class SpineCompactReferencesTests : NameGuardTest
{
	private static readonly HashSet<Type> CompactTypes = new()
	{
		Type.GetType("SpineCompactPlayback, Assembly-CSharp", throwOnError: true),
		Type.GetType("SpineBakedRenderer, Assembly-CSharp", throwOnError: true),
		Type.GetType("SpineCompactBoneOverride, Assembly-CSharp", throwOnError: true),
		Type.GetType("SpineCompactSpecialBone, Assembly-CSharp", throwOnError: true),
	};

	// Keys are (asset path, MonoBehaviour file ID, field name). Each exception
	// must document how the consumer handles the intentional null.
	private static readonly Dictionary<(string, string, string), string> AllowedNulls = new();

	[Test]
	public void CompactSpineReferencesAreWired()
	{
		var fieldsByScript = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
		var failures = new List<string>();
		foreach (string extension in new[] { ".unity", ".prefab" })
		{
			foreach (string asset in NameGuardAssets.Paths(extension))
			{
				CheckAsset(asset, fieldsByScript, failures);
			}
		}
		Assert.That(failures, Is.Empty, string.Join("\n", failures));
	}

	// Unity writes these fields as a flow mapping or as an indentless sequence
	// of mappings. Read the MonoBehaviour documents without opening the scene.
	private static void CheckAsset(string asset, Dictionary<string, HashSet<string>> fieldsByScript, List<string> failures)
	{
		const string MonoBehaviourHeader = "--- !u!114 &";
		const string ScriptField = "  m_Script: ";
		const string NullReference = "{fileID: 0}";
		string fileId = null;
		HashSet<string> fields = null;
		string field = null;
		int number = 0;
		string assetFile = Path.Combine(Application.dataPath, asset.Substring("Assets/".Length));
		foreach (string line in File.ReadLines(assetFile))
		{
			number++;
			if (line.StartsWith("--- ", StringComparison.Ordinal))
			{
				fileId = line.StartsWith(MonoBehaviourHeader, StringComparison.Ordinal) ? line.Substring(MonoBehaviourHeader.Length) : null;
				fields = null;
				field = null;
				continue;
			}
			if (fileId == null) continue;
			if (line.StartsWith(ScriptField, StringComparison.Ordinal))
			{
				int start = line.IndexOf("guid: ", StringComparison.Ordinal);
				if (start < 0) continue;
				string guid = line.Substring(start + 6, 32);
				if (!fieldsByScript.TryGetValue(guid, out fields))
				{
					fields = ReadCompactFields(guid);
					fieldsByScript.Add(guid, fields);
				}
				continue;
			}
			if (fields == null || fields.Count == 0 || line.Length < 3 || line[0] != ' ' || line[1] != ' ' || line[2] == ' ') continue;

			string value;
			if (line.StartsWith("  - ", StringComparison.Ordinal))
			{
				value = line.Substring(4);
			}
			else
			{
				int colon = line.IndexOf(':', 2);
				if (colon < 0) continue;
				field = line.Substring(2, colon - 2);
				value = line.Substring(colon + 1).Trim();
			}
			if (value == NullReference && field != null && fields.Contains(field) &&
				!AllowedNulls.ContainsKey((asset, fileId, field)))
			{
				failures.Add($"{asset}:{number} (MonoBehaviour {fileId}): {field} has a null compact Spine reference.");
			}
		}
	}

	private static HashSet<string> ReadCompactFields(string guid)
	{
		var names = new HashSet<string>(StringComparer.Ordinal);
		string scriptPath = AssetDatabase.GUIDToAssetPath(guid);
		Type type = AssetDatabase.LoadAssetAtPath<MonoScript>(scriptPath)?.GetClass();
		for (; type != null && type != typeof(MonoBehaviour) && typeof(MonoBehaviour).IsAssignableFrom(type); type = type.BaseType)
		{
			foreach (FieldInfo field in type.GetFields(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
			{
				if (field.IsInitOnly || field.IsDefined(typeof(NonSerializedAttribute), false) ||
					(!field.IsPublic && !field.IsDefined(typeof(SerializeField), false))) continue;
				Type fieldType = field.FieldType;
				if (fieldType.IsArray) fieldType = fieldType.GetElementType();
				else if (fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(List<>)) fieldType = fieldType.GetGenericArguments()[0];
				if (!CompactTypes.Contains(fieldType)) continue;
				names.Add(field.Name);
				foreach (var alias in field.GetCustomAttributes<FormerlySerializedAsAttribute>()) names.Add(alias.oldName);
			}
		}
		return names;
	}
}
