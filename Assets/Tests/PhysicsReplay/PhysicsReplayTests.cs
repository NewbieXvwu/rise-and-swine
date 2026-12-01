using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.TestTools;

// Edit Mode tests that enter Play mode themselves. Strict replay aligns the
// native clock from the start of a Play session, so it cannot share a session
// with Play Mode tests that ran before it. See tools/physics-replay/README.md.
public sealed class PhysicsReplayTests
{
	private const string FailureKey = "RiseAndSwine.PhysicsReplay.Failure";
	private const string MuteKey = "RiseAndSwine.PhysicsReplay.WasMuted";
	private const string MissingBaselineKey = "RiseAndSwine.PhysicsReplay.MissingBaseline";

	[UnityTest]
	[Timeout(1_800_000)]
	public IEnumerator Strict() => InOwnPlaySession(false);

	// Hours for all levels; run it on purpose (see tools/physics-replay/README.md).
	[UnityTest]
	[Explicit]
	[Timeout(43_200_000)]
	public IEnumerator Statistical() => InOwnPlaySession(true);

	// Entering and leaving Play mode reload the scripting domain. The test
	// runner then resumes this iterator at its last yield with its locals
	// lost, so state crosses the reloads in SessionState.
	private static IEnumerator InOwnPlaySession(bool statistical)
	{
		SessionState.EraseString(FailureKey);
		SessionState.EraseString(MissingBaselineKey);
		// Thousands of attempts would otherwise play their sounds on the
		// machine's speakers. PhysicsReplay.Begin also switches AudioOutput to
		// its silent clock; this master mute is belt-and-braces.
		SessionState.SetBool(MuteKey, EditorUtility.audioMasterMute);
		EditorUtility.audioMasterMute = true;
		// Play mode starts from the open scenes; an empty one boots nothing.
		EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
		yield return new EnterPlayMode();

		// Test asmdefs cannot reference the predefined Assembly-CSharp.
		var replay = Type.GetType("PhysicsReplay, Assembly-CSharp", throwOnError: true);
		replay.GetMethod("Begin").Invoke(null, new object[] { statistical });
		while (!(bool)replay.GetProperty("Finished").GetValue(null))
		{
			yield return null;
		}
		SessionState.SetString(FailureKey, (string)replay.GetProperty("Failure").GetValue(null) ?? string.Empty);
		SessionState.SetString(MissingBaselineKey,
			(string)replay.GetProperty("MissingBaseline").GetValue(null) ?? string.Empty);
		yield return new ExitPlayMode();

		string failure = SessionState.GetString(FailureKey, string.Empty);
		string missingBaseline = SessionState.GetString(MissingBaselineKey, string.Empty);
		SessionState.EraseString(FailureKey);
		SessionState.EraseString(MissingBaselineKey);
		EditorUtility.audioMasterMute = SessionState.GetBool(MuteKey, false);
		if (failure.Length != 0)
		{
			Assert.Fail(failure);
		}
		if (missingBaseline.Length != 0)
		{
			Assert.Inconclusive(missingBaseline);
		}
	}
}
