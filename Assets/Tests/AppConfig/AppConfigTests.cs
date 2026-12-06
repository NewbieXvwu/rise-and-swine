using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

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
