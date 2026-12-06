#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

[PrebuildSetup(typeof(RiseAndSwine.AnimationTests.GoalAreaAutomationSetup))]
[PostBuildCleanup(typeof(RiseAndSwine.AnimationTests.GoalAreaAutomationSetup))]
public sealed class GoalAreaPlaybackTests
{
	private static readonly Type Support = Type.GetType("RiseAndSwine.TestSupport.GoalAreaTestSupport, Assembly-CSharp", throwOnError: true);

	[UnityTest]
	[Timeout(180_000)]
	public IEnumerator GoalBoxFinishesTheLevelAndPlaysBothClips()
	{
		string profile = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "GoalAreaTest", Guid.NewGuid().ToString("N")));
		Directory.CreateDirectory(profile);
		Support.GetMethod("Begin").Invoke(null, new object[] { profile });
		try
		{
			while (!(bool)Support.GetProperty("Finished").GetValue(null))
			{
				yield return null;
			}
			string failure = (string)Support.GetProperty("Failure").GetValue(null);
			Assert.That(failure, Is.Null.Or.Empty, failure);
			string report = (string)Support.GetProperty("Report").GetValue(null);
			StringAssert.Contains("goal triggered", report);
		}
		finally
		{
			Support.GetMethod("End").Invoke(null, null);
			if (Directory.Exists(profile))
			{
				Directory.Delete(profile, true);
			}
		}
	}
}

namespace RiseAndSwine.AnimationTests
{
	/// <summary>
	/// Marks the GoalArea playback test session as <c>ModSessionKind.Automation</c>
	/// so it never touches user <c>active.json</c> or Editor <c>PlayerPrefs</c>.
	/// </summary>
	public sealed class GoalAreaAutomationSetup : IPrebuildSetup, IPostBuildCleanup
	{
		private const string AutomationSessionStateKey = "RiseAndSwine.ModLoader.Automation";
		private const string PrevAutomationKey = "RiseAndSwine.GoalAreaTests.PrevAutomation";

		/// <summary>Sets the automation SessionState flag before PlayMode tests boot.</summary>
		public void Setup()
		{
			if (SessionState.GetInt(PrevAutomationKey, -1) < 0)
			{
				bool previous = SessionState.GetBool(AutomationSessionStateKey, false);
				SessionState.SetInt(PrevAutomationKey, previous ? 1 : 0);
			}
			SessionState.SetBool(AutomationSessionStateKey, true);
		}

		/// <summary>Restores the automation SessionState flag after PlayMode tests finish.</summary>
		public void Cleanup()
		{
			int previous = SessionState.GetInt(PrevAutomationKey, -1);
			if (previous < 0)
			{
				return;
			}
			if (previous == 0)
			{
				SessionState.EraseBool(AutomationSessionStateKey);
			}
			else
			{
				SessionState.SetBool(AutomationSessionStateKey, true);
			}
			SessionState.EraseInt(PrevAutomationKey);
		}
	}
}
#endif
