using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RiseAndSwine.Core;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.EditorTools
{
	/// <summary>
	/// The asset side of the H5 3a migration (docs/plans/phase-h5.md):
	/// every field marked [FormerFindPath(path)] replaced a
	/// <c>transform.Find(path)</c> of its script (FindClassifier's `rewrite`
	/// command made the source change). Apply writes each such field on every
	/// prefab that uses the script, from exactly the object Transform.Find
	/// returns there; CheckPrefabs, which the name guard FindMigrationTests
	/// calls on every Unity check, asserts that every one is set to it.
	///
	/// Prefabs are edited as assets through SerializedObject, as the
	/// Inspector does, so no game code runs. A component that comes from
	/// another prefab (a nested instance, a variant's base) is written in
	/// that prefab and inherits the value; it is still checked where it is
	/// used. Scenes are not supported: neither Apply nor the name guard may
	/// open one (NameGuardAssets explains why). A scene object with the
	/// script is an error here; a prefab instance in a scene cannot be told
	/// apart from a scene that only refers to the prefab without opening it,
	/// so FindClassifier's `rewrite`, which reads scene YAML, refuses a site
	/// whose script a scene uses either way.
	/// </summary>
	public static class FindMigration
	{
		// Deliberately broken assets of the name guard tests.
		private const string FixtureFolder = "Assets/Tests/NameGuards/Fixtures/";

		private sealed class Migration
		{
			public FieldInfo Field;
			public string Path;

			public Type Script => Field.DeclaringType;

			public override string ToString()
			{
				return Script.Name + "." + Field.Name + " (Find \"" + Path + "\")";
			}
		}

		/// <summary>Writes every migrated field on every prefab; for <c>-batchmode -quit -executeMethod</c>, exits 1 on any error.</summary>
		public static void ApplyFromCommandLine()
		{
			string error = Apply();
			EditorApplication.Exit(error == null ? 0 : 1);
		}

		[MenuItem("Tools/Rise and Swine/H5/Apply Find Migrations")]
		private static void ApplyFromMenu()
		{
			Apply();
		}

		/// <summary>
		/// Writes every migrated field on every prefab that uses its script;
		/// null when all are written, else the problems, each also logged as
		/// an error. Nothing is written unless every field of every prefab
		/// resolves, and a field already set to the Find target is left
		/// alone, so running it again changes nothing. A field set to
		/// anything else is an error, never overwritten.
		/// </summary>
		public static string Apply()
		{
			List<string> errors = new List<string>();
			// One SerializedObject per component, so writing two fields of it
			// does not apply one object's stale copy over the other.
			Dictionary<Component, SerializedObject> owners = new Dictionary<Component, SerializedObject>();
			List<(SerializedProperty Property, UnityEngine.Object Target)> writes = new List<(SerializedProperty, UnityEngine.Object)>();
			foreach ((string path, Component component, Migration migration) in Components(errors, includeInherited: false))
			{
				string place = path + " " + HierarchyPath(component.transform) + " " + migration;
				UnityEngine.Object target = Target(component, migration, out string problem);
				if (problem != null)
				{
					errors.Add(place + ": " + problem);
					continue;
				}
				if (!owners.TryGetValue(component, out SerializedObject serialized))
				{
					owners[component] = serialized = new SerializedObject(component);
				}
				SerializedProperty property = Property(serialized, migration.Field);
				if (property == null || property.propertyType != SerializedPropertyType.ObjectReference)
				{
					errors.Add(place + ": Unity does not serialize the field as an object reference");
					continue;
				}
				if (property.objectReferenceValue == target)
				{
					continue;
				}
				if (property.objectReferenceValue != null)
				{
					errors.Add(place + ": already set to " + Describe(property.objectReferenceValue) + ", not to the Find target " + Describe(target));
					continue;
				}
				writes.Add((property, target));
			}
			if (errors.Count > 0)
			{
				return Report("Apply wrote nothing", errors);
			}
			foreach ((SerializedProperty property, UnityEngine.Object target) in writes)
			{
				property.objectReferenceValue = target;
			}
			foreach (SerializedObject serialized in owners.Values)
			{
				serialized.ApplyModifiedPropertiesWithoutUndo();
			}
			AssetDatabase.SaveAssets();
			Debug.Log("FindMigration: wrote " + writes.Count + " field(s); every migrated field is set.");
			return null;
		}

		/// <summary>
		/// Checks that every migrated field, on every component of every prefab
		/// that uses its script (nested instances and variants included), is
		/// set to the object Transform.Find(path) returns from the component's
		/// transform, and that the path names one object. Null when all pass.
		/// </summary>
		public static string CheckPrefabs()
		{
			List<string> errors = new List<string>();
			foreach ((string path, Component component, Migration migration) in Components(errors, includeInherited: true))
			{
				string place = path + " " + HierarchyPath(component.transform) + " " + migration;
				UnityEngine.Object target = Target(component, migration, out string problem);
				if (problem != null)
				{
					errors.Add(place + ": " + problem);
					continue;
				}
				SerializedProperty property = Property(new SerializedObject(component), migration.Field);
				if (property == null || property.propertyType != SerializedPropertyType.ObjectReference)
				{
					errors.Add(place + ": Unity does not serialize the field as an object reference");
				}
				else if (property.objectReferenceValue == null)
				{
					errors.Add(place + ": not set (run FindMigration.Apply)");
				}
				else if (property.objectReferenceValue != target)
				{
					errors.Add(place + ": set to " + Describe(property.objectReferenceValue) + ", not to the Find target " + Describe(target));
				}
			}
			// Not logged: the name guard's assertion message carries it.
			return errors.Count == 0 ? null : errors.Count + " problem(s):\n" + string.Join("\n", errors);
		}

		// Every component a migrated field is on, in every prefab whose
		// script it is, with its prefab path. includeInherited: also the
		// components that come from another prefab (written there).
		private static List<(string Path, Component Component, Migration Migration)> Components(List<string> errors, bool includeInherited)
		{
			List<Migration> migrations = Migrations(errors);
			List<(string, Component, Migration)> found = new List<(string, Component, Migration)>();
			if (migrations.Count == 0)
			{
				return found;
			}
			Dictionary<Type, List<string>> scripts = migrations.Select(m => m.Script).Distinct().ToDictionary(
				type => type,
				type => MonoImporter.GetAllRuntimeMonoScripts()
					.Where(script => script.GetClass() != null && type.IsAssignableFrom(script.GetClass()))
					.Select(AssetDatabase.GetAssetPath)
					.ToList());
			List<string> roots = AssetDatabase.GetAllAssetPaths()
				.Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) &&
							   (path.EndsWith(".prefab", StringComparison.Ordinal) || path.EndsWith(".unity", StringComparison.Ordinal)) &&
							   !path.StartsWith(FixtureFolder, StringComparison.Ordinal))
				.OrderBy(path => path, StringComparer.Ordinal)
				.ToList();
			Dictionary<string, List<string>> dependents = Dependents(roots);
			foreach (KeyValuePair<Type, List<string>> pair in scripts)
			{
				List<Migration> fields = migrations.Where(m => m.Script == pair.Key).ToList();
				HashSet<string> users = Users(dependents, pair.Value);
				int components = 0;
				foreach (string path in roots.Where(users.Contains))
				{
					if (path.EndsWith(".unity", StringComparison.Ordinal))
					{
						// A scene that only refers to a user prefab (to
						// instantiate it) depends on it too; only a direct
						// dependency on the script proves a component there.
						if (AssetDatabase.GetDependencies(path, false).Any(pair.Value.Contains))
						{
							errors.Add(path + ": an object of the scene has " + pair.Key.Name + "; FindMigration does not open scenes, so its fields cannot be written or checked there");
						}
						continue;
					}
					GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
					if (root == null)
					{
						errors.Add(path + ": not a prefab");
						continue;
					}
					foreach (Component component in root.GetComponentsInChildren(pair.Key, true))
					{
						components++;
						if (!includeInherited && PrefabUtility.GetCorrespondingObjectFromSource(component) != null)
						{
							continue;
						}
						found.AddRange(fields.Select(field => (path, component, field)));
					}
				}
				if (components == 0)
				{
					errors.Add(pair.Key.Name + ": no prefab uses the script, so its migrated fields " + string.Join(", ", fields) + " are set nowhere");
				}
			}
			return found;
		}

		// The fields marked [FormerFindPath], each a serialized Transform or
		// GameObject instance field of a component.
		private static List<Migration> Migrations(List<string> errors)
		{
			List<Migration> migrations = new List<Migration>();
			foreach (FieldInfo field in TypeCache.GetFieldsWithAttribute<FormerFindPathAttribute>()
						 .OrderBy(field => field.DeclaringType.FullName, StringComparer.Ordinal)
						 .ThenBy(field => field.Name, StringComparer.Ordinal))
			{
				Migration migration = new Migration { Field = field, Path = field.GetCustomAttribute<FormerFindPathAttribute>().Path };
				if (field.IsStatic || !typeof(Component).IsAssignableFrom(field.DeclaringType))
				{
					errors.Add(migration + ": not an instance field of a component");
				}
				else if (field.FieldType != typeof(Transform) && field.FieldType != typeof(GameObject))
				{
					errors.Add(migration + ": a migrated field holds a Transform or a GameObject, not " + field.FieldType.Name);
				}
				else if (string.IsNullOrEmpty(migration.Path) || migration.Path.Split('/').Any(segment => segment.Length == 0))
				{
					errors.Add(migration + ": the path has an empty segment");
				}
				else
				{
					migrations.Add(migration);
				}
			}
			return migrations;
		}

		// What the old code got: Transform.Find(path) from the component's
		// transform, or its GameObject for a GameObject field. Transform.Find
		// takes the first child of each name, so a path whose segment names
		// two siblings would make the reference depend on their order: it is
		// a problem, as is a miss.
		private static UnityEngine.Object Target(Component component, Migration migration, out string problem)
		{
			problem = null;
			Transform current = component.transform;
			foreach (string segment in migration.Path.Split('/'))
			{
				List<Transform> matches = new List<Transform>();
				for (int i = 0; i < current.childCount; i++)
				{
					if (string.Equals(current.GetChild(i).name, segment, StringComparison.Ordinal))
					{
						matches.Add(current.GetChild(i));
					}
				}
				if (matches.Count != 1)
				{
					problem = (matches.Count == 0 ? "no child " : matches.Count + " children named ") + "\"" + segment + "\" under " + HierarchyPath(current);
					return null;
				}
				current = matches[0];
			}
			if (component.transform.Find(migration.Path) != current)
			{
				problem = "Transform.Find(\"" + migration.Path + "\") returns " + Describe(component.transform.Find(migration.Path)) + ", not " + HierarchyPath(current);
				return null;
			}
			return migration.Field.FieldType == typeof(GameObject) ? current.gameObject : (UnityEngine.Object)current;
		}

		private static SerializedProperty Property(SerializedObject serialized, FieldInfo field)
		{
			return serialized.FindProperty(field.Name);
		}

		// Each asset's direct dependents, over everything reachable from roots
		// (NameGuardAssets.Users does the same for the name guards: one
		// GetDependencies call per asset instead of a recursive one per prefab).
		private static Dictionary<string, List<string>> Dependents(IEnumerable<string> roots)
		{
			Dictionary<string, List<string>> dependents = new Dictionary<string, List<string>>(StringComparer.Ordinal);
			HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
			Stack<string> pending = new Stack<string>(roots);
			while (pending.Count > 0)
			{
				string path = pending.Pop();
				if (!seen.Add(path))
				{
					continue;
				}
				foreach (string dependency in AssetDatabase.GetDependencies(path, false))
				{
					if (!dependents.TryGetValue(dependency, out List<string> list))
					{
						dependents[dependency] = list = new List<string>();
					}
					list.Add(path);
					pending.Push(dependency);
				}
			}
			return dependents;
		}

		// Every asset that depends on one of targets, directly or not.
		private static HashSet<string> Users(Dictionary<string, List<string>> dependents, IEnumerable<string> targets)
		{
			HashSet<string> users = new HashSet<string>(targets, StringComparer.Ordinal);
			Queue<string> queue = new Queue<string>(users);
			while (queue.Count > 0)
			{
				if (dependents.TryGetValue(queue.Dequeue(), out List<string> list))
				{
					foreach (string dependent in list)
					{
						if (users.Add(dependent))
						{
							queue.Enqueue(dependent);
						}
					}
				}
			}
			return users;
		}

		private static string Report(string title, List<string> errors)
		{
			foreach (string error in errors)
			{
				Debug.LogError("FindMigration: " + error);
			}
			return title + ": " + errors.Count + " problem(s):\n" + string.Join("\n", errors);
		}

		private static string Describe(UnityEngine.Object value)
		{
			if (value == null)
			{
				return "nothing";
			}
			Transform transform = value is GameObject gameObject ? gameObject.transform : value as Transform;
			return transform != null ? HierarchyPath(transform) + " (" + value.GetType().Name + ")" : value.name + " (" + value.GetType().Name + ")";
		}

		private static string HierarchyPath(Transform transform)
		{
			string path = transform.name;
			for (Transform parent = transform.parent; parent != null; parent = parent.parent)
			{
				path = parent.name + "/" + path;
			}
			return path;
		}
	}
}
