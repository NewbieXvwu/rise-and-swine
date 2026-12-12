using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace RiseAndSwine.Tests
{
	/// <summary>Checks the app config pipeline against snapshots of the old MiniJSON one.</summary>
	// The test assembly cannot reference Assembly-CSharp, so the new pipeline and
	// the derived reward sequences are reached through AppConfigTestSupport. The
	// fixture files were captured from the old MiniJSON pipeline before the switch.
	public sealed class AppConfigTests
	{
		private const string SupportTypeName = "RiseAndSwine.TestSupport.AppConfigTestSupport, Assembly-CSharp";
		private static readonly Type SupportType = Type.GetType(SupportTypeName, throwOnError: true);
		private static readonly string FixtureDirectory = Path.Combine(Application.dataPath, "Tests", "AppConfig", "Fixtures");

		private static readonly string[] Sections =
		{
			"gameconfiguration",
			"virtualcatalog",
			"lootcraterewards",
			"defaultdailyprogram",
			"specialdays"
		};

		[Test]
		public void AllSectionsMatchCapturedSnapshots()
		{
			foreach (string section in Sections)
			{
				Assert.That(
					ReadString("Snapshot", section),
					Is.EqualTo(Fixture(section + ".txt")),
					"The new app-config pipeline changed section " + section + ", including key order or value types.");
			}
		}

		[Test]
		public void LootWheelInverseWeightBitsMatchCapturedValue()
		{
			Assert.That(
				ReadInt("WheelBits"),
				Is.EqualTo(int.Parse(Fixture("wheel-inverse-bits.txt").Trim())),
				"The loot wheel inverse-weight float sum changed.");
		}

		[Test]
		public void CrateThresholdSequencesMatchCapturedSnapshots()
		{
			Assert.That(
				ReadString("CrateThresholds"),
				Is.EqualTo(Fixture("crate-thresholds.txt")),
				"A loot crate threshold sequence changed.");
		}

		[Test]
		public void CatalogGrantOrderMatchesCapturedSnapshot()
		{
			Assert.That(
				ReadArray("CatalogIds"),
				Is.EqualTo(File.ReadAllLines(Path.Combine(FixtureDirectory, "catalog-ids.txt"))),
				"The virtual catalog grant order changed.");
		}

		[Test]
		public void SeededSlotRewardsMatchCapturedRandomState()
		{
			Assert.That(
				ReadString("SlotRewards"),
				Is.EqualTo(Fixture("slot-rewards.txt")),
				"The seeded crate-slot reward sequence or Random.state changed.");
		}

		// This reward of the seeded sequence is 75 scrap at +6 %. The shipped IL2CPP
		// game gives 79; Mono's double-precision float steps gave 80 until GetRewards
		// cast each step back to float. Every runtime must give 79.
		[Test]
		public void SeededScrapVariationRoundsInSinglePrecision()
		{
			const int slotIndex = 7;
			const int rewardIndex = 110;
			string[] slots = ReadString("SlotRewards").Split('\n');
			Assert.That(
				slots.Length,
				Is.GreaterThan(slotIndex),
				"The seeded reward snapshot has no slot " + slotIndex + ".");
			string slot = slots[slotIndex];
			Assert.That(
				slot,
				Does.StartWith("slot " + slotIndex + ":"),
				"Line " + slotIndex + " of the seeded reward snapshot is not slot " + slotIndex + ".");
			string[] rewards = slot.Substring(slot.IndexOf(':') + 1).Split(';');
			Assert.That(
				rewards.Length,
				Is.GreaterThan(rewardIndex),
				"Slot " + slotIndex + " has only " + rewards.Length + " rewards; index " + rewardIndex + " is missing.");
			Assert.That(rewards[rewardIndex], Is.EqualTo("4,0,0,0,79,0,0"), "75 scrap at +6 % must round in single precision, as IL2CPP does.");
		}

		// 75 scrap at +18 % is 88.5 in double, which rounds to even 88, but
		// 88.5000076f in single, which rounds to 89. The seeded sequence above never
		// draws +18 %, so the support helper finds that draw and runs the production
		// reward path with it.
		[Test]
		public void ScrapVariationAtPlusEighteenPercentRoundsInSinglePrecision()
		{
			const int scrapReward = 75;
			const int variationPercent = 18;
			const int singlePrecisionReward = 89;
			int scrap = ReadInt("ScrapRewardForVariation", scrapReward, variationPercent);
			Assert.That(scrap, Is.Not.EqualTo(-1), "No seed in the first 1000 draws +18 % for 75 scrap.");
			Assert.That(scrap, Is.EqualTo(singlePrecisionReward), "75 scrap at +18 % must round to 89 in single precision; a double-precision step gives 88.");
		}

		private static string Fixture(string name)
		{
			string path = Path.Combine(FixtureDirectory, name);
			Assert.That(File.Exists(path), Is.True, "Missing app-config fixture: " + path);
			return File.ReadAllText(path);
		}

		private static string ReadString(string methodName, params object[] arguments)
		{
			return (string)Invoke(methodName, arguments);
		}

		private static int ReadInt(string methodName, params object[] arguments)
		{
			return (int)Invoke(methodName, arguments);
		}

		private static string[] ReadArray(string methodName, params object[] arguments)
		{
			return (string[])Invoke(methodName, arguments);
		}

		private static object Invoke(string methodName, params object[] arguments)
		{
			MethodInfo method = null;
			foreach (MethodInfo candidate in SupportType.GetMethods(BindingFlags.Public | BindingFlags.Static))
			{
				if (candidate.Name == methodName && candidate.GetParameters().Length == arguments.Length)
				{
					method = candidate;
					break;
				}
			}
			Assert.That(method, Is.Not.Null, "Missing AppConfigTestSupport." + methodName);
			return method.Invoke(null, arguments);
		}
	}
}
