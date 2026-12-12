using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Tests.PlayModeSmoke
{
	/// <summary>Checks that reaching the goal box finishes the level and plays both goal clips.</summary>
	// GoalAreaTestSupport boots the real game and leaves it running, as every
	// driver here does, so this test belongs with the smoke tests that share the
	// Play session with a running game. In RiseAndSwine.AnimationTests it left
	// GameManager behind for the isolated playback tests that sort after it: the
	// StarLevelTransition test's call to the real LoadLevel then loaded LevelStub
	// and destroyed its object before the clip event could fire.
	[PrebuildSetup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	[PostBuildCleanup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	public sealed class GoalAreaPlaybackTests
	{
		private static readonly Type s_support = Type.GetType("RiseAndSwine.TestSupport.GoalAreaTestSupport, Assembly-CSharp", throwOnError: true);

		[UnityTest]
		[Timeout(180_000)]
		public IEnumerator GoalBoxFinishesTheLevelAndPlaysBothClips()
		{
			string profile = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "GoalAreaTest", Guid.NewGuid().ToString("N")));
			Directory.CreateDirectory(profile);
			s_support.GetMethod("Begin").Invoke(null, new object[] { profile });
			try
			{
				while (!(bool)s_support.GetProperty("Finished").GetValue(null))
				{
					yield return null;
				}
				string failure = (string)s_support.GetProperty("Failure").GetValue(null);
				Assert.That(failure, Is.Null.Or.Empty, failure);
				string report = (string)s_support.GetProperty("Report").GetValue(null);
				StringAssert.Contains("goal triggered", report);
			}
			finally
			{
				s_support.GetMethod("End").Invoke(null, null);
				if (Directory.Exists(profile))
				{
					Directory.Delete(profile, true);
				}
			}
		}
	}
}
