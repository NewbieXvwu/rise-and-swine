using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>Checks that every script reference in the assets resolves to a class.</summary>
	// Prefabs, scenes and ScriptableObject assets store a script by its file's
	// GUID, and Unity takes the class the file declares (MonoScript.GetClass).
	// Deleting or moving a script without its .meta, or moving its class into
	// another file, leaves a missing script that compiles and does nothing, so
	// every reference must resolve to a class.
	public class ScriptBindingTests : NameGuardTest
	{
		private const string BrokenFixture = NameGuardAssets.FixtureFolder + "BrokenScripts.prefab";

		// No script is missing today: the 75 m_Script references outside
		// Assets/Scripts are all URP and SRP core package scripts
		// (UniversalAdditionalCameraData, the volume overrides, the pipeline and
		// renderer assets).
		[Test]
		public void EveryReferencedScriptHasAClass()
		{
			List<string> problems = new List<string>();
			List<string> prefabs = NameGuardAssets.Paths(".prefab");
			List<string> scenes = NameGuardAssets.Paths(".unity");
			List<string> assets = NameGuardAssets.Paths(".asset").Where(ScriptBindingTests.MayHoldScripts).ToList();
			Assert.That(prefabs.Count > 0 && scenes.Count > 0 && assets.Count > 0, "No prefabs, scenes or script assets found");
			foreach (string path in prefabs.Concat(scenes).Concat(assets))
			{
				problems.AddRange(ScriptBindingTests.ScriptsWithoutClass(path));
			}
			// Scenes are not opened (see NameGuardAssets): their script classes are
			// checked above through their dependencies, and the name checker fails
			// on a scene script GUID that resolves to no script.
			NameGuardAssets.ForEachPrefab(prefabs, (path, root) => problems.AddRange(ScriptBindingTests.MissingScripts(path, root)));
			foreach (string path in assets)
			{
				problems.AddRange(ScriptBindingTests.MissingScripts(path));
			}
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		[Test]
		public void ChecksFindTheBrokenFixture()
		{
			CollectionAssert.AreEqual(
				new[] { BrokenFixture + ": references " + NameGuardAssets.FixtureFolder + "ScriptWithoutClass.cs, which declares no class Unity can use" },
				ScriptBindingTests.ScriptsWithoutClass(BrokenFixture).ToArray());
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(BrokenFixture);
			Assert.IsNotNull(root, BrokenFixture + " did not load");
			// Unity counts the component whose script GUID resolves to nothing as
			// missing; the one whose script declares no class is not counted, which
			// is why the dependency check above exists.
			CollectionAssert.AreEqual(
				new[] { BrokenFixture + ": BrokenScripts has 1 missing script(s)" },
				ScriptBindingTests.MissingScripts(BrokenFixture, root).ToArray());
		}

		[Test]
		public void EditorStateCheckSeesHiddenObjects()
		{
			HashSet<EntityId> before = new HashSet<EntityId>(NameGuardTest.NonAssetObjects().Select(item => item.GetEntityId()));
			GameObject leak = new GameObject("NameGuardLeakProbe") { hideFlags = HideFlags.HideAndDontSave };
			try
			{
				CollectionAssert.Contains(NameGuardTest.NonAssetObjects().Where(item => !before.Contains(item.GetEntityId())).ToList(), leak);
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(leak);
			}
		}

		// Every script the asset references must be a MonoScript with a class.
		private static IEnumerable<string> ScriptsWithoutClass(string path)
		{
			foreach (string dependency in AssetDatabase.GetDependencies(path, false))
			{
				if (!dependency.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(dependency);
				if (script == null || script.GetClass() == null)
				{
					yield return path + ": references " + dependency + ", which declares no class Unity can use";
				}
			}
		}

		// A script GUID that resolves to nothing is not a dependency at all, so
		// missing scripts are counted on the loaded objects.
		private static IEnumerable<string> MissingScripts(string path, GameObject root)
		{
			foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
			{
				int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject);
				if (missing > 0)
				{
					yield return path + ": " + NameGuardAssets.HierarchyPath(transform) + " has " + missing + " missing script(s)";
				}
			}
		}

		private static IEnumerable<string> MissingScripts(string path)
		{
			Type mainType = AssetDatabase.GetMainAssetTypeAtPath(path);
			if (mainType == null || mainType == typeof(MonoBehaviour))
			{
				yield return path + ": the main object's script is missing";
			}
			foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
			{
				MonoScript script;
				if (asset is ScriptableObject scriptableObject)
				{
					script = MonoScript.FromScriptableObject(scriptableObject);
				}
				else if (asset is MonoBehaviour behaviour)
				{
					script = MonoScript.FromMonoBehaviour(behaviour);
				}
				else
				{
					continue;
				}
				if (script == null || script.GetClass() == null)
				{
					yield return path + ": " + asset.name + " (" + asset.GetType().Name + ") has a missing script";
				}
			}
		}

		// Meshes and physic materials, most of the .asset files, hold no scripts.
		private static bool MayHoldScripts(string path)
		{
			Type type = AssetDatabase.GetMainAssetTypeAtPath(path);
			return type == null || typeof(ScriptableObject).IsAssignableFrom(type) || typeof(MonoBehaviour).IsAssignableFrom(type);
		}
	}
}
