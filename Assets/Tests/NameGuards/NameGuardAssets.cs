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
	// every scene. Prefabs are visited as assets, not loaded into a scene, so
	// no [ExecuteInEditMode] script runs (AnimateColor calls DontDestroyOnLoad).
	// A scene that is not loaded is opened additively (its Edit mode scripts
	// do run) and unloaded or closed again without saving, and the Editor's
	// scene setup is restored if anything still differs.
	public static void ForEachRoot(IEnumerable<string> prefabs, IEnumerable<string> scenes, Action<string, GameObject> visit)
	{
		foreach (string path in prefabs)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			if (prefab != null)
			{
				visit(path, prefab);
			}
		}
		SceneSetup[] before = EditorSceneManager.GetSceneManagerSetup();
		try
		{
			foreach (string path in scenes)
			{
				// A scene in the hierarchy may be loaded, unloaded, or absent;
				// each is put back the way it was.
				Scene scene = SceneManager.GetSceneByPath(path);
				bool inHierarchy = scene.IsValid();
				bool loaded = inHierarchy && scene.isLoaded;
				if (!loaded)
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
					if (!loaded)
					{
						EditorSceneManager.CloseScene(scene, !inHierarchy);
					}
				}
			}
		}
		finally
		{
			// The test must leave the Editor as it found it.
			if (!NameGuardAssets.SameSetup(before, EditorSceneManager.GetSceneManagerSetup()))
			{
				EditorSceneManager.RestoreSceneManagerSetup(before);
			}
		}
	}

	private static bool SameSetup(SceneSetup[] first, SceneSetup[] second)
	{
		return first.Length == second.Length && first.Zip(second, (a, b) => a.path == b.path && a.isLoaded == b.isLoaded && a.isActive == b.isActive).All(same => same);
	}

	// The prefabs and scenes that use any of the given assets, directly or
	// through another asset (a controller, a nested prefab).
	public static void ForEachRootUsing(ICollection<string> assetPaths, Action<string, GameObject> visit)
	{
		HashSet<string> used = new HashSet<string>(assetPaths, StringComparer.Ordinal);
		Func<string, bool> uses = path => AssetDatabase.GetDependencies(path, true).Any(used.Contains);
		NameGuardAssets.ForEachRoot(NameGuardAssets.Paths(".prefab").Where(uses), NameGuardAssets.Paths(".unity").Where(uses), visit);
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
