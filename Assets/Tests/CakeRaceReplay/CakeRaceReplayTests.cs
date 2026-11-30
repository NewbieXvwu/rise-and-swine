using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

// CakeRaceReplay(string) reads opponent replays and the personal bests saved
// in Progress.dat. F4 step 3 moves it from MiniJSON to Json.NET. The test
// assembly cannot reference Assembly-CSharp, so the readers and the cases are
// reached through CakeRaceReplayTestSupport. The fixtures were captured from
// the MiniJSON reader.
public sealed class CakeRaceReplayTests
{
	private static readonly Type SupportType = Type.GetType("CakeRaceReplayTestSupport, Assembly-CSharp", throwOnError: true);
	private static readonly string FixtureDirectory = Path.Combine(Application.dataPath, "Tests", "CakeRaceReplay", "Fixtures");

	[Test]
	public void BothReadersReadEveryCaseTheSame()
	{
		foreach (string[] c in Cases())
		{
			Assert.That(Call("DescribeNew", c[1]), Is.EqualTo(Call("DescribeOld", c[1])), c[0]);
			Assert.That(Call("OrderNew", c[1]), Is.EqualTo(Call("OrderOld", c[1])), c[0] + ": collect time order");
		}
	}

	[Test]
	public void EveryCaseMatchesTheCapturedSnapshot()
	{
		Dictionary<string, string> expected = Fixture("replays.txt").ToDictionary(f => f[0], f => f[1]);
		string[][] cases = Cases();
		Assert.That(cases.Select(c => c[0]), Is.EquivalentTo(expected.Keys), "The cases and the snapshot list different cases.");
		foreach (string[] c in cases)
		{
			Assert.That(Call("DescribeNew", c[1]), Is.EqualTo(expected[c[0]]), c[0]);
		}
	}

	[Test]
	public void CollectTimesKeepTheSinglePassHashtableOrder()
	{
		foreach (string[] c in Cases().Where(c => Call("DescribeNew", c[1]).StartsWith("valid=True", StringComparison.Ordinal)))
		{
			Assert.That(Call("OrderNew", c[1]), Is.EqualTo(Call("SinglePassOrder", c[1])), c[0]);
		}
	}

	[Test]
	public void TheWriterOutputIsUnchanged()
	{
		Dictionary<string, string> expected = Fixture("writer.txt").ToDictionary(f => "writer: " + f[0], f => f[1]);
		string[][] writer = Cases().Where(c => c[0].StartsWith("writer: ", StringComparison.Ordinal)).ToArray();
		Assert.That(writer.Select(c => c[0]), Is.EquivalentTo(expected.Keys));
		foreach (string[] c in writer)
		{
			Assert.That(c[1], Is.EqualTo(expected[c[0]]), c[0]);
		}
	}

	[Test]
	public void KnownDifferencesBetweenTheReaders()
	{
		Dictionary<string, string[]> expected = Fixture("known-differences.txt").ToDictionary(f => "known difference: " + f[0], f => f);
		string[][] cases = (string[][])SupportType.GetMethod("KnownDifferences").Invoke(null, null);
		Assert.That(cases.Select(c => c[0]), Is.EquivalentTo(expected.Keys));
		foreach (string[] c in cases)
		{
			Assert.That(Call("DescribeOld", c[1]), Is.EqualTo(expected[c[0]][1]), c[0] + ": MiniJSON");
			Assert.That(Call("DescribeNew", c[1]), Is.EqualTo(expected[c[0]][2]), c[0] + ": Json.NET");
		}
	}

	[Test]
	public void PersonalBestsSurviveProgressSaveAndLoad()
	{
		string directory = Path.Combine(Path.GetTempPath(), "cake-race-replay-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		string path = Path.Combine(directory, "Progress.dat");
		try
		{
			foreach (string[] c in Cases().Where(c => c[0].StartsWith("writer: ", StringComparison.Ordinal) || c[0] == "personal best"))
			{
				string loaded = Call("SaveAndLoadPersonalBest", c[1], path);
				Assert.That(loaded, Is.EqualTo(c[1]), c[0] + ": the stored text");
				Assert.That(Call("DescribeNew", loaded), Is.EqualTo(Call("DescribeNew", c[1])), c[0]);
			}
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	private static string[][] Cases()
	{
		return (string[][])SupportType.GetMethod("Cases").Invoke(null, null);
	}

	private static string Call(string method, params object[] arguments)
	{
		try
		{
			return (string)SupportType.GetMethod(method).Invoke(null, arguments);
		}
		catch (TargetInvocationException e)
		{
			throw e.InnerException;
		}
	}

	private static IEnumerable<string[]> Fixture(string name)
	{
		return File.ReadAllLines(Path.Combine(FixtureDirectory, name)).Where(l => l.Length > 0).Select(l => l.Split('\t'));
	}
}
