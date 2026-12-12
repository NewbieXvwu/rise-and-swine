using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Tests.PlayModeSmoke
{
	/// <summary>Spins the main menu's loot wheel with a fixed seed, writes a frame-by-frame trace and checks the reward and the inventory.</summary>
	[PrebuildSetup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	[PostBuildCleanup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	public sealed class WheelTraceTests
	{
		private static readonly Type Support = Type.GetType("RiseAndSwine.TestSupport.WheelTraceTestSupport, Assembly-CSharp", throwOnError: true);
		private static readonly MethodInfo BeginMethod = Support.GetMethod(
			"Begin", BindingFlags.Public | BindingFlags.Static, null,
			new[] { typeof(string), typeof(string), typeof(int) }, null);
		private static readonly MethodInfo EndMethod = Support.GetMethod(
			"End", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
		private static readonly PropertyInfo FinishedProperty = Support.GetProperty("Finished", BindingFlags.Public | BindingFlags.Static);
		private static readonly PropertyInfo FailureProperty = Support.GetProperty("Failure", BindingFlags.Public | BindingFlags.Static);
		private static readonly PropertyInfo RewardProperty = Support.GetProperty("GrantedReward", BindingFlags.Public | BindingFlags.Static);
		private static readonly PropertyInfo BeforeInventoryProperty = Support.GetProperty("BeforeInventory", BindingFlags.Public | BindingFlags.Static);
		private static readonly PropertyInfo AfterInventoryProperty = Support.GetProperty("AfterInventory", BindingFlags.Public | BindingFlags.Static);

		// A timed-out test may never reach its finally; the tear-down still runs.
		// End only restores once.
		[TearDown]
		public void TearDown()
		{
			EndMethod?.Invoke(null, null);
		}

		[UnityTest]
		[Timeout(120_000)]
		public IEnumerator RealMainMenuWheelTrace()
		{
			yield return Run(1234567, "Dessert:");
		}

		[UnityTest]
		[Timeout(120_000)]
		public IEnumerator RealMainMenuPartRewardTrace()
		{
			yield return Run(1, "Part:");
		}

		private static IEnumerator Run(int seed, string expectedRewardPrefix)
		{
			string profile = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "WheelTrace", "Profile-" + seed));
			string trace = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "WheelTrace", "current-" + seed + ".txt"));
			// Every run starts from a new save. A spin unlocks the part it lands on and
			// the next spin picks a part that is still locked, so a profile kept between
			// runs ran out of common parts and the seed-1 spin then paid their salvage
			// scrap instead. The folder stays after the run, for its Progress.dat.
			if (Directory.Exists(profile))
			{
				Directory.Delete(profile, true);
			}
			Directory.CreateDirectory(profile);
			Assert.That(BeginMethod, Is.Not.Null);
			Assert.That(EndMethod, Is.Not.Null);
			Assert.That(FinishedProperty, Is.Not.Null);
			Assert.That(FailureProperty, Is.Not.Null);
			Assert.That(RewardProperty, Is.Not.Null);
			Assert.That(BeforeInventoryProperty, Is.Not.Null);
			Assert.That(AfterInventoryProperty, Is.Not.Null);
			BeginMethod.Invoke(null, new object[] { profile, trace, seed });
			try
			{
				while (!(bool)FinishedProperty.GetValue(null))
				{
					yield return null;
				}
				Assert.That(FailureProperty.GetValue(null), Is.Null.Or.Empty, "Wheel trace failed: " + FailureProperty.GetValue(null));
				Assert.That(File.Exists(trace), Is.True, "No wheel trace was written.");
				// Scrap|desserts|parts before the payout: a new save has neither scrap nor desserts.
				Assert.That(BeforeInventoryProperty.GetValue(null), Does.StartWith("0|0|"), "The spin did not start from a new save.");
				object reward = RewardProperty.GetValue(null);
				Assert.That(reward, Is.Not.Null, "The real spin did not grant a reward.");
				Assert.That(reward, Does.StartWith(expectedRewardPrefix), "Unexpected reward " + reward);
				Assert.That(AfterInventoryProperty.GetValue(null), Is.Not.Null, "The payout did not record final inventory.");
				Assert.That(AfterInventoryProperty.GetValue(null), Is.Not.EqualTo(BeforeInventoryProperty.GetValue(null)), "The payout did not change the player inventory.");
			}
			finally
			{
				EndMethod.Invoke(null, null);
			}
		}
	}
}