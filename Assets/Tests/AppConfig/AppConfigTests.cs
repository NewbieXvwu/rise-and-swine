using System;
using System.Reflection;
using NUnit.Framework;

// The test assembly cannot reference Assembly-CSharp, so the two pipelines and
// the derived reward sequences are reached through AppConfigTestSupport.
public sealed class AppConfigTests
{
	private const string SupportTypeName = "AppConfigTestSupport, Assembly-CSharp";
	private static readonly Type SupportType = Type.GetType(SupportTypeName, throwOnError: true);

	private static readonly string[] Sections =
	{
		"gameconfiguration",
		"virtualcatalog",
		"lootcraterewards",
		"defaultdailyprogram",
		"specialdays"
	};

	[Test]
	public void AllSectionsMatchOldPipeline()
	{
		foreach (string section in Sections)
		{
			Assert.That(
				ReadString("SnapshotNew", section),
				Is.EqualTo(ReadString("SnapshotOld", section)),
				"The new app-config pipeline changed section " + section + ", including key order or value types.");
		}
	}

	[Test]
	public void LootWheelInverseWeightBitsMatchOldPipeline()
	{
		Assert.That(
			ReadInt("WheelBitsNew"),
			Is.EqualTo(ReadInt("WheelBitsOld")),
			"The loot wheel inverse-weight float sum changed.");
	}

	[Test]
	public void CrateThresholdSequencesMatchOldPipeline()
	{
		Assert.That(
			ReadString("CrateThresholdsNew"),
			Is.EqualTo(ReadString("CrateThresholdsOld")),
			"A loot crate threshold sequence changed.");
	}

	[Test]
	public void CatalogGrantOrderMatchesOldPipeline()
	{
		Assert.That(
			ReadArray("CatalogIdsNew"),
			Is.EqualTo(ReadArray("CatalogIdsOld")),
			"The virtual catalog grant order changed.");
	}

	[Test]
	public void SeededSlotRewardsMatchOldRandomState()
	{
		Assert.That(
			ReadString("SlotRewardsNew"),
			Is.EqualTo(ReadString("SlotRewardsOld")),
			"The seeded crate-slot reward sequence or Random.state changed.");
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
