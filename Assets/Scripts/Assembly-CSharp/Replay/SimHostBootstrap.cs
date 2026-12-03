#if UNITY_STANDALONE || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEngine;

// Starts the SimHost inside a standalone player when the player is launched
// with -rs-sim-port. The Editor starts the same host from PhysicsReplay; the
// player needs no Editor and no menu.
public static class SimHostBootstrap
{
	// The player must use the same silent audio clock as the Editor replay:
	// sleeping birds add up the noise of sounds that are playing.
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void SilenceAudio()
	{
		if (Application.isEditor || Argument("-rs-sim-port", 0) == 0)
		{
			return;
		}
		if (Environment.GetEnvironmentVariable("RS_REAL_AUDIO") != "1")
		{
			AudioOutput.SilentMode = true;
		}
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Start()
	{
		if (Application.isEditor)
		{
			return;
		}
		int port = Argument("-rs-sim-port", 0);
		if (port == 0)
		{
			return;
		}
		string root = Argument("-rs-sim-root", Path.Combine(Application.persistentDataPath, "rs-simhost"));
		string state = Argument("-rs-sim-state", Path.Combine(root, "state.txt"));
		Directory.CreateDirectory(root);
		var host = new GameObject("SimHost bootstrap");
		UnityEngine.Object.DontDestroyOnLoad(host);
		host.AddComponent<ReplayInputPump>();
		host.AddComponent<Runner>().StartHost(port, root, state);
	}

	private static string Argument(string name, string fallback)
	{
		string[] arguments = Environment.GetCommandLineArgs();
		for (int i = 0; i < arguments.Length - 1; i++)
		{
			if (arguments[i] == name)
			{
				return arguments[i + 1];
			}
		}
		return fallback;
	}

	private static int Argument(string name, int fallback)
	{
		return int.TryParse(Argument(name, string.Empty), out int value) ? value : fallback;
	}

	private sealed class Runner : MonoBehaviour
	{
		public void StartHost(int port, string root, string state) => StartCoroutine(Run(port, root, state));

		private IEnumerator Run(int port, string root, string state)
		{
			while (!SingletonSpawner.SpawnDone)
			{
				yield return null;
			}
			ReplayFixture.ProfilePath = Path.Combine(root, "fixture");
			Directory.CreateDirectory(ReplayFixture.ProfilePath);
			Application.runInBackground = true;
			string reason = "error";
			try
			{
				yield return SimHost.Run(port, null);
				reason = SimHost.RestartRequested ? "restart" : "shutdown";
			}
			finally
			{
				File.WriteAllText(state, reason);
				Application.Quit(0);
			}
		}
	}
}
// The player has no Editor test runner to call GuiManager.Update in a known
// phase, and the GUI object can be inactive until the level is built. This
// pump runs the fixture's input hook before IngameCamera.Update; ApplyGadgets
// ignores a second call in the same frame, so the Editor's GuiManager path and
// this one cannot apply an action twice.
[DefaultExecutionOrder(-10000)]
public sealed class ReplayInputPump : MonoBehaviour
{
	private void Update()
	{
		if (ReplayFixture.HudInput != null)
		{
			ReplayFixture.HudInput();
		}
	}
}
#endif
