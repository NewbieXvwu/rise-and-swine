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
	public sealed class AutoBuildSampleTests
	{
		private static readonly Type s_support = Type.GetType("RiseAndSwine.TestSupport.AutoBuildSampleTestSupport, Assembly-CSharp", true);

		[UnityTest]
		[Timeout(180_000)]
		public IEnumerator PigMechanicBuildsLevelOneInTheRecordedOrder()
		{
			string profile = Path.Combine(Path.GetTempPath(), "rs-auto-build-sample-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(profile);
			s_support.GetMethod("Begin", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { profile });
			try
			{
				while (!(bool)s_support.GetProperty("Finished").GetValue(null))
				{
					yield return null;
				}
				string failure = (string)s_support.GetProperty("Failure").GetValue(null);
				Assert.That(failure, Is.Null.Or.Empty, failure);
				string sample = (string)s_support.GetProperty("Sample").GetValue(null);
				string library = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "Samples"));
				Directory.CreateDirectory(library);
				string actual = Path.Combine(library, "AutoBuildLevel.txt");
				File.WriteAllText(actual, sample);
				string expected = Path.Combine(Application.dataPath, "Tests", "Samples", "Expected", "AutoBuildLevel.txt");
				Assert.That(File.Exists(expected), Is.True, "Missing sample " + expected + "; record it from the old code's output: " + actual);
				Assert.That(sample, Is.EqualTo(File.ReadAllText(expected)), "The pig mechanic built level 1-1 differently; see " + actual);
			}
			finally
			{
				s_support.GetMethod("End", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
				if (Directory.Exists(profile))
				{
					Directory.Delete(profile, true);
				}
			}
		}
	}
}
