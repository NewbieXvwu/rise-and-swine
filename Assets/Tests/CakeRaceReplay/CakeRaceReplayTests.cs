using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace RiseAndSwine.Tests
{
	/// <summary>Checks the cake race replay reader against fixtures captured from MiniJSON.</summary>
	// CakeRaceReplay(string) reads opponent replays and the personal bests saved
	// in Progress.dat. F4 step 3 moved it from MiniJSON to Json.NET; both readers
	// read every case the same before MiniJSON was deleted, and the fixtures were
	// captured from MiniJSON. The test assembly cannot reference Assembly-CSharp,
	// so the reader and the cases are reached through CakeRaceReplayTestSupport.
	public sealed class CakeRaceReplayTests
	{
		private static readonly Type SupportType = Type.GetType("RiseAndSwine.TestSupport.CakeRaceReplayTestSupport, Assembly-CSharp", throwOnError: true);
		private static readonly string FixtureDirectory = Path.Combine(Application.dataPath, "Tests", "CakeRaceReplay", "Fixtures");

		[Test]
		public void EveryCaseMatchesTheCapturedSnapshot()
		{
			Dictionary<string, string> expected = Fixture("replays.txt").ToDictionary(f => f[0], f => f[1]);
			string[][] cases = Cases();
			Assert.That(cases.Select(c => c[0]), Is.EquivalentTo(expected.Keys), "The cases and the snapshot list different cases.");
			foreach (string[] c in cases)
			{
				Assert.That(Call("Describe", c[1]), Is.EqualTo(expected[c[0]]), c[0]);
			}
		}

		[Test]
		public void CollectTimesKeepTheSinglePassHashtableOrder()
		{
			foreach (string[] c in Cases().Where(c => Call("Describe", c[1]).StartsWith("valid=True", StringComparison.Ordinal)))
			{
				Assert.That(Call("Order", c[1]), Is.EqualTo(Call("SinglePassOrder", c[1])), c[0]);
			}
		}

		// The leading-NUL key is not a cake index, but it still occupies a Mono
		// Hashtable bucket. This literal guards the expected order without asking
		// MonoOrderedTable what it should be.
		[Test]
		public void LeadingNulCollectTimeKeyKeepsTheCapturedOrder()
		{
			string json = Cases().Where(c => c[0] == "edge: leading NUL collect-time key is skipped").Select(c => c[1]).Single();
			Assert.That(Call("Order", json), Is.EqualTo("2:30,0:10"));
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
				// Column 1 is what MiniJSON made of the text, kept as a record.
				Assert.That(Call("Describe", c[1]), Is.EqualTo(expected[c[0]][2]), c[0]);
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
					Assert.That(Call("Describe", loaded), Is.EqualTo(Call("Describe", c[1])), c[0]);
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
}
