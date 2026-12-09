using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.EditorTools
{
	/// <summary>
	/// I2-7a of the resource IDs note: copies each BasePart's part type
	/// (m_partType, the enum's integer) into its resource ID field (m_partId)
	/// through Unity's serialization API, in every prefab and scene that has a
	/// BasePart of its own. A part inside a nested prefab instance is left to
	/// the prefab it comes from, so no override is made; no asset overrides
	/// m_partType of a BasePart. A one-off tool, run once with both fields in
	/// BasePart and deleted with m_partType.
	/// </summary>
	public static class PartIdMigration
	{
		private const string PartTypeProperty = "m_partType";
		private const string PartIdProperty = "m_partId.m_value";

		/// <summary>
		/// Migrates every asset, then reads each saved asset back and checks
		/// every BasePart's ID against its part type. Writes the saved paths,
		/// one per line, to <paramref name="touchedList" /> and returns a report;
		/// throws when anything did not migrate.
		/// </summary>
		public static string Migrate(string touchedList)
		{
			var errors = new List<string>();
			var touched = new List<string>();
			var report = new StringBuilder();
			int parts = 0;
			foreach (string path in Assets("t:Prefab"))
			{
				GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				if (asset == null || asset.GetComponentsInChildren<BasePart>(true).Length == 0)
				{
					continue;
				}
				GameObject root = PrefabUtility.LoadPrefabContents(path);
				try
				{
					int migrated = MigrateParts(root.GetComponentsInChildren<BasePart>(true), path, errors);
					if (migrated > 0)
					{
						PrefabUtility.SaveAsPrefabAsset(root, path);
						touched.Add(path);
						parts += migrated;
					}
				}
				finally
				{
					PrefabUtility.UnloadPrefabContents(root);
				}
			}
			// Scenes are opened only when their text names the field; the
			// components are then found by type, as in the prefabs.
			foreach (string path in Assets("t:Scene").Where(path => File.ReadAllText(path).Contains(PartTypeProperty + ":")))
			{
				Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
				try
				{
					int migrated = MigrateParts(scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BasePart>(true)), path, errors);
					if (migrated > 0)
					{
						EditorSceneManager.SaveScene(scene);
						touched.Add(path);
						parts += migrated;
					}
				}
				finally
				{
					EditorSceneManager.CloseScene(scene, true);
				}
			}
			AssetDatabase.SaveAssets();
			foreach (string path in touched.Where(path => path.EndsWith(".prefab", StringComparison.Ordinal)))
			{
				foreach (BasePart part in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<BasePart>(true))
				{
					Check(part, path, errors);
				}
			}
			File.WriteAllLines(touchedList, touched);
			report.Append(parts).Append(" parts in ").Append(touched.Count).Append(" assets (")
				.Append(touched.Count(path => path.EndsWith(".unity", StringComparison.Ordinal))).Append(" scenes)\n");
			if (errors.Count > 0)
			{
				throw new InvalidOperationException(report + string.Join("\n", errors));
			}
			return report.ToString();
		}

		private static IEnumerable<string> Assets(string filter)
		{
			return AssetDatabase.FindAssets(filter, new[] { "Assets" })
				.Select(AssetDatabase.GUIDToAssetPath)
				.Where(path => !path.StartsWith("Assets/Tests/", StringComparison.Ordinal))
				.Distinct(StringComparer.Ordinal)
				.OrderBy(path => path, StringComparer.Ordinal);
		}

		// Writes the ID of each part's own part type; a part that comes from a
		// nested prefab instance keeps what its prefab gives it.
		private static int MigrateParts(IEnumerable<BasePart> parts, string path, List<string> errors)
		{
			int migrated = 0;
			foreach (BasePart part in parts)
			{
				if (PrefabUtility.IsPartOfPrefabInstance(part))
				{
					continue;
				}
				var serialized = new SerializedObject(part);
				SerializedProperty type = serialized.FindProperty(PartTypeProperty);
				SerializedProperty id = serialized.FindProperty(PartIdProperty);
				if (type == null || id == null)
				{
					errors.Add($"{path}: {part.name} has no {PartTypeProperty} or {PartIdProperty}");
					continue;
				}
				// Unknown (0) is None, an empty ID; any other number must have a row.
				ResourceId value = LegacyPartIds.ToId(type.intValue);
				if (type.intValue != 0 && !value.IsValid)
				{
					errors.Add($"{path}: {part.name} has the part type {type.intValue}, which has no ID");
					continue;
				}
				id.stringValue = value.ToString();
				serialized.ApplyModifiedPropertiesWithoutUndo();
				migrated++;
			}
			return migrated;
		}

		private static void Check(BasePart part, string path, List<string> errors)
		{
			var serialized = new SerializedObject(part);
			int type = serialized.FindProperty(PartTypeProperty).intValue;
			string id = serialized.FindProperty(PartIdProperty).stringValue ?? string.Empty;
			if (id != LegacyPartIds.ToId(type).ToString())
			{
				errors.Add($"{path}: {part.name} saved the ID '{id}' for the part type {type}");
			}
		}
	}
}
