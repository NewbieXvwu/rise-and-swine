#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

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
#endif
