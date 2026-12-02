#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

// A conversion deletes an Animation component. A typed serialized field that
// pointed at it is then written as fileID: 0; the game compiles and the field
// silently stops working. Sweep every prefab and scene YAML for Animation or
// AnimationPlayback fields whose value is exactly null.
public sealed class AnimationReferenceNullGuardTests : NameGuardTest
{
	// Compared once against pre-A2 f24cde47 (dc273c77^1): no current
	// Animation/AnimationPlayback field is null there and non-null here.
	// Add an entry only when the original game data really has this field
	// null, with a short reason in the comment above it.
	private static readonly HashSet<string> AllowedNullFields = new HashSet<string>(StringComparer.Ordinal)
	{
	};

	private static readonly Dictionary<string, Type> ScriptTypes = new Dictionary<string, Type>(StringComparer.Ordinal);

	[Test]
	public void AnimationTypedFieldsAreNotNull()
	{
		var failures = new List<string>();
		foreach (string path in NameGuardAssets.Paths(".prefab").Concat(NameGuardAssets.Paths(".unity")))
		{
			string text = File.ReadAllText(path);
			foreach (Match block in Regex.Matches(text, @"(?ms)^--- !u!114 &(\d+)\n(.*?)(?=^--- !u!|\z)"))
			{
				Match script = Regex.Match(block.Groups[2].Value, @"m_Script: \{fileID: 11500000, guid: ([0-9a-f]+)");
				if (!script.Success)
				{
					continue;
				}
				Type type = ScriptType(script.Groups[1].Value);
				if (type == null)
				{
					continue;
				}
				foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
				{
					if (field.FieldType != typeof(Animation) && field.FieldType != typeof(AnimationPlayback))
					{
						continue;
					}
					Match value = Regex.Match(block.Groups[2].Value, @"^  " + Regex.Escape(field.Name) + @": \{fileID: 0\}\s*$", RegexOptions.Multiline);
					if (!value.Success)
					{
						continue;
					}
					string key = path + "|" + block.Groups[1].Value + "|" + field.Name;
					if (!AllowedNullFields.Contains(key))
					{
						int line = text.Substring(0, block.Groups[2].Index + value.Index).Count(c => c == '\n') + 1;
						failures.Add(path + ":" + line + " " + type.Name + "." + field.Name);
					}
				}
			}
		}
		Assert.IsEmpty(failures, "Animation-typed serialized fields became null:\n" + string.Join("\n", failures));
	}

	private static Type ScriptType(string guid)
	{
		if (ScriptTypes.TryGetValue(guid, out Type type))
		{
			return type;
		}
		string path = AssetDatabase.GUIDToAssetPath(guid);
		MonoScript script = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<MonoScript>(path);
		ScriptTypes[guid] = type = script ? script.GetClass() : null;
		return type;
	}
}
#endif
