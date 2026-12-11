using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Tests.PlayModeSmoke;
using UnityEngine;
using UnityEngine.TestTools;

// The test assembly cannot reference the predefined Assembly-CSharp, so the
// real-flow driver lives in the editor-only PlayModeSmokeTestSupport class and
// this test starts it and polls its result.
[PrebuildSetup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
[PostBuildCleanup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
public sealed class PlayModeSmokeTests
{
	private const string SupportTypeName = "RiseAndSwine.TestSupport.PlayModeSmokeTestSupport, Assembly-CSharp";
	private static readonly Type SupportType = Type.GetType(SupportTypeName, throwOnError: true);

	[UnityTest]
	[Timeout(120_000)]
	public IEnumerator MainMenuToLevelCompleteAndSave()
	{
		yield return Run(nameof(MainMenuToLevelCompleteAndSave), profile => Invoke("Begin", profile, false), true);
	}

	[UnityTest]
	[Timeout(120_000)]
	public IEnumerator WorkshopConvertsToAlien()
	{
		yield return Run(nameof(WorkshopConvertsToAlien), profile => Invoke("Begin", profile, true), false);
	}

	// An episode's opening cutscene loads that episode's bundle, not the one
	// of the level played last (the level and episode definitions note).
	[UnityTest]
	[Timeout(120_000)]
	public IEnumerator EpisodeCutsceneLoadsItsEpisodesBundle()
	{
		yield return Run(nameof(EpisodeCutsceneLoadsItsEpisodesBundle), profile => Invoke("BeginEpisodeCutscene", profile), false);
	}

	// The buttons that code gives their actions in the episode, race and
	// sandbox selections call what the MethodCaller.SetMethod calls they
	// replaced would have called.
	[UnityTest]
	[Timeout(120_000)]
	public IEnumerator SelectionButtonsMatchTheirOldSetMethodCalls()
	{
		// The run checks the logged errors itself: the legacy sandbox level
		// selection throws exceptions of its own that it lets through.
		bool previousIgnore = LogAssert.ignoreFailingMessages;
		LogAssert.ignoreFailingMessages = true;
		try
		{
			yield return Run(nameof(SelectionButtonsMatchTheirOldSetMethodCalls), profile => Invoke("BeginSelections", profile), false);
		}
		finally
		{
			LogAssert.ignoreFailingMessages = previousIgnore;
		}
	}

	// The cake race menu's leaderboard button, whose action the menu takes
	// away during the tutorial, matches the MethodCaller.Reset it replaced,
	// in the tutorial and after it.
	[UnityTest]
	[Timeout(120_000)]
	public IEnumerator CakeRaceMenuButtonMatchesItsOldMethodCaller()
	{
		yield return Run(nameof(CakeRaceMenuButtonMatchesItsOldMethodCaller), profile => Invoke("BeginCakeRace", profile), false);
	}

	// Leaving the Workshop with a crafting reward up gives back the reward's
	// mask layer, and the next level-up neither reaches the dead menu nor
	// stops before the handlers after it (owner-scoped event subscriptions
	// note).
	[UnityTest]
	[Timeout(120_000)]
	public IEnumerator WorkshopLeftWithItsRewardUpLetsGoOfTheMaskAndTheLevelUp()
	{
		yield return Run(nameof(WorkshopLeftWithItsRewardUpLetsGoOfTheMaskAndTheLevelUp), profile => Invoke("BeginWorkshopReward", profile), false);
	}
	// Every run records its game state transitions; the one that plays a
	// level (checkSave) is scripted to the end, so its sequence is pinned too.
	private static IEnumerator Run(string test, Action<string> begin, bool checkSave)

	{
		string profile = Path.GetFullPath(Path.Combine(
			Application.dataPath, "..", "Library", "PlayModeSmoke", Guid.NewGuid().ToString("N")));
		Directory.CreateDirectory(profile);
		GameStateTransitionLog.Begin();
		begin(profile);
		try
		{
			while (!(bool)Property("Finished"))
			{
				yield return null;
			}

			string failure = (string)Property("Failure");
			Assert.That(failure, Is.Null.Or.Empty, "The PlayMode smoke run failed: " + failure);
			string transitions = GameStateTransitionLog.Finish(nameof(PlayModeSmokeTests) + "." + test, checkSave);
			Assert.That(transitions, Is.Null, transitions);
			Assert.That(Property("AutomationSessionOk"), Is.True,
				"PlayModeSmoke must run in an Automation mod session with zero loaded mods.");
			Assert.That(Property("VanillaInstallIdUnchanged"), Is.True,
				"PlayModeSmoke must not write Editor PlayerPrefs hatch_install_id.");
			Assert.That(Property("NoLoaderPathsAtMainMenu"), Is.True,
				"Reaching MainMenu without active.json must not create mod loader folders or crash markers.");
			if (!checkSave) yield break;
			Assert.That(Property("SavedLevel"), Is.EqualTo("Level_21"), "The smoke run completed a different level.");
			Assert.That(Property("SavedCompleted"), Is.True,
				"Progress.dat did not record Level_21 as completed after the results screen.");
			Assert.That(Property("SavedStars"), Is.EqualTo(3),
				"Progress.dat did not record the expected three stars for Level_21 after the results screen.");
		}
		finally
		{
			GameStateTransitionLog.Stop();
			Invoke("End");
			if (Directory.Exists(profile))
			{
				Directory.Delete(profile, true);
			}
		}
	}

	private static object Property(string name)
	{
		PropertyInfo property = SupportType.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
		Assert.That(property, Is.Not.Null, "Missing PlayModeSmokeTestSupport." + name);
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
		Assert.That(method, Is.Not.Null, "Missing PlayModeSmokeTestSupport." + methodName);
		method.Invoke(null, arguments);
	}
}
