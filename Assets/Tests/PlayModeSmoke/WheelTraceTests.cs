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

	[UnityTest]
	[Timeout(120_000)]
	public IEnumerator RealMainMenuWheelTrace()
	{
		string profile = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "WheelTrace", "Profile"));
		string trace = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "WheelTrace", "current.txt"));
		Directory.CreateDirectory(profile);
		Invoke("Begin", profile, trace, 1234567);
		try
		{
			while (!(bool)Property("Finished"))
			{
				yield return null;
			}
			Assert.That(Property("Failure"), Is.Null.Or.Empty, "Wheel trace failed: " + Property("Failure"));
			Assert.That(File.Exists(trace), Is.True, "No wheel trace was written.");
		}
		finally
		{
			Invoke("End");
		}
	}

	private static object Property(string name)
	{
		return Support.GetProperty(name, BindingFlags.Public | BindingFlags.Static).GetValue(null);
	}

	private static void Invoke(string name, params object[] arguments)
	{
		foreach (MethodInfo method in Support.GetMethods(BindingFlags.Public | BindingFlags.Static))
		{
			if (method.Name == name && method.GetParameters().Length == arguments.Length)
			{
				method.Invoke(null, arguments);
				return;
			}
		}
		Assert.Fail("Missing WheelTraceTestSupport." + name);
	}
}
