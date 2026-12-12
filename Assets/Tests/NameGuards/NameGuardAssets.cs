using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Tests.NameGuards
{
	// The prefabs and assets under Assets/ the name guards look at, read through
	// the AssetDatabase rather than as YAML text, so Unity resolves GUIDs and
	// overrides the way the game sees them.
	//
	// Nothing here may run game code. A prefab is read as an asset, which runs no
	// script. A scene cannot be opened without running its [ExecuteInEditMode]
	// scripts (Spine, e2d terrain, sprites, AtlasMaterials), even in a preview
	// scene, and what they leave behind changed a later strict physics replay in
	// the same Editor. So scenes are only inspected through their dependencies,
	// and the name checker (tools/namecheck) reads their YAML for the rest.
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

		// Calls visit with the root of every prefab asset.
		public static void ForEachPrefab(IEnumerable<string> prefabs, Action<string, GameObject> visit)
		{
			foreach (string path in prefabs)
			{
				GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				if (prefab != null)
				{
					visit(path, prefab);
				}
			}
		}

		// The prefabs that use any of the given assets, directly or through
		// another asset (a controller): the prefabs whose recursive dependencies
		// (AssetDatabase.GetDependencies(path, true), which include the path
		// itself) contain one of them. Asking that for each of the 2,455 prefabs
		// walked the shared materials, textures and fonts again for every prefab
		// (about 20 s per call on 12-09); this reads each asset's direct
		// dependencies once and walks the graph backwards from the given assets
		// instead (about 1 s, the same prefabs for every .anim and for the clips
		// with events).
		public static void ForEachPrefabUsing(ICollection<string> assetPaths, Action<string, GameObject> visit)
		{
			List<string> prefabs = NameGuardAssets.Paths(".prefab");
			HashSet<string> users = NameGuardAssets.Users(prefabs, assetPaths);
			NameGuardAssets.ForEachPrefab(prefabs.Where(users.Contains), visit);
		}

		// Every asset reachable from roots through direct dependencies that
		// depends on one of targets, directly or not, and the targets themselves.
		internal static HashSet<string> Users(IEnumerable<string> roots, ICollection<string> targets)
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

		// Whether a scene uses an asset; scenes are not opened (see above).
		public static bool AnySceneUses(string assetPath)
		{
			return NameGuardAssets.Paths(".unity").Any(path => NameGuardAssets.Uses(path, new[] { assetPath }));
		}

		private static bool Uses(string path, ICollection<string> assetPaths)
		{
			return AssetDatabase.GetDependencies(path, true).Any(assetPaths.Contains);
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

	/// <summary>The base of the name guard tests.</summary>
	// Every name guard test must leave the Editor as it found it: the same loaded
	// scenes with the same root objects, and no new scene, DontDestroyOnLoad or
	// hidden objects (which game scripts running in Edit mode would leave).
	public abstract class NameGuardTest
	{
		private string[] m_scenes;
		private HashSet<EntityId> m_objects;

		[SetUp]
		public void RecordEditorState()
		{
			m_scenes = NameGuardTest.Scenes();
			m_objects = new HashSet<EntityId>(NameGuardTest.NonAssetObjects().Select(item => item.GetEntityId()));
		}

		[TearDown]
		public void EditorStateIsUnchanged()
		{
			CollectionAssert.AreEqual(m_scenes, NameGuardTest.Scenes(), "The test changed the open scenes or their root objects.");
			List<string> created = NameGuardTest.NonAssetObjects()
				.Where(item => !m_objects.Contains(item.GetEntityId()))
				.Select(item => item.GetType().Name + " " + item.name + " (" + item.hideFlags + ")")
				.ToList();
			Assert.IsEmpty(created, "The test left objects behind:\n" + string.Join("\n", created));
		}

		private static string[] Scenes()
		{
			List<string> scenes = new List<string>();
			for (int i = 0; i < SceneManager.sceneCount; i++)
			{
				Scene scene = SceneManager.GetSceneAt(i);
				string roots = scene.isLoaded ? string.Join(",", scene.GetRootGameObjects().Select(root => root.GetEntityId().ToString())) : "";
				scenes.Add(scene.path + " loaded=" + scene.isLoaded + " active=" + (scene == SceneManager.GetActiveScene()) + " roots=" + roots);
			}
			return scenes.ToArray();
		}

		// GameObjects that are not assets (scene objects, DontDestroyOnLoad and
		// hidden ones), and any other object a script created and marked as not
		// to be saved.
		internal static IEnumerable<UnityEngine.Object> NonAssetObjects()
		{
			return Resources.FindObjectsOfTypeAll<UnityEngine.Object>()
				.Where(item => !EditorUtility.IsPersistent(item) &&
							   (item is GameObject || (item.hideFlags & HideFlags.DontSave) != 0));
		}
	}
}
