using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

// Edit Mode tests that enter Play mode themselves. Strict replay aligns the
// native clock from the start of a Play session, so it cannot share a session
// with Play Mode tests that ran before it. See tools/physics-replay/README.md.
public sealed class PhysicsReplayTests
{
	private const string FailureKey = "RiseAndSwine.PhysicsReplay.Failure";
	private const string MuteKey = "RiseAndSwine.PhysicsReplay.WasMuted";
	private const string MissingBaselineKey = "RiseAndSwine.PhysicsReplay.MissingBaseline";
	private const string ControllerKey = "RiseAndSwine.PhysicsReplay.Controller";
	private const string RestartKey = "RiseAndSwine.PhysicsReplay.SimHostRestart";
	private const int DefaultSimPort = 47610;

	[UnityTest]
	[Timeout(1_800_000)]
	public IEnumerator Strict() => InOwnPlaySession(false);

	// Hours for all levels; run it on purpose (see tools/physics-replay/README.md).
	[UnityTest]
	[Explicit]
	[Timeout(43_200_000)]
	public IEnumerator Statistical() => InOwnPlaySession(true);

	// Serves SimHost controllers (tools/physics-replay/sim/rs_sim.py) until one
	// sends "shutdown": the host for guide authoring and sessions.
	[UnityTest]
	[Explicit]
	[Timeout(int.MaxValue)]
	public IEnumerator Host() => WithSimHost(null);

	// Pauses, breakpoints, screenshots and rewinds leave every frame's
	// trajectory hash as it was (rs_sim.py selftest).
	[UnityTest]
	[Timeout(1_800_000)]
	public IEnumerator SimHostInvariance() => WithSimHost("selftest --pause 2");

	// Every guide on its held-out seeds; each must reach its target as often
	// as its MIN_PASS asks.
	[UnityTest]
	[Explicit]
	[Timeout(43_200_000)]
	public IEnumerator Guides() => WithSimHost("guides --report Library/PhysicsReplay/guides.json");

	// The replay hooks are the only way the harness reaches into the game, and
	// all of them are null outside an attempt (strict replay, normal play and
	// the Editor): the stand-in clock then reads the real one. Strict replay's
	// hashes matching the baseline recorded before the hooks existed is the
	// other half of the proof: the moved fixture code runs as it did.
	[Test]
	public void ReplayHooksAreInert()
	{
		AssertHooksNull();
		var fixture = Type.GetType("ReplayFixture, Assembly-CSharp", throwOnError: true);
		var clock = fixture.GetProperty("RealTimeSinceStartup", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		double wall = Time.realtimeSinceStartupAsDouble;
		double read = (float)clock.GetValue(null);
		Assert.That(Math.Abs(read - wall), Is.LessThan(1.0),
			"ReplayFixture.RealTimeSinceStartup must be Time.realtimeSinceStartup while no attempt sets the clock.");
	}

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

	// The replay hooks are all null outside an attempt. Test asmdefs cannot
	// reference the predefined Assembly-CSharp, so this reads them by name.
	private static void AssertHooksNull()
	{
		var fixture = Type.GetType("ReplayFixture, Assembly-CSharp", throwOnError: true);
		const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
		Assert.That(fixture.GetProperty("ProfilePath", flags)?.GetValue(null), Is.Null);
		Assert.That(fixture.GetProperty("AttemptSeed", flags)?.GetValue(null), Is.Null);
		Assert.That(fixture.GetProperty("Scene", flags)?.GetValue(null), Is.Null);
		Assert.That(fixture.GetProperty("HudInput", flags)?.GetValue(null), Is.Null);
		Assert.That(fixture.GetProperty("ContraptionInput", flags)?.GetValue(null), Is.Null);
		Assert.That(fixture.GetProperty("RealTime", flags)?.GetValue(null), Is.Null);
	}

	// Runs the SimHost and, unless `controller` is null, the rs_sim.py command
	// that drives it. The host waits for the controller between frames, so
	// the controller runs as its own process; its output goes to a file
	// because the Play sessions reload the scripting domain. Each fresh
	// attempt needs a fresh game clock, so the host runs in one Play session
	// after another until it ends without asking for a restart.
	private static IEnumerator WithSimHost(string controller)
	{
		SessionState.EraseString(FailureKey);
		SessionState.SetString(ControllerKey, controller ?? string.Empty);
		SessionState.SetBool(MuteKey, EditorUtility.audioMasterMute);
		EditorUtility.audioMasterMute = true;
		string log = Path.GetFullPath("Library/PhysicsReplay/rs_sim.log");
		string status = log + ".status";
		Directory.CreateDirectory(Path.GetDirectoryName(log));
		File.Delete(status);
		string portText = Environment.GetEnvironmentVariable("RS_SIM_PORT");
		int port = portText != null ? int.Parse(portText) : DefaultSimPort;
		if (controller != null)
		{
			// The shell writes the exit code once the controller has finished.
			string python = Environment.GetEnvironmentVariable("RS_SIM_PYTHON") ?? "python3";
			string script = Path.GetFullPath("tools/physics-replay/sim/rs_sim.py");
			string command = $"'{python}' -I -B '{script}' --host 127.0.0.1:{port} {controller} --shutdown > '{log}' 2>&1; echo $? > '{status}'";
			Process.Start(new ProcessStartInfo("/bin/sh", $"-c \"{command}\"") { UseShellExecute = false, WorkingDirectory = Directory.GetCurrentDirectory() });
		}
		SessionState.SetBool(RestartKey, true);
		// This test runs many Play sessions. Unity's own bootstrap network
		// coroutines and the Editor's pipeline server log asserts and errors
		// while a domain reloads, and the test framework turns any of them into
		// a failure. The host reports its own failures through
		// PhysicsReplay.Failure and the controller's exit code, so log messages
		// are not a second check here.
		bool ignoreFailingMessages = LogAssert.ignoreFailingMessages;
		LogAssert.ignoreFailingMessages = true;
		try
		{
			while (SessionState.GetBool(RestartKey, false))
			{
				EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
				yield return new EnterPlayMode();

				// Locals do not survive the domain reloads.
				controller = SessionState.GetString(ControllerKey, string.Empty);
				log = Path.GetFullPath("Library/PhysicsReplay/rs_sim.log");
				status = log + ".status";
				portText = Environment.GetEnvironmentVariable("RS_SIM_PORT");
				port = portText != null ? int.Parse(portText) : DefaultSimPort;
				var replay = Type.GetType("PhysicsReplay, Assembly-CSharp", throwOnError: true);
				try
				{
					replay.GetMethod("BeginSimHost").Invoke(null, new object[] { port });
				}
				catch (System.Reflection.TargetInvocationException e)
				{
					System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
				}
				bool stopping = false;
				while (!(bool)replay.GetProperty("Finished").GetValue(null))
				{
					if (controller.Length != 0 && File.Exists(status) && !stopping)
					{
						// A controller that ended without "shutdown" must not leave the host waiting.
						replay.GetMethod("StopSimHost").Invoke(null, null);
						stopping = true;
					}
					yield return null;
				}
				string failure = (string)replay.GetProperty("Failure").GetValue(null) ?? string.Empty;
				SessionState.SetString(FailureKey, SessionState.GetString(FailureKey, string.Empty) + failure);
				SessionState.SetBool(RestartKey, failure.Length == 0 && (bool)replay.GetProperty("SimHostRestart").GetValue(null));
				yield return new ExitPlayMode();
			}

			// The host must leave no hook set for normal play.
			AssertHooksNull();

			controller = SessionState.GetString(ControllerKey, string.Empty);
			log = Path.GetFullPath("Library/PhysicsReplay/rs_sim.log");
			status = log + ".status";
			string allFailures = SessionState.GetString(FailureKey, string.Empty);
			SessionState.EraseString(FailureKey);
			SessionState.EraseString(ControllerKey);
			SessionState.EraseBool(RestartKey);
			EditorUtility.audioMasterMute = SessionState.GetBool(MuteKey, false);
			if (controller.Length == 0)
			{
				if (allFailures.Length != 0)
				{
					Assert.Fail(allFailures);
				}
				yield break;
			}
			var deadline = DateTime.UtcNow.AddSeconds(60);
			while (!File.Exists(status) && DateTime.UtcNow < deadline)
			{
				yield return null;
			}
			string exit = File.Exists(status) ? File.ReadAllText(status).Trim() : "(still running)";
			string output = File.Exists(log) ? File.ReadAllText(log) : string.Empty;
			UnityEngine.Debug.Log($"rs_sim.py {controller} (exit {exit}):\n{output}");
			if (allFailures.Length != 0)
			{
				Assert.Fail(allFailures + "\n" + output);
			}
			if (exit != "0")
			{
				Assert.Fail($"rs_sim.py {controller} exited with {exit}:\n{output}");
			}
		}
		finally
		{
			LogAssert.ignoreFailingMessages = ignoreFailingMessages;
		}
	}
}
