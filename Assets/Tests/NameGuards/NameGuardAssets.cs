using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// The prefabs, scenes and assets under Assets/ the name guards look at, read
// through the AssetDatabase rather than as YAML text, so Unity resolves GUIDs,
// nested prefabs and overrides the way the game sees them.
internal static class NameGuardAssets
{
	// Deliberately broken assets the tests use to prove their checks fail.
	public const string FixtureFolder = "Assets/Tests/NameGuards/Fixtures/";

	public static List<string> Paths(string extension)
	{
		return AssetDatabase.GetAllAssetPaths()
			.Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) &&
						   path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) &&
						   !path.StartsWith(NameGuardAssets.FixtureFolder, StringComparison.Ordinal))
			.OrderBy(path => path, StringComparer.Ordinal)
			.ToList();
	}

	// Calls visit with the root of every prefab and every root object of
	// every scene. A scene that is not open already is opened additively and
	// closed again without saving, so the Editor's own scenes are untouched.
	// With loadContents, a prefab is loaded into its own preview scene, as
	// scene objects, for APIs that resolve bindings the way a playing object
	// does; otherwise the prefab asset itself is visited.
	public static void ForEachRoot(IEnumerable<string> prefabs, IEnumerable<string> scenes, Action<string, GameObject> visit, bool loadContents = false)
	{
		foreach (string path in prefabs)
		{
			if (loadContents)
			{
				GameObject contents = PrefabUtility.LoadPrefabContents(path);
				try
				{
					visit(path, contents);
				}
				finally
				{
					PrefabUtility.UnloadPrefabContents(contents);
				}
				continue;
			}
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			if (prefab != null)
			{
				visit(path, prefab);
			}
		}
		foreach (string path in scenes)
		{
			Scene scene = SceneManager.GetSceneByPath(path);
			bool opened = !scene.isLoaded;
			if (opened)
			{
				scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
			}
			try
			{
				foreach (GameObject root in scene.GetRootGameObjects())
				{
					visit(path, root);
				}
			}
			finally
			{
				if (opened)
				{
					EditorSceneManager.CloseScene(scene, true);
				}
			}
		}
	}

	// The prefabs and scenes that use any of the given assets, directly or
	// through another asset (a controller, a nested prefab), as scene objects.
	public static void ForEachRootUsing(ICollection<string> assetPaths, Action<string, GameObject> visit)
	{
		HashSet<string> used = new HashSet<string>(assetPaths, StringComparer.Ordinal);
		Func<string, bool> uses = path => AssetDatabase.GetDependencies(path, true).Any(used.Contains);
		NameGuardAssets.ForEachRoot(NameGuardAssets.Paths(".prefab").Where(uses), NameGuardAssets.Paths(".unity").Where(uses), visit, true);
	}

	public static string HierarchyPath(Transform transform)
	{
		string path = transform.name;
		for (Transform parent = transform.parent; parent != null; parent = parent.parent)
		{
			path = parent.name + "/" + path;
		}
		return path;
	}
}
