using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.PlayModeSmokeTests
{
	/// <summary>
	/// EventManager's owned subscriptions (owner-scoped event subscriptions note).
	/// The test assembly cannot reference Assembly-CSharp, so the checks live in
	/// the editor-only OwnedEventTestSupport class and run here through reflection.
	/// </summary>
	[PrebuildSetup(typeof(PlayModeSmokeAutomationSetup))]
	[PostBuildCleanup(typeof(PlayModeSmokeAutomationSetup))]
	public sealed class OwnedEventTests
	{
		private static readonly Type s_support = Type.GetType("RiseAndSwine.TestSupport.OwnedEventTestSupport, Assembly-CSharp", throwOnError: true);

		// What Unity's == says during OnDestroy, measured on Unity 6.7. The owned
		// subscriptions are only as precise as these: an owner that were already
		// null in its own OnDestroy would miss the events it sends from there.
		private static readonly Dictionary<string, string> s_teardown = new Dictionary<string, string>
		{
			["self in OnDestroy after Destroy"] = "alive",
			["self in OnDestroy after DestroyImmediate"] = "alive",
			["sibling after Destroy, other already torn down"] = "alive",
			["sibling after Destroy, other not torn down yet"] = "alive",
			["sibling after DestroyImmediate, other already torn down"] = "alive",
			["sibling after DestroyImmediate, other not torn down yet"] = "alive",
			["parent or child after Destroy, other already torn down"] = "alive",
			["parent or child after Destroy, other not torn down yet"] = "alive",
			["parent or child after DestroyImmediate, other already torn down"] = "alive",
			["parent or child after DestroyImmediate, other not torn down yet"] = "alive",
			["own handler from OnDestroy after Destroy"] = "reached",
			["own handler from OnDestroy after DestroyImmediate"] = "reached",
		};

		// Each case starts from an empty probe bus, whatever an earlier case
		// left when it failed half way. A case that has not failed but left
		// something connected or alive fails here.
		[TearDown]
		public void ClearTheProbe()
		{
			bool failed = TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed;
			string left = (string)s_support.GetMethod("Clear", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
			if (!failed && left.Length != 0)
			{
				Assert.Fail("left behind: " + left);
			}
		}

		[UnityTest]
		[Timeout(60_000)]
		public IEnumerator TeardownMatchesWhatTheOwnersAssume()
		{
			var facts = new Dictionary<string, string>();
			yield return Run(s_support.GetMethod("MeasureTeardown", BindingFlags.Public | BindingFlags.Static), facts);
			Debug.Log("Owned event teardown facts:\n" + string.Join("\n", facts.OrderBy(fact => fact.Key).Select(fact => $"{fact.Key}: {fact.Value}")));
			CollectionAssert.AreEquivalent(s_teardown, facts);
		}

		[UnityTest]
		[Timeout(60_000)]
		public IEnumerator OwnedSubscriptionsKeepOrderAndEndWithTheirOwner()
		{
			var errors = new List<string>();
			yield return Run(s_support.GetMethod("CheckSubscriptions", BindingFlags.Public | BindingFlags.Static), errors);
			Assert.That(errors, Is.Empty, string.Join("\n", errors));
		}

		[Test]
		public void ConnectingToANullOwnerLogsAndConnectsNothing()
		{
			MethodInfo connect = s_support.GetMethod("ConnectToMissingOwner", BindingFlags.Public | BindingFlags.Static);
			Assert.That(connect, Is.Not.Null);
			foreach (string which in new[] { "null", "destroyed" })
			{
				LogAssert.Expect(LogType.Error, new Regex("the owner of .* is null or destroyed; the handler is not connected"));
				Assert.AreEqual(0, connect.Invoke(null, new object[] { which }), which);
			}
		}

		[Test]
		public void CombinedDelegatesNeverReachOwnedEntries()
		{
			MethodInfo check = s_support.GetMethod("CheckCombinedDelegates", BindingFlags.Public | BindingFlags.Static);
			Assert.That(check, Is.Not.Null);
			LogAssert.Expect(LogType.Error, new Regex("an owned handler must be a single method, not a combined delegate; the handler is not connected"));
			LogAssert.Expect(LogType.Error, new Regex("was connected with an owner and cannot be disconnected as part of a combined delegate"));
			var errors = new List<string>();
			check.Invoke(null, new object[] { errors });
			Assert.That(errors, Is.Empty, string.Join("\n", errors));
		}

		private static IEnumerator Run(MethodInfo method, object result)
		{
			Assert.That(method, Is.Not.Null);
			yield return (IEnumerator)method.Invoke(null, new[] { result });
		}
	}
}
