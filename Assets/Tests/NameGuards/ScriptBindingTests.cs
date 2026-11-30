using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

// Prefabs, scenes and ScriptableObject assets store a script by its file's
// GUID, and Unity finds the class by the file's name. Renaming a
// MonoBehaviour class without its file, or deleting a script, leaves a
// missing script that compiles and does nothing, so every reference must
// resolve to a class.
public class ScriptBindingTests
{
	// Objects whose script is missing today, with the reason. There are none:
	// the 75 m_Script references outside Assets/Scripts are all URP and SRP
	// core package scripts (UniversalAdditionalCameraData, the volume
	// overrides, the pipeline and renderer assets).
	private static readonly Dictionary<string, string> KnownMissing = new Dictionary<string, string>();

	private const string BrokenFixture = NameGuardAssets.FixtureFolder + "BrokenScripts.prefab";

	[Test]
	public void EveryReferencedScriptHasAClass()
	{
		List<string> problems = new List<string>();
		List<string> prefabs = NameGuardAssets.Paths(".prefab");
		List<string> scenes = NameGuardAssets.Paths(".unity");
		List<string> assets = NameGuardAssets.Paths(".asset").Where(ScriptBindingTests.MayHoldScripts).ToList();
		foreach (string path in prefabs.Concat(scenes).Concat(assets))
		{
			problems.AddRange(ScriptBindingTests.ScriptsWithoutClass(path));
		}
		NameGuardAssets.ForEachRoot(prefabs, scenes, (path, root) => problems.AddRange(ScriptBindingTests.MissingScripts(path, root)));
		foreach (string path in assets)
		{
			problems.AddRange(ScriptBindingTests.MissingScripts(path));
		}
		problems = problems.Where(problem => !ScriptBindingTests.KnownMissing.ContainsKey(problem)).ToList();
		Assert.IsEmpty(problems, string.Join("\n", problems));
	}

	[Test]
	public void ChecksFindTheBrokenFixture()
	{
		CollectionAssert.AreEqual(
			new[] { BrokenFixture + ": references " + NameGuardAssets.FixtureFolder + "ScriptRenamedAway.cs, which has no class named like the file" },
			ScriptBindingTests.ScriptsWithoutClass(BrokenFixture).ToArray());
		GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(BrokenFixture);
		Assert.IsNotNull(root, BrokenFixture + " did not load");
		// At least the component whose script GUID resolves to nothing; the
		// one whose script has no class may count as missing too.
		string[] missing = ScriptBindingTests.MissingScripts(BrokenFixture, root).ToArray();
		Assert.That(missing.Length, Is.EqualTo(1), string.Join("\n", missing));
		StringAssert.StartsWith(BrokenFixture + ": BrokenScripts has ", missing[0]);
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
				yield return path + ": references " + dependency + ", which has no class named like the file";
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
