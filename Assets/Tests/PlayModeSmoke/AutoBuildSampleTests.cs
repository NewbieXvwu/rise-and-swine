using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Tests.PlayModeSmoke
{
	/// <summary>
	/// The pig mechanic building level 1-1's blueprint in the real game, compared
	/// with Assets/Tests/Samples/Expected/AutoBuildLevel.txt, which the enum-based
	/// code recorded before the resource IDs migration (I2-1b). The EditMode
	/// sample BlueprintAutoBuildOrder.txt covers SetAutoBuildOrder on every
	/// blueprint; this one covers the parts the mechanic actually builds, in the
	/// contraption's part list (level 1-1's pig goes into a frame's cell, which
	/// moves that frame after it). The
	/// output of each run is written to Library/Samples/AutoBuildLevel.txt.
	/// </summary>
	[PrebuildSetup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	[PostBuildCleanup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	public sealed class AutoBuildSampleTests
	{
		private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;

		private static readonly Type s_support = Type.GetType("RiseAndSwine.TestSupport.AutoBuildSampleTestSupport, Assembly-CSharp", true);
		private static readonly MethodInfo s_begin = s_support.GetMethod("Begin", PublicStatic);
		private static readonly MethodInfo s_end = s_support.GetMethod("End", PublicStatic);
		private static readonly PropertyInfo s_finished = s_support.GetProperty("Finished", PublicStatic);
		private static readonly PropertyInfo s_failure = s_support.GetProperty("Failure", PublicStatic);
		private static readonly PropertyInfo s_sample = s_support.GetProperty("Sample", PublicStatic);

		private string m_profile;

		[UnityTest]
		[Timeout(180_000)]
		public IEnumerator PigMechanicBuildsLevelOneInTheRecordedOrder()
		{
			Assert.That(s_begin != null && s_end != null && s_finished != null && s_failure != null && s_sample != null, Is.True,
				"AutoBuildSampleTestSupport.Begin, End, Finished, Failure or Sample was not found");
			m_profile = Path.Combine(Path.GetTempPath(), "rs-auto-build-sample-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(m_profile);
			try
			{
				GameStateTransitionLog.Begin();
				s_begin.Invoke(null, new object[] { m_profile });
				while (!(bool)s_finished.GetValue(null))
				{
					yield return null;
				}
				string failure = (string)s_failure.GetValue(null);
				Assert.That(failure, Is.Null.Or.Empty, failure);
				string transitions = GameStateTransitionLog.Finish(nameof(AutoBuildSampleTests) + "." + nameof(PigMechanicBuildsLevelOneInTheRecordedOrder), false);
				string sample = (string)s_sample.GetValue(null);
				string library = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "Samples"));
				Directory.CreateDirectory(library);
				string actual = Path.Combine(library, "AutoBuildLevel.txt");
				File.WriteAllText(actual, sample);
				string expected = Path.Combine(Application.dataPath, "Tests", "Samples", "Expected", "AutoBuildLevel.txt");
				Assert.That(File.Exists(expected), Is.True, "Missing sample " + expected + "; record it from the old code's output: " + actual);
				Assert.That(sample, Is.EqualTo(File.ReadAllText(expected)), "The pig mechanic built level 1-1 differently; see " + actual);
				Assert.That(transitions, Is.Null, transitions);
			}
			finally
			{
				Clean();
			}
		}

		// A timed-out test may never reach its finally; the tear-down still runs.
		// End only restores once.
		[TearDown]
		public void TearDown()
		{
			Clean();
		}

		private void Clean()
		{
			GameStateTransitionLog.Stop();
			s_end?.Invoke(null, null);
			if (m_profile != null && Directory.Exists(m_profile))
			{
				Directory.Delete(m_profile, true);
			}
			m_profile = null;
		}
	}
}
