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
	/// command made the source change and listed the field in
	/// Assets/Tests/NameGuards/FindMigrations.txt). Apply writes each such
	/// field on every prefab that uses the script, from exactly the object
	/// Transform.Find returns there; CheckPrefabs, which the name guard
	/// FindMigrationTests calls on every Unity check, asserts that the fields
	/// are the listed ones and that every one is set to it.
	///
	/// Prefabs are edited as assets through SerializedObject, as the
	/// Inspector does, so no game code runs. A component that comes from
	/// another prefab (a nested instance, a variant's base) is written in the
	/// prefab it comes from and inherits the value; Apply first proves, on
	/// every prefab that inherits it, that the inherited value will be the
	/// object Transform.Find returns there. Scenes are not supported: neither
	/// Apply nor the name guard may open one (NameGuardAssets explains why).
	/// A scene object with the script is an error here; a prefab instance in a
	/// scene cannot be told apart from a scene that only refers to the prefab
	/// without opening it, so FindClassifier, which reads scene YAML, checks
	/// those: `rewrite` refuses a script a scene uses, and `check-migrations`
	/// (tools/check.py) rejects a scene or prefab instance that overrides a
	/// migrated field or renames, removes or shadows an object on its path.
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

			// The line of FindMigrations.txt (FindClassifier writes the same).
			public string ManifestLine => Script.FullName + "\t" + Field.Name + "\t" + Path;

			public override string ToString()
			{
				return Script.Name + "." + Field.Name + " (Find \"" + Path + "\")";
			}
		}

		private sealed class Use
		{
			public string Prefab;
			public Component Component;
			public Migration Migration;

			public string Place => Prefab + " " + HierarchyPath(Component.transform) + " " + Migration;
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
		/// anything else is an error, never overwritten. A component that
		/// comes from another prefab is written there, so that prefab must be
		/// one Apply writes, and the value it will inherit must be the object
		/// Transform.Find returns from it.
		/// </summary>
		public static string Apply()
		{
			List<string> errors = new List<string>();
			List<Use> uses = Uses(Migrations(errors), errors, out HashSet<string> prefabs);
			// One SerializedObject per component, so writing two fields of it
			// does not apply one object's stale copy over the other.
			Dictionary<Component, SerializedObject> owners = new Dictionary<Component, SerializedObject>();
			List<(SerializedObject Owner, SerializedProperty Property, UnityEngine.Object Target)> writes = new List<(SerializedObject, SerializedProperty, UnityEngine.Object)>();
			// Each written component's target, which the components that come
			// from it inherit.
			Dictionary<(Component, FieldInfo), UnityEngine.Object> written = new Dictionary<(Component, FieldInfo), UnityEngine.Object>();
			List<(Use Use, UnityEngine.Object Target)> inherited = new List<(Use, UnityEngine.Object)>();
			foreach (Use use in uses)
			{
				UnityEngine.Object target = Target(use.Component, use.Migration, out string problem);
				if (problem != null)
				{
					errors.Add(use.Place + ": " + problem);
					continue;
				}
				if (PrefabUtility.GetCorrespondingObjectFromSource(use.Component) != null)
				{
					inherited.Add((use, target));
					continue;
				}
				if (!owners.TryGetValue(use.Component, out SerializedObject serialized))
				{
					owners[use.Component] = serialized = new SerializedObject(use.Component);
				}
				SerializedProperty property = Property(serialized, use.Migration.Field);
				if (property == null || property.propertyType != SerializedPropertyType.ObjectReference)
				{
					errors.Add(use.Place + ": Unity does not serialize the field as an object reference");
					continue;
				}
				written[(use.Component, use.Migration.Field)] = target;
				if (property.objectReferenceValue == target)
				{
					continue;
				}
				if (property.objectReferenceValue != null)
				{
					errors.Add(use.Place + ": already set to " + Describe(property.objectReferenceValue) + ", not to the Find target " + Describe(target));
					continue;
				}
				writes.Add((serialized, property, target));
			}
			foreach ((Use use, UnityEngine.Object target) in inherited)
			{
				if (InheritanceProblem(use, target, prefabs, written) is string problem)
				{
					errors.Add(use.Place + ": " + problem);
				}
			}
			if (errors.Count > 0)
			{
				return Report("Apply wrote nothing", errors);
			}
			if (writes.Count == 0)
			{
				Debug.Log("FindMigration: every migrated field is already set; nothing written.");
				return null;
			}
			foreach ((_, SerializedProperty property, UnityEngine.Object target) in writes)
			{
				property.objectReferenceValue = target;
			}
			foreach (SerializedObject serialized in writes.Select(write => write.Owner).Distinct())
			{
				serialized.ApplyModifiedPropertiesWithoutUndo();
			}
			AssetDatabase.SaveAssets();
			Debug.Log("FindMigration: wrote " + writes.Count + " field(s); every migrated field is set.");
			return null;
		}

		// Why a component that comes from another prefab would not end up
		// with its Find target once the prefab it comes from is written; null
		// when it would. The value written at the origin reaches this
		// component through every prefab between them, so each of those must
		// be one Apply reads (where an override would be caught), this one
		// must not override the field, and the target, taken back as many
		// prefabs as the component, must be the object written there: a
		// variant or a nesting prefab that renames, removes, adds or moves a
		// child on the path makes Find return another object.
		private static string InheritanceProblem(Use use, UnityEngine.Object target, HashSet<string> prefabs,
			Dictionary<(Component, FieldInfo), UnityEngine.Object> written)
		{
			Component origin = use.Component;
			int steps = 0;
			for (Component next = PrefabUtility.GetCorrespondingObjectFromSource(origin); next != null; next = PrefabUtility.GetCorrespondingObjectFromSource(origin))
			{
				origin = next;
				steps++;
				string path = AssetDatabase.GetAssetPath(next);
				if (!prefabs.Contains(path))
				{
					return "the component comes from " + (path.Length == 0 ? "an object that is not an asset" : path) +
						   ", which FindMigration does not read (outside Assets/ or a test fixture), so the field's value there is neither written nor checked";
				}
			}
			if (!written.TryGetValue((origin, use.Migration.Field), out UnityEngine.Object originTarget))
			{
				// The origin's own problem is already reported.
				return null;
			}
			SerializedProperty property = Property(new SerializedObject(use.Component), use.Migration.Field);
			if (property == null || property.propertyType != SerializedPropertyType.ObjectReference)
			{
				return "Unity does not serialize the field as an object reference";
			}
			if (property.prefabOverride && property.objectReferenceValue != target)
			{
				return "overrides the field with " + Describe(property.objectReferenceValue) + ", not the Find target " + Describe(target);
			}
			if (property.prefabOverride)
			{
				return null;
			}
			UnityEngine.Object source = target;
			for (int i = 0; i < steps && source != null; i++)
			{
				source = PrefabUtility.GetCorrespondingObjectFromSource(source);
			}
			if (source != originTarget)
			{
				return "Find returns " + Describe(target) + " here, but the field would inherit the instance of " + Describe(originTarget) +
					   " from " + AssetDatabase.GetAssetPath(origin) + " (this prefab renames, removes, adds or moves an object on the path)";
			}
			return null;
		}

		/// <summary>
		/// Checks that the fields marked [FormerFindPath] are exactly the
		/// ones listed (FindMigrations.txt, `type\tfield\tpath`; none listed
		/// means none may exist), each a valid migration, and that every one,
		/// on every component of every prefab that uses its script (nested
		/// instances and variants included), is set to the object
		/// Transform.Find(path) returns from the component's transform, with
		/// one object of each name on the path. Null when all pass.
		/// </summary>
		public static string CheckPrefabs(string[] expected)
		{
			List<string> errors = new List<string>();
			HashSet<string> listed = new HashSet<string>(expected, StringComparer.Ordinal);
			HashSet<string> marked = new HashSet<string>(StringComparer.Ordinal);
			foreach (FieldInfo field in MarkedFields())
			{
				Migration migration = new Migration { Field = field, Path = field.GetCustomAttribute<FormerFindPathAttribute>().Path };
				marked.Add(migration.ManifestLine);
				if (!listed.Contains(migration.ManifestLine))
				{
					errors.Add(migration + ": [FormerFindPath] but not listed (\"" + migration.ManifestLine.Replace("\t", "\\t") + "\")");
				}
			}
			foreach (string line in expected.Where(line => !marked.Contains(line)))
			{
				errors.Add("listed \"" + line.Replace("\t", "\\t") + "\", but no field of that type and name is marked [FormerFindPath] with that path");
			}
			foreach (Use use in Uses(Migrations(errors), errors, out _))
			{
				UnityEngine.Object target = Target(use.Component, use.Migration, out string problem);
				if (problem != null)
				{
					errors.Add(use.Place + ": " + problem);
					continue;
				}
				SerializedProperty property = Property(new SerializedObject(use.Component), use.Migration.Field);
				if (property == null || property.propertyType != SerializedPropertyType.ObjectReference)
				{
					errors.Add(use.Place + ": Unity does not serialize the field as an object reference");
				}
				else if (property.objectReferenceValue == null)
				{
					errors.Add(use.Place + ": not set (run FindMigration.Apply)");
				}
				else if (property.objectReferenceValue != target)
				{
					errors.Add(use.Place + ": set to " + Describe(property.objectReferenceValue) + ", not to the Find target " + Describe(target));
				}
			}
			// Not logged: the name guard's assertion message carries it.
			return errors.Count == 0 ? null : errors.Count + " problem(s):\n" + string.Join("\n", errors);
		}

		// Every component a migrated field is on, in every prefab whose
		// script it is, with its prefab path, including the components that
		// come from another prefab; prefabs: every prefab read.
		private static List<Use> Uses(List<Migration> migrations, List<string> errors, out HashSet<string> prefabs)
		{
			prefabs = new HashSet<string>(StringComparer.Ordinal);
			List<Use> found = new List<Use>();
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
						// FindClassifier's check-migrations reads the scenes'
						// prefab instances.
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
					prefabs.Add(path);
					foreach (Component component in root.GetComponentsInChildren(pair.Key, true))
					{
						components++;
						found.AddRange(fields.Select(field => new Use { Prefab = path, Component = component, Migration = field }));
					}
				}
				if (components == 0)
				{
					errors.Add(pair.Key.Name + ": no prefab uses the script, so its migrated fields " + string.Join(", ", fields) + " are set nowhere");
				}
			}
			return found;
		}

		private static IEnumerable<FieldInfo> MarkedFields()
		{
			return TypeCache.GetFieldsWithAttribute<FormerFindPathAttribute>()
				.OrderBy(field => field.DeclaringType.FullName, StringComparer.Ordinal)
				.ThenBy(field => field.Name, StringComparer.Ordinal);
		}

		// The fields marked [FormerFindPath], each a `[SerializeField]
		// private` Transform or GameObject instance field of a MonoBehaviour,
		// as `rewrite` writes them: anything else is an error, not skipped.
		private static List<Migration> Migrations(List<string> errors)
		{
			List<Migration> migrations = new List<Migration>();
			foreach (FieldInfo field in MarkedFields())
			{
				Migration migration = new Migration { Field = field, Path = field.GetCustomAttribute<FormerFindPathAttribute>().Path };
				string problem = null;
				if (!typeof(MonoBehaviour).IsAssignableFrom(field.DeclaringType))
				{
					problem = "declared in " + field.DeclaringType.Name + ", which is not a MonoBehaviour";
				}
				else if (field.IsStatic || field.IsLiteral || field.IsInitOnly)
				{
					problem = "a migrated field is a writable instance field, not static, const or readonly";
				}
				else if (!field.IsPrivate || field.GetCustomAttribute<SerializeField>() == null)
				{
					problem = "a migrated field is [SerializeField] private";
				}
				else if (field.FieldType != typeof(Transform) && field.FieldType != typeof(GameObject))
				{
					problem = "a migrated field holds a Transform or a GameObject, not " + field.FieldType.Name;
				}
				else if (string.IsNullOrEmpty(migration.Path) || migration.Path.Split('/').Any(segment => segment.Length == 0))
				{
					problem = "the path has an empty segment";
				}
				if (problem != null)
				{
					errors.Add(migration + ": " + problem);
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
