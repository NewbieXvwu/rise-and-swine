using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Levels
{
	/// <summary>Marks a level object (birds, slingshot) that LevelManager keeps as an inactive template and clones afresh for every attempt.</summary>
	public class DynamicObject : MonoBehaviour
	{
		// The LevelLoader record that instantiated this object, counted as the
		// loader reads the level data (parent and child records alike), or -1 when
		// something else created it. It describes this instance, so it is not
		// serialized and clones do not inherit it.
		public int LoaderRecord { get; set; } = -1;

		// Puts the templates in the order the original game cloned them.
		//
		// Unity 6.7's FindObjectsByType returns objects in an order that depends on
		// what the process allocated before, and the clones enter PhysX in that
		// order. The original game (Unity 2017.4) sorted the result by ascending
		// signed instance ID, and objects created at run time got decreasing IDs, so
		// it cloned the loader's templates in reverse creation order. The retail
		// Android player did exactly that on every sampled load
		// (docs/research/retail-trace.md).
		//
		// Templates the loader did not create come after the loader's ones, as
		// objects loaded from a scene (positive IDs in 2017.4) did. Among themselves
		// they go in reverse hierarchy order, which matches reverse creation order
		// for objects added to the end of a scene at run time. No shipped level has
		// such a template.
		public static void SortInCloneOrder(DynamicObject[] templates)
		{
			Array.Sort(templates, CompareCloneOrder);
		}

		private static int CompareCloneOrder(DynamicObject a, DynamicObject b)
		{
			if (a.LoaderRecord != b.LoaderRecord)
			{
				if (a.LoaderRecord < 0 || b.LoaderRecord < 0)
				{
					return a.LoaderRecord < 0 ? 1 : -1;
				}
				return b.LoaderRecord.CompareTo(a.LoaderRecord);
			}
			List<int> pathA = HierarchyPath(a.transform);
			List<int> pathB = HierarchyPath(b.transform);
			for (int i = 0; i < pathA.Count && i < pathB.Count; i++)
			{
				if (pathA[i] != pathB[i])
				{
					return pathB[i].CompareTo(pathA[i]);
				}
			}
			if (pathA.Count != pathB.Count)
			{
				// A descendant comes after its ancestor in hierarchy order, so before it here.
				return pathB.Count.CompareTo(pathA.Count);
			}
			// Several markers on one object: the later component first.
			DynamicObject[] markers = a.GetComponents<DynamicObject>();
			return Array.IndexOf(markers, b).CompareTo(Array.IndexOf(markers, a));
		}

		// The scene's index among the loaded scenes, then the sibling index of each
		// transform from the root down: the object's place in depth-first hierarchy
		// order.
		private static List<int> HierarchyPath(Transform transform)
		{
			List<int> path = new List<int>();
			for (Transform t = transform; t != null; t = t.parent)
			{
				path.Add(t.GetSiblingIndex());
			}
			path.Add(SceneIndex(transform.gameObject.scene));
			path.Reverse();
			return path;
		}

		private static int SceneIndex(Scene scene)
		{
			for (int i = 0; i < SceneManager.sceneCount; i++)
			{
				if (SceneManager.GetSceneAt(i) == scene)
				{
					return i;
				}
			}
			// DontDestroyOnLoad is not among the loaded scenes.
			return SceneManager.sceneCount;
		}
	}
}
