using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseAndSwine.Tests.Parts
{
	/// <summary>
	/// The part registry (PartRegistry, resource IDs note I2-4) registers the
	/// prefabs of GameData.m_parts in order under the frozen table's IDs, the
	/// lookups by ID, and the old lookups by part type that now forward to
	/// them, find what the old scans found, and the registry is built once,
	/// lazily with an error when nothing built it, and again for other data.
	/// The game code is in the predefined Assembly-CSharp, which an asmdef
	/// test cannot reference, so the checks are called through reflection
	/// (PartRegistryTestSupport). They run game code: they build registries,
	/// swap the static one and the save data, and make hidden copies of
	/// GameData, a build menu and parts, and put all of it back. No scene is
	/// opened; the tear-down fails a test that leaves a GameObject, a hidden
	/// object or a content definition behind.
	/// </summary>
	public sealed class PartRegistryTests
	{
		private const string GameDataPath = "Assets/ScriptableObject/GameData.asset";

		private static readonly Type s_support = Type.GetType("RiseAndSwine.TestSupport.PartRegistryTestSupport, Assembly-CSharp", throwOnError: true);

		private HashSet<EntityId> m_objects;

		[SetUp]
		public void RecordObjects()
		{
			m_objects = new HashSet<EntityId>(PartRegistryTests.NonAssetObjects().Select(item => item.GetEntityId()));
		}

		[TearDown]
		public void NothingIsLeftBehind()
		{
			List<string> created = PartRegistryTests.LeftBehind(m_objects);
			Assert.IsEmpty(created, "The test left objects behind:\n" + string.Join("\n", created));
		}

		// The tear-down sees a definition the registry made, which has no hide
		// flags: the registry does not set any.
		[Test]
		public void TheTearDownSeesALeakedDefinition()
		{
			PartDefinition leaked = PartDefinition.Create(ResourceId.Parse("rs:part_registry_test"), null);
			try
			{
				Assert.AreEqual(HideFlags.None, leaked.hideFlags);
				CollectionAssert.Contains(PartRegistryTests.LeftBehind(m_objects), "PartDefinition  (None)");
			}
			finally
			{
				Object.DestroyImmediate(leaked);
			}
		}

		// One definition per prefab of m_parts, in order, with the table's ID,
		// and frozen: the late registration the check tries logs an error.
		[Test]
		public void RegistrationFollowsGameDataParts()
		{
			LogAssert.Expect(LogType.Error, "Registry<PartDefinition> is frozen and cannot register 'rs:part_registry_test'.");
			PartRegistryTests.Check(s_support.GetMethod("CheckRegistration"), PartRegistryTests.GameData());
		}

		// Every part type but MAX, with and without the secret pumpkin.
		[Test]
		public void LookupsFindWhatTheScansFound([Values(false, true)] bool secretPumpkin)
		{
			PartRegistryTests.Check(s_support.GetMethod("CheckLookups"), PartRegistryTests.GameData(), secretPumpkin);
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
			PartRegistryTests.Check(s_support.GetMethod("CheckMaxLookups"), PartRegistryTests.GameData());
		}

		// Initialize without data logs and builds nothing; a lookup before
		// Initialize logs and builds; Initialize with the same data keeps that
		// registry; a lookup in other data logs and builds for that data.
		[Test]
		public void InitializeAndLookupsBuildOnceAndLogWhenEarlyOrMismatched()
		{
			LogAssert.Expect(LogType.Error, "PartRegistry: there is no GameData to register the parts from.");
			LogAssert.Expect(LogType.Error, "PartRegistry: a part was looked up before GameManager registered the parts.");
			LogAssert.Expect(LogType.Error, "PartRegistry: a part was looked up in another GameData than the one the parts were registered from.");
			PartRegistryTests.Check(s_support.GetMethod("CheckLifecycle"), PartRegistryTests.GameData());
		}

		// Build leaves out, with an error each, an empty entry, an entry
		// without a part, a part type without an ID (Unknown, and MAX, which
		// the table also reports) and a repeated ID, whose first prefab wins;
		// without data it logs and throws.
		[Test]
		public void BuildSkipsBadEntriesAndKeepsTheFirstOfAnId()
		{
			LogAssert.Expect(LogType.Error, "PartRegistry: GameData.m_parts has an entry without a part.");
			LogAssert.Expect(LogType.Error, "PartRegistry: GameData.m_parts has an entry without a part.");
			LogAssert.Expect(LogType.Error, "PartRegistry: PartRegistryUnknown has the part type Unknown, which has no resource ID.");
			LogAssert.Expect(LogType.Error, "LegacyPartIds: 49 is not a part integer.");
			LogAssert.Expect(LogType.Error, "PartRegistry: PartRegistryMax has the part type MAX, which has no resource ID.");
			LogAssert.Expect(LogType.Error, new Regex("^PartRegistry: PartRegistryDuplicate and .+ are both 'rs:balloon'; lookups find .+\\.$"));
			LogAssert.Expect(LogType.Error, "PartRegistry: there is no GameData to build the parts from.");
			PartRegistryTests.Check(s_support.GetMethod("CheckBuildSkips"), PartRegistryTests.GameData());
		}

		private static void Check(MethodInfo check, params object[] arguments)
		{
			Assert.IsNotNull(check, "PartRegistryTestSupport has no such check");
			string error = (string)check.Invoke(null, arguments);
			Assert.IsNull(error, error);
		}

		private static Object GameData()
		{
			Object gameData = AssetDatabase.LoadMainAssetAtPath(GameDataPath);
			Assert.IsNotNull(gameData, GameDataPath + " not found");
			return gameData;
		}

		private static List<string> LeftBehind(HashSet<EntityId> before)
		{
			return PartRegistryTests.NonAssetObjects()
				.Where(item => !before.Contains(item.GetEntityId()))
				.Select(item => item.GetType().Name + " " + item.name + " (" + item.hideFlags + ")")
				.ToList();
		}

		// Objects that are not assets: GameObjects, anything marked not to be
		// saved (the hidden copies), and content definitions, which the
		// registry makes in memory without hide flags.
		private static IEnumerable<Object> NonAssetObjects()
		{
			return Resources.FindObjectsOfTypeAll<Object>()
				.Where(item => !EditorUtility.IsPersistent(item) &&
							   (item is GameObject || item is ContentDefinition || (item.hideFlags & HideFlags.DontSave) != 0));
		}
	}
}
