using System;
using System.Collections.Generic;
using System.IO;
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
	/// way. The baked levels must not be in an asset bundle, nor refer to
	/// anything a bundle carries (the bundle build would copy what they refer
	/// to into it, a second copy of what the baked levels already bring into
	/// the player through the loaders), and a level's terrain must be its own
	/// (another level's would load with it). See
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
			List<(string Path, SerializedObject Loader)> loaders = Loaders();
			foreach ((string path, SerializedObject loader) in loaders)
			{
				string problem = ReferenceProblem(loader);
				if (problem != null)
				{
					problems.Add(path + ": " + problem);
				}
			}
			Assert.GreaterOrEqual(loaders.Count, LoaderCount, "Expected every level loader under " + LoaderFolder + ".");
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		// The check fails on a loader that refers to another level's baked
		// level, and on one that refers to none. The loader is changed only in
		// its SerializedObject, which is never applied.
		[Test]
		public void CheckDetectsAWrongOrMissingBakedLevel()
		{
			List<(string Path, SerializedObject Loader)> loaders = Loaders();
			SerializedObject loader = loaders[0].Loader;
			SerializedProperty reference = loader.FindProperty("m_bakedLevel");
			reference.objectReferenceValue = loaders[1].Loader.FindProperty("m_bakedLevel").objectReferenceValue;
			StringAssert.Contains("was baked from", ReferenceProblem(loader));
			reference.objectReferenceValue = null;
			StringAssert.Contains("refers to no baked level", ReferenceProblem(loader));
			Assert.IsFalse(EditorUtility.IsDirty(loader.targetObject), "The check changed a loader.");
		}

		[Test]
		public void NoBakedLevelIsInAnAssetBundle()
		{
			List<string> problems = new List<string>();
			foreach (string path in AssetDatabase.GetAllAssetPaths().Where(IsBaked).OrderBy(path => path, StringComparer.Ordinal))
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
				foreach (string path in AssetDatabase.GetDependencies(assets, true).Where(IsBaked))
				{
					problems.Add("The asset bundle " + bundle + " would carry " + path + (assets.Contains(path) ? "." : ", which one of its assets refers to."));
				}
			}
			Assert.IsEmpty(problems, string.Join("\n", problems.Distinct()));
		}

		// A baked level reaches the player through its loader in Resources, so
		// everything it refers to is built into the player. An asset that an
		// asset bundle also carries (as one of its assets or one they refer to)
		// would then be two different objects at run time and two copies on
		// disk, and another level's baked files would load with this level.
		// The terrain it refers to must be its own too: another level's terrain
		// has the same shape of sections, so only the asset's name tells them
		// apart. Before I3 step (d) the loaders' own template lists bounded
		// this (BakedLevelsReferOnlyToWhatTheirLoadersKeep); the loaders now
		// keep only their baked level, so the bundles are what it is checked
		// against.
		[Test]
		public void BakedLevelsReferToNothingABundleCarries()
		{
			var bundled = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (string bundle in AssetDatabase.GetAllAssetBundleNames())
			{
				foreach (string path in AssetDatabase.GetDependencies(AssetDatabase.GetAssetPathsFromAssetBundle(bundle), true))
				{
					bundled.TryAdd(path, bundle);
				}
			}
			Assert.IsNotEmpty(bundled, "No asset bundle carries any asset; the check would compare the baked levels against nothing.");
			List<string> problems = new List<string>();
			foreach ((string path, SerializedObject loader) in Loaders())
			{
				Object baked = loader.FindProperty("m_bakedLevel").objectReferenceValue;
				if (baked == null)
				{
					// EveryLoaderRefersToItsBakedLevel reports it.
					continue;
				}
				string bakedPath = AssetDatabase.GetAssetPath(baked);
				string ownTerrainPath = OwnTerrainPath(bakedPath);
				if (ownTerrainPath == null)
				{
					problems.Add(path + ": its baked level " + bakedPath + " is not a prefab under " + BakedFolder + ", so it has no own terrain.");
					continue;
				}
				Object terrain = new SerializedObject(baked).FindProperty("m_terrain").objectReferenceValue;
				string terrainPath = terrain != null ? AssetDatabase.GetAssetPath(terrain) : null;
				string terrainProblem = TerrainProblem(bakedPath, terrainPath, ownTerrainPath);
				if (terrainProblem != null)
				{
					problems.Add(path + ": " + terrainProblem);
				}
				// The level's own terrain is what its sections are ranges of;
				// another level's terrain is named above, not checked again as
				// one of this level's baked files.
				var own = new HashSet<string>(StringComparer.Ordinal) { bakedPath, ownTerrainPath };
				foreach (string dependency in AssetDatabase.GetDependencies(bakedPath, true))
				{
					if (own.Contains(dependency) || dependency == terrainPath || dependency.EndsWith(".cs", StringComparison.Ordinal))
					{
						continue;
					}
					if (IsBaked(dependency))
					{
						problems.Add(path + ": its baked level refers to " + dependency + ", which is not one of its own baked files.");
					}
					else if (bundled.TryGetValue(dependency, out string bundle))
					{
						problems.Add(path + ": its baked level refers to " + dependency + ", which the asset bundle " + bundle + " carries too.");
					}
				}
			}
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		// The check fails when a baked level points at another level's terrain,
		// which a matching section table alone would not tell apart. Only the
		// paths are compared; no asset is changed.
		[Test]
		public void CheckDetectsAnotherLevelsTerrain()
		{
			List<Object> bakedLevels = Loaders().Select(loader => loader.Loader.FindProperty("m_bakedLevel").objectReferenceValue)
				.Where(baked => baked != null).ToList();
			Assert.GreaterOrEqual(bakedLevels.Count, 2, "Expected two loaders with a baked level.");
			string firstPath = AssetDatabase.GetAssetPath(bakedLevels[0]);
			string ownTerrain = AssetDatabase.GetAssetPath(new SerializedObject(bakedLevels[0]).FindProperty("m_terrain").objectReferenceValue);
			string otherTerrain = AssetDatabase.GetAssetPath(new SerializedObject(bakedLevels[1]).FindProperty("m_terrain").objectReferenceValue);
			Assert.IsNull(TerrainProblem(firstPath, ownTerrain, OwnTerrainPath(firstPath)), "The check rejects a baked level's own terrain.");
			string problem = TerrainProblem(firstPath, otherTerrain, OwnTerrainPath(firstPath));
			Assert.IsNotNull(problem, "The check accepts another level's terrain as the baked level's own.");
			StringAssert.Contains(LevelName(firstPath), problem);
			StringAssert.Contains(LevelName(otherTerrain), problem);
		}

		// Why a baked level does not refer to the terrain asset it owns, or
		// null. LevelBaker wrote a level's terrain beside its prefab under the
		// level's own name (<level>_terrain.bytes), and the level's terrain
		// sections are ranges of that one asset, so another level's terrain
		// never belongs to it however well its sections match.
		private static string TerrainProblem(string bakedPath, string terrainPath, string ownTerrainPath)
		{
			if (terrainPath == ownTerrainPath)
			{
				return null;
			}
			return terrainPath == null
				? "its baked level " + LevelName(bakedPath) + " refers to no terrain; it must refer to its own " + ownTerrainPath + "."
				: "its baked level " + LevelName(bakedPath) + " refers to the terrain of " + LevelName(terrainPath) + " (" + terrainPath + "), not its own " + ownTerrainPath + ".";
		}

		// The terrain asset LevelBaker wrote for the baked level at bakedPath:
		// beside the prefab and with its name, or null for a path that is not a
		// baked level's prefab.
		private static string OwnTerrainPath(string bakedPath) =>
			bakedPath.EndsWith(".prefab", StringComparison.Ordinal)
				? bakedPath.Substring(0, bakedPath.Length - ".prefab".Length) + "_terrain.bytes"
				: null;

		private static string LevelName(string path)
		{
			string name = Path.GetFileName(path);
			if (name.EndsWith("_terrain.bytes", StringComparison.Ordinal))
			{
				return name.Substring(0, name.Length - "_terrain.bytes".Length);
			}
			return name.EndsWith(".prefab", StringComparison.Ordinal) ? name.Substring(0, name.Length - ".prefab".Length) : name;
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
			if (level.GetType() != s_bakedLevelType || level.transform.parent != null || !IsBaked(levelPath))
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
				Component loader = prefab.GetComponent(s_loaderType);
				if (loader != null)
				{
					loaders.Add((path, new SerializedObject(loader)));
				}
			});
			return loaders;
		}

		private static bool IsBaked(string path) => path.StartsWith(BakedFolder, StringComparison.Ordinal);
	}
}
