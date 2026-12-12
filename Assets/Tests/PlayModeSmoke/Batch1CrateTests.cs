using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Tests.PlayModeSmoke
{
	/// <summary>Opens and closes loot crates in the real scenes.</summary>
	// End-to-end loot crate runs with the batch 1 baked rigs (reward elements and
	// close button), driven by Batch1CrateTestSupport in the real scenes: the menu
	// popup closed with its button and with Esc, and an in-level crate opened with
	// time stopped. The test assembly cannot reference Assembly-CSharp, so the
	// driver is started and polled through reflection.
	[PrebuildSetup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	[PostBuildCleanup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	public sealed class Batch1CrateTests
	{
		private static readonly Type Support = Type.GetType("RiseAndSwine.TestSupport.Batch1CrateTestSupport, Assembly-CSharp", true);

		[UnityTest]
		[Timeout(180_000)]
		public IEnumerator PopupCrateClosesWithItsButton() => Run("close");

		[UnityTest]
		[Timeout(180_000)]
		public IEnumerator PopupCrateClosesWithEscape() => Run("escape");

		[UnityTest]
		[Timeout(180_000)]
		public IEnumerator InLevelCrateOpensWithTimeStopped() => Run("level");

		private static IEnumerator Run(string mode)
		{
			string profile = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "Batch1Crate", Guid.NewGuid().ToString("N")));
			Directory.CreateDirectory(profile);
			Support.GetMethod("Begin", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { profile, mode });
			try
			{
				while (!(bool)Support.GetProperty("Finished").GetValue(null))
				{
					yield return null;
				}
				string failure = (string)Support.GetProperty("Failure").GetValue(null);
				string report = (string)Support.GetProperty("Report").GetValue(null);
				Debug.Log("Batch 1 crate (" + mode + "):\n" + report);
				Assert.That(failure, Is.Null.Or.Empty, failure + "\n" + report);
			}
			finally
			{
				Support.GetMethod("End", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
				if (Directory.Exists(profile))
				{
					Directory.Delete(profile, true);
				}
			}
		}
	}
}
