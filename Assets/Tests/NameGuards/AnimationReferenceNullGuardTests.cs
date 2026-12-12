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

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>Checks that no animation field was left pointing at a deleted component.</summary>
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
			Type handlerType = Type.GetType("RiseAndSwine.Presentation.AnimationHandler, Assembly-CSharp", true);
			var handlerPrefabs = new HashSet<string>(StringComparer.Ordinal);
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
					if (type == handlerType && path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
					{
						handlerPrefabs.Add(path);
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
			NameGuardAssets.ForEachPrefab(handlerPrefabs, (path, prefab) =>
			{
				foreach (Component handler in prefab.GetComponentsInChildren(handlerType, true))
				{
					using var serialized = new SerializedObject(handler);
					// A renamed or removed field must fail here by name, not as a
					// NullReferenceException (#242 removed AnimationInfo.animation).
					SerializedProperty states = serialized.FindProperty("m_states");
					if (states == null)
					{
						failures.Add($"{path}: AnimationHandler has no serialized m_states");
						continue;
					}
					for (int state = 0; state < states.arraySize; state++)
					{
						SerializedProperty entries = states.GetArrayElementAtIndex(state).FindPropertyRelative("animations");
						if (entries == null)
						{
							failures.Add($"{path}: AnimationHandler.AnimationState has no serialized animations");
							break;
						}
						for (int animation = 0; animation < entries.arraySize; animation++)
						{
							SerializedProperty entry = entries.GetArrayElementAtIndex(animation);
							SerializedProperty playbackProperty = entry.FindPropertyRelative("playback");
							if (playbackProperty == null)
							{
								failures.Add($"{path}: AnimationHandler.AnimationInfo has no serialized playback");
								break;
							}
							var playback = playbackProperty.objectReferenceValue as AnimationPlayback;
							if (!playback)
							{
								failures.Add($"{path}: {NameGuardAssets.HierarchyPath(handler.transform)} {entry.propertyPath} has no resolvable playback");
							}
						}
					}
				}
			});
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
}
#endif
