using System;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseAndSwine.Tests.NameGuards
{
	/// <summary>
	/// The part registry (PartRegistry, resource IDs note I2-4) registers the
	/// prefabs of GameData.m_parts in order under the frozen table's IDs, and
	/// the lookups by ID, and the old lookups by part type that now forward to
	/// them, find what the old scans found. The game code is in the
	/// predefined Assembly-CSharp, which an asmdef test cannot reference, so
	/// the checks are called through reflection (PartRegistryTestSupport).
	/// They build their own registry, save data and build menu, hidden, and
	/// destroy them; NameGuardTest checks that nothing is left behind.
	/// </summary>
	public sealed class PartRegistryTests : NameGuardTest
	{
		private const string GameDataPath = "Assets/ScriptableObject/GameData.asset";

		private static readonly Type s_support = Type.GetType("RiseAndSwine.TestSupport.PartRegistryTestSupport, Assembly-CSharp", throwOnError: true);

		// One definition per prefab of m_parts, in order, with the table's ID,
		// and frozen: the late registration the check tries logs an error.
		[Test]
		public void RegistrationFollowsGameDataParts()
		{
			LogAssert.Expect(LogType.Error, new Regex("^Registry<PartDefinition> is frozen and cannot register 'rs:part_registry_test'\\.$"));
			string error = (string)s_support.GetMethod("CheckRegistration").Invoke(null, new object[] { PartRegistryTests.GameData() });
			Assert.IsNull(error, error);
		}

		// Every part type but MAX, with and without the secret pumpkin.
		[Test]
		public void LookupsFindWhatTheScansFound([Values(false, true)] bool secretPumpkin)
		{
			string error = (string)s_support.GetMethod("CheckLookups").Invoke(null, new object[] { PartRegistryTests.GameData(), secretPumpkin });
			Assert.IsNull(error, error);
		}

		// MAX has no ID: each lookup logs that once and finds what the scan found.
		[Test]
		public void MaxLogsAndFindsWhatTheScansFound()
		{
			int lookups = (int)s_support.GetField("MaxLookups").GetValue(null);
			for (int i = 0; i < lookups; i++)
			{
				LogAssert.Expect(LogType.Error, "LegacyPartIds: 49 is not a part integer.");
			}
			string error = (string)s_support.GetMethod("CheckMaxLookups").Invoke(null, new object[] { PartRegistryTests.GameData() });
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
