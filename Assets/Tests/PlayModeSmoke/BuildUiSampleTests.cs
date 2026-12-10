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
	/// The build screen on level 1-1, the sandbox S-F and the race level R-1,
	/// compared with Assets/Tests/Samples/Expected/BuildUi.txt, which the
	/// enum-based code recorded before I2-5c of the resource IDs note moved
	/// the build screen to resource IDs: the build menu, the part selector's
	/// order and buttons, every lookup by part, the part listing and its skin
	/// buttons, placements that clear and collect parts, the flight menu's
	/// gadget buttons and the saved part keys (BuildUiSampleTestSupport). The
	/// output of each run is written to Library/Samples/BuildUi.txt.
	/// </summary>
	[PrebuildSetup(typeof(GameStateRunStart))]
	public sealed class BuildUiSampleTests
	{
		private const string SampleName = "BuildUi.txt";
		private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;

		private static readonly Type s_support = Type.GetType("RiseAndSwine.TestSupport.BuildUiSampleTestSupport, Assembly-CSharp", true);
		private static readonly MethodInfo s_begin = s_support.GetMethod("Begin", PublicStatic);
		private static readonly MethodInfo s_end = s_support.GetMethod("End", PublicStatic);
		private static readonly PropertyInfo s_finished = s_support.GetProperty("Finished", PublicStatic);
		private static readonly PropertyInfo s_failure = s_support.GetProperty("Failure", PublicStatic);
		private static readonly PropertyInfo s_sample = s_support.GetProperty("Sample", PublicStatic);

		private string m_profile;

		[UnityTest]
		[Timeout(600_000)]
		public IEnumerator BuildScreenAnswersAsRecorded()
		{
			Assert.That(s_begin != null && s_end != null && s_finished != null && s_failure != null && s_sample != null, Is.True,
				"BuildUiSampleTestSupport.Begin, End, Finished, Failure or Sample was not found");
			m_profile = Path.Combine(Path.GetTempPath(), "rs-build-ui-sample-" + Guid.NewGuid().ToString("N"));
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
				string transitions = GameStateTransitionLog.Finish(nameof(BuildUiSampleTests) + "." + nameof(BuildScreenAnswersAsRecorded), false);
				string sample = (string)s_sample.GetValue(null);
				string library = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "Samples"));
				Directory.CreateDirectory(library);
				string actual = Path.Combine(library, SampleName);
				File.WriteAllText(actual, sample);
				string expected = Path.Combine(Application.dataPath, "Tests", "Samples", "Expected", SampleName);
				Assert.That(File.Exists(expected), Is.True, "Missing sample " + expected + "; record it from the old code's output: " + actual);
				Assert.That(sample, Is.EqualTo(File.ReadAllText(expected)), "The build screen answered differently; see " + actual);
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
