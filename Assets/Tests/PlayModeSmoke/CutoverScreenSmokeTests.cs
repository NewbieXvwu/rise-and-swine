using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Tests.PlayModeSmoke
{
	/// <summary>Walks the screens with converted animations in the real game.</summary>
	// The test assembly cannot reference the predefined Assembly-CSharp, so the
	// real-flow driver lives in the editor-only CutoverScreenSmokeTestSupport
	// class and this test starts it and polls its result.
	[PrebuildSetup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	[PostBuildCleanup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	public sealed class CutoverScreenSmokeTests
	{
		private const string SupportTypeName = "RiseAndSwine.TestSupport.CutoverScreenSmokeTestSupport, Assembly-CSharp";
		private static readonly Type SupportType = Type.GetType(SupportTypeName, throwOnError: true);

		[UnityTest]
		[Timeout(150_000)]
		public IEnumerator EveryCutoverScreenRuns()
		{
			string profile = Path.GetFullPath(Path.Combine(
				Application.dataPath, "..", "Library", "CutoverScreenSmoke", Guid.NewGuid().ToString("N")));
			Directory.CreateDirectory(profile);
			bool previousIgnore = LogAssert.ignoreFailingMessages;
			// The driver records errors with the stage that produced them, so a
			// screen that logs one fails with a useful report instead of the
			// framework's first unexpected message.
			LogAssert.ignoreFailingMessages = true;
			Invoke("Begin", profile);
			try
			{
				while (!(bool)Property("Finished"))
				{
					yield return null;
				}

				string failure = (string)Property("Failure");
				string report = (string)Property("Report");
				Debug.Log("Cutover screen smoke:\n" + report);
				Assert.That(failure, Is.Null.Or.Empty, "The cutover screen smoke run failed: " + failure + "\n" + report);
			}
			finally
			{
				Invoke("End");
				LogAssert.ignoreFailingMessages = previousIgnore;
				if (Directory.Exists(profile))
				{
					Directory.Delete(profile, true);
				}
			}
		}

		private static object Property(string name)
		{
			PropertyInfo property = SupportType.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
			Assert.That(property, Is.Not.Null, "Missing CutoverScreenSmokeTestSupport." + name);
			return property.GetValue(null);
		}

		private static void Invoke(string methodName, params object[] arguments)
		{
			MethodInfo method = null;
			foreach (MethodInfo candidate in SupportType.GetMethods(BindingFlags.Public | BindingFlags.Static))
			{
				if (candidate.Name == methodName && candidate.GetParameters().Length == arguments.Length)
				{
					method = candidate;
					break;
				}
			}
			Assert.That(method, Is.Not.Null, "Missing CutoverScreenSmokeTestSupport." + methodName);
			method.Invoke(null, arguments);
		}
	}
}
