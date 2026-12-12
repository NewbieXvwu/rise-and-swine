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
	/// A contraption with Balloons2, Balloons3 and Sandbag3 started on level
	/// 1-1, compared with Assets/Tests/Samples/Expected/BalloonSandbagStart.txt,
	/// which the enum-based code recorded before I2-5a of the resource IDs note
	/// moved the part behaviours to resource IDs: each running part's ID after
	/// the balloons and sandbags rewrote their identity, the balance joints,
	/// and the parts Contraption.ActivateOnePartOfType selects. The output of
	/// each run is written to Library/Samples/BalloonSandbagStart.txt.
	/// </summary>
	[PrebuildSetup(typeof(GameStateRunStart))]
	public sealed class BalloonSandbagSampleTests
	{
		private const string SampleName = "BalloonSandbagStart.txt";
		private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;

		private static readonly Type s_support = Type.GetType("RiseAndSwine.TestSupport.BalloonSandbagSampleTestSupport, Assembly-CSharp", true);
		private static readonly MethodInfo s_begin = s_support.GetMethod("Begin", PublicStatic);
		private static readonly MethodInfo s_end = s_support.GetMethod("End", PublicStatic);
		private static readonly PropertyInfo s_finished = s_support.GetProperty("Finished", PublicStatic);
		private static readonly PropertyInfo s_failure = s_support.GetProperty("Failure", PublicStatic);
		private static readonly PropertyInfo s_sample = s_support.GetProperty("Sample", PublicStatic);

		private string m_profile;

		[UnityTest]
		[Timeout(180_000)]
		public IEnumerator BalloonsAndSandbagsStartAsRecorded()
		{
			Assert.That(s_begin != null && s_end != null && s_finished != null && s_failure != null && s_sample != null, Is.True,
				"BalloonSandbagSampleTestSupport.Begin, End, Finished, Failure or Sample was not found");
			m_profile = Path.Combine(Path.GetTempPath(), "rs-balloon-sandbag-sample-" + Guid.NewGuid().ToString("N"));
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
				string transitions = GameStateTransitionLog.Finish(nameof(BalloonSandbagSampleTests) + "." + nameof(BalloonsAndSandbagsStartAsRecorded), false);
				string sample = (string)s_sample.GetValue(null);
				string library = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "Samples"));
				Directory.CreateDirectory(library);
				string actual = Path.Combine(library, SampleName);
				File.WriteAllText(actual, sample);
				string expected = Path.Combine(Application.dataPath, "Tests", "Samples", "Expected", SampleName);
				Assert.That(File.Exists(expected), Is.True, "Missing sample " + expected + "; record it from the old code's output: " + actual);
				Assert.That(sample, Is.EqualTo(File.ReadAllText(expected)), "The balloons and sandbags started differently; see " + actual);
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
