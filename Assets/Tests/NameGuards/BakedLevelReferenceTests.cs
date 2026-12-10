using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>
	/// Every level loader refers to the baked prefab of its own level
	/// (LevelLoader.m_bakedLevel), so the baked level reaches a player through
	/// Resources with the loader, and the Editor and players load it the same
	/// way. The baked levels must not be in an asset bundle: the bundle build
	/// would copy the templates and assets they refer to into it, a second copy
	/// of what the loaders already keep in the player. Nor may a baked level
	/// refer to anything its loader does not already keep there. See
	/// .agents/notes/proposed/architecture/2026-12-05-baked-levels-in-bundles.md.
	/// Read through SerializedObject: the tests cannot reference Assembly-CSharp,
	/// and reading an asset runs no game code.
	/// </summary>
	public class BakedLevelReferenceTests : NameGuardTest
	{
		private const string LoaderFolder = "Assets/Resources/levels/";
		private const string BakedFolder = "Assets/LevelBaked/";

		// The game's 277 levels.
		private const int LoaderCount = 277;

		private static readonly Type s_loaderType = Type.GetType("RiseAndSwine.Levels.LevelLoader, Assembly-CSharp", true);
		private static readonly Type s_bakedLevelType = Type.GetType("RiseAndSwine.Levels.BakedLevel, Assembly-CSharp", true);

		[Test]
		public void EveryLoaderRefersToItsBakedLevel()
		{
			List<string> problems = new List<string>();
			List<(string Path, SerializedObject Loader)> loaders = BakedLevelReferenceTests.Loaders();
			foreach ((string path, SerializedObject loader) in loaders)
			{
				string problem = BakedLevelReferenceTests.ReferenceProblem(loader);
				if (problem != null)
				{
					problems.Add(path + ": " + problem);
				}
			}
			Assert.GreaterOrEqual(loaders.Count, LoaderCount, "Expected every level loader under " + LoaderFolder + ".");
			Assert.IsEmpty(problems, "Rebake with LevelBaker.BakeAll():\n" + string.Join("\n", problems));
		}

		// The check fails on a loader that refers to another level's baked
		// level, and on one that refers to none. The loader is changed only in
		// its SerializedObject, which is never applied.
		[Test]
		public void CheckDetectsAWrongOrMissingBakedLevel()
		{
			List<(string Path, SerializedObject Loader)> loaders = BakedLevelReferenceTests.Loaders();
			SerializedObject loader = loaders[0].Loader;
			SerializedProperty reference = loader.FindProperty("m_bakedLevel");
			reference.objectReferenceValue = loaders[1].Loader.FindProperty("m_bakedLevel").objectReferenceValue;
			StringAssert.Contains("was baked from", BakedLevelReferenceTests.ReferenceProblem(loader));
			reference.objectReferenceValue = null;
			StringAssert.Contains("refers to no baked level", BakedLevelReferenceTests.ReferenceProblem(loader));
			Assert.IsFalse(EditorUtility.IsDirty(loader.targetObject), "The check changed a loader.");
		}

		[Test]
		public void NoBakedLevelIsInAnAssetBundle()
		{
			List<string> problems = new List<string>();
			foreach (string path in AssetDatabase.GetAllAssetPaths().Where(BakedLevelReferenceTests.IsBaked).OrderBy(path => path, StringComparer.Ordinal))
			{
				AssetImporter importer = AssetImporter.GetAtPath(path);
				if (importer != null && !string.IsNullOrEmpty(importer.assetBundleName))
				{
					problems.Add(path + " is set to the asset bundle " + importer.assetBundleName + ".");
				}
			}
			foreach (string bundle in AssetDatabase.GetAllAssetBundleNames())
			{
				string[] assets = AssetDatabase.GetAssetPathsFromAssetBundle(bundle);
				foreach (string path in AssetDatabase.GetDependencies(assets, true).Where(BakedLevelReferenceTests.IsBaked))
				{
					problems.Add("The asset bundle " + bundle + " would carry " + path + (assets.Contains(path) ? "." : ", which one of its assets refers to."));
				}
			}
			Assert.IsEmpty(problems, string.Join("\n", problems.Distinct()));
		}

		// What a baked level refers to is its own baked files (the prefab and
		// its terrain sections) and what its loader's templates (m_prefabs) and
		// the assets its data refers to (m_references) already bring into the
		// player, so the reference adds only the level's own baked files: never
		// another level's bake, nor a template or asset of its own.
		[Test]
		public void BakedLevelsReferOnlyToWhatTheirLoadersKeep()
		{
			List<string> problems = new List<string>();
			// GetDependencies of several assets is the union of each one's, and
			// the 277 loaders share most of their templates, so each template's
			// recursive dependencies are read once.
			Dictionary<string, string[]> dependencies = new Dictionary<string, string[]>(StringComparer.Ordinal);
			foreach ((string path, SerializedObject loader) in BakedLevelReferenceTests.Loaders())
			{
				Object baked = loader.FindProperty("m_bakedLevel").objectReferenceValue;
				if (baked == null)
				{
					continue;
				}
				string bakedPath = AssetDatabase.GetAssetPath(baked);
				Object terrain = new SerializedObject(baked).FindProperty("m_terrain").objectReferenceValue;
				var own = new HashSet<string>(StringComparer.Ordinal) { bakedPath };
				if (terrain != null)
				{
					own.Add(AssetDatabase.GetAssetPath(terrain));
				}
				var kept = new HashSet<string>(StringComparer.Ordinal);
				foreach (string template in BakedLevelReferenceTests.Paths(loader.FindProperty("m_prefabs")).Concat(BakedLevelReferenceTests.Paths(loader.FindProperty("m_references"))))
				{
					if (!dependencies.TryGetValue(template, out string[] found))
					{
						dependencies[template] = found = AssetDatabase.GetDependencies(template, true);
					}
					kept.UnionWith(found);
				}
				foreach (string dependency in AssetDatabase.GetDependencies(bakedPath, true))
				{
					if (own.Contains(dependency) || dependency.EndsWith(".cs", StringComparison.Ordinal))
					{
						continue;
					}
					if (BakedLevelReferenceTests.IsBaked(dependency))
					{
						problems.Add(path + ": its baked level refers to " + dependency + ", which is not one of its own baked files.");
					}
					else if (!kept.Contains(dependency))
					{
						problems.Add(path + ": its baked level refers to " + dependency + ", which the loader does not.");
					}
				}
			}
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		// Why a loader does not refer to its own level's baked level, or null.
		private static string ReferenceProblem(SerializedObject loader)
		{
			SerializedProperty reference = loader.FindProperty("m_bakedLevel");
			SerializedProperty sceneName = loader.FindProperty("m_sceneName");
			if (reference == null || sceneName == null)
			{
				return "LevelLoader has no serialized m_bakedLevel or m_sceneName (update this test if they were renamed).";
			}
			if (!(reference.objectReferenceValue is Component level))
			{
				return "it refers to no baked level.";
			}
			string levelPath = AssetDatabase.GetAssetPath(level);
			if (level.GetType() != BakedLevelReferenceTests.s_bakedLevelType || level.transform.parent != null || !BakedLevelReferenceTests.IsBaked(levelPath))
			{
				return "it refers to " + level.GetType().Name + " on " + level.name + " (" + levelPath + "), not to the BakedLevel at the root of a prefab in " + BakedFolder + ".";
			}
			string bakedFrom = new SerializedObject(level).FindProperty("m_sceneName").stringValue;
			if (bakedFrom != sceneName.stringValue)
			{
				return "its baked level " + levelPath + " was baked from " + bakedFrom + ", not from " + sceneName.stringValue + ".";
			}
			return null;
		}

		private static List<(string Path, SerializedObject Loader)> Loaders()
		{
			var loaders = new List<(string, SerializedObject)>();
			NameGuardAssets.ForEachPrefab(NameGuardAssets.Paths(".prefab").Where(path => path.StartsWith(LoaderFolder, StringComparison.Ordinal)), (path, prefab) =>
			{
				Component loader = prefab.GetComponent(BakedLevelReferenceTests.s_loaderType);
				if (loader != null)
				{
					loaders.Add((path, new SerializedObject(loader)));
				}
			});
			return loaders;
		}

		private static IEnumerable<string> Paths(SerializedProperty property)
		{
			for (int i = 0; i < property.arraySize; i++)
			{
				Object item = property.GetArrayElementAtIndex(i).objectReferenceValue;
				if (item != null)
				{
					yield return AssetDatabase.GetAssetPath(item);
				}
			}
		}

		private static bool IsBaked(string path) => path.StartsWith(BakedFolder, StringComparison.Ordinal);
	}
}
