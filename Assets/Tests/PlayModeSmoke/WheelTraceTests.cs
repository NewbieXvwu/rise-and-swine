using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class WheelTraceTests
{
	private static readonly Type Support = Type.GetType("WheelTraceTestSupport, Assembly-CSharp", throwOnError: true);
	private static readonly MethodInfo BeginMethod = Support.GetMethod(
		"Begin", BindingFlags.Public | BindingFlags.Static, null,
		new[] { typeof(string), typeof(string), typeof(int) }, null);
	private static readonly MethodInfo EndMethod = Support.GetMethod(
		"End", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
	private static readonly PropertyInfo FinishedProperty = Support.GetProperty("Finished", BindingFlags.Public | BindingFlags.Static);
	private static readonly PropertyInfo FailureProperty = Support.GetProperty("Failure", BindingFlags.Public | BindingFlags.Static);
	private static readonly PropertyInfo RewardProperty = Support.GetProperty("GrantedReward", BindingFlags.Public | BindingFlags.Static);

	[UnityTest]
	[Timeout(120_000)]
	public IEnumerator RealMainMenuWheelTrace()
	{
		string profile = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "WheelTrace", "Profile"));
		string trace = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "WheelTrace", "current.txt"));
		Directory.CreateDirectory(profile);
		Assert.That(BeginMethod, Is.Not.Null);
		Assert.That(EndMethod, Is.Not.Null);
		Assert.That(FinishedProperty, Is.Not.Null);
		Assert.That(FailureProperty, Is.Not.Null);
		Assert.That(RewardProperty, Is.Not.Null);
		BeginMethod.Invoke(null, new object[] { profile, trace, 1234567 });
		try
		{
			while (!(bool)FinishedProperty.GetValue(null))
			{
				yield return null;
			}
			Assert.That(FailureProperty.GetValue(null), Is.Null.Or.Empty, "Wheel trace failed: " + FailureProperty.GetValue(null));
			Assert.That(File.Exists(trace), Is.True, "No wheel trace was written.");
			Assert.That(RewardProperty.GetValue(null), Is.Not.Null, "The real spin did not grant a reward.");
			Assert.That(RewardProperty.GetValue(null), Is.Not.Empty, "The real spin granted an empty reward.");
		}
		finally
		{
			EndMethod.Invoke(null, null);
		}
	}
}
