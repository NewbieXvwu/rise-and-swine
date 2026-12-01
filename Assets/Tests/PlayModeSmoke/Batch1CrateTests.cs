using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class Batch1CrateTests
{
	private const string SupportName = "Batch1CrateTestSupport, Assembly-CSharp";
	private static readonly Type Support = Type.GetType(SupportName, true);

	[UnityTest]
	[Timeout(180_000)]
	public IEnumerator PopupCrateOpensAndCloses() => Run(false);

	[UnityTest]
	[Timeout(180_000)]
	public IEnumerator PausedInLevelCrateOpensAndCloses() => Run(true);

	private static IEnumerator Run(bool inLevel)
	{
		string profile = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "Batch1Crate", Guid.NewGuid().ToString("N")));
		Directory.CreateDirectory(profile);
		Support.GetMethod("Begin", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { profile, inLevel });
		try
		{
			while (!(bool)Support.GetProperty("Finished").GetValue(null)) yield return null;
			string failure = (string)Support.GetProperty("Failure").GetValue(null);
			Assert.That(failure, Is.Null.Or.Empty, failure);
		}
		finally
		{
			Support.GetMethod("End", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
			if (Directory.Exists(profile)) Directory.Delete(profile, true);
		}
	}
}
