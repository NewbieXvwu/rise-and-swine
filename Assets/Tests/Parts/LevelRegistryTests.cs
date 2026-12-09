using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseAndSwine.Tests.Parts
{
	/// <summary>
	/// The frozen level and episode tables (LegacyLevelIds, LegacyEpisodeIds)
	/// describe GameData's definitions exactly, and the level registry
	/// (LevelRegistry, the level and episode definitions note I3) lists the
	/// episodes and their levels in GameData's order, with each level's
	/// content where the game loads it from and its bundle the one its loader
	/// names. Save keys and saved values are built from the tables'
	/// names and indices, so a table that drifts from the data changes the
	/// player's progress. The game code is in the predefined Assembly-CSharp,
	/// so the checks are called through reflection (LevelRegistryTestSupport);
	/// they build registries in memory and destroy them, and open no scene.
	/// </summary>
	public sealed class LevelRegistryTests
	{
		private const string GameDataPath = "Assets/ScriptableObject/GameData.asset";

		private static readonly Type s_support = Type.GetType("RiseAndSwine.TestSupport.LevelRegistryTestSupport, Assembly-CSharp", throwOnError: true);

		[Test]
		public void TablesMatchGameData()
		{
			LevelRegistryTests.Check(s_support.GetMethod("CheckTablesMatchGameData"), LevelRegistryTests.GameData());
		}

		// The check registers one more level to see that the registry is
		// frozen, which the registry logs.
		[Test]
		public void RegistriesFollowGameDataAndFindTheLoaders()
		{
			LogAssert.Expect(LogType.Error, "Registry<LevelDefinition> is frozen and cannot register 'rs:level_registry_test/late'.");
			LevelRegistryTests.Check(s_support.GetMethod("CheckRegistries"), LevelRegistryTests.GameData());
		}

		[Test]
		public void DefinitionsHoldTheEpisodePrefabsData()
		{
			LevelRegistryTests.Check(s_support.GetMethod("CheckDefinitionData"), LevelRegistryTests.GameData());
		}

		[Test]
		public void AssetsMatchTheEpisodePrefabs()
		{
			LevelRegistryTests.Check(s_support.GetMethod("CheckAssetsMatchEpisodePrefabs"), LevelRegistryTests.GameData());
		}

		// An episode button is unavailable while its bundle is missing.
		[Test]
		public void EpisodeButtonsWaitForTheBundlesTheyDid()
		{
			LevelRegistryTests.Check(s_support.GetMethod("CheckEpisodeButtons"), LevelRegistryTests.GameData());
		}

		// A scene or episode name without a row logs an error once each.
		[Test]
		public void LookupsFindTheirRowsAndLogMisses()
		{
			LogAssert.Expect(LogType.Error, "LegacyLevelIds: 'NotALevel' is not one of the game's own levels.");
			LogAssert.Expect(LogType.Error, "LegacyEpisodeIds: 'NotAnEpisode' is not one of the game's own episodes.");
			LevelRegistryTests.Check(s_support.GetMethod("CheckLookups"));
		}

		private static void Check(MethodInfo check, params object[] arguments)
		{
			Assert.IsNotNull(check, "LevelRegistryTestSupport has no such check");
			string error = (string)check.Invoke(null, arguments);
			Assert.IsNull(error, error);
		}

		private static Object GameData()
		{
			Object gameData = AssetDatabase.LoadMainAssetAtPath(GameDataPath);
			Assert.IsNotNull(gameData, GameDataPath + " not found");
			return gameData;
		}
	}
}
