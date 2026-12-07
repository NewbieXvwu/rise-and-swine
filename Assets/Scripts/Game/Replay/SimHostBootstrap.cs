#if UNITY_STANDALONE || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEngine.SceneManagement;
using RiseAndSwine.Saves;
using UnityEngine;
using RiseAndSwine.Audio;
using RiseAndSwine.Menus;

namespace RiseAndSwine.Replay
{
	/// <summary>
	/// Starts the SimHost inside a standalone player when the player is launched
	/// with -rs-sim-port. The Editor starts the same host from PhysicsReplay; the
	/// player needs no Editor and no menu.
	/// </summary>
	public static class SimHostBootstrap
	{
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void PrepareHost()
		{
			if (Application.isEditor || Argument("-rs-sim-port", 0) == 0)
			{
				return;
			}
			// The host always uses the same silent audio clock as the Editor
			// acceptance path; real playback changes bird wake-ups.
			AudioOutput.SilentMode = true;
			// The player never goes online, not even before or after SimHost.Run
			// (ReplayFixture.Offline); SimHost.Run sets it again for the Editor.
			ReplayFixture.Offline = true;
			// From the first frame: the project does not run in the background,
			// and a restarted player's new window on the supervisor's display can
			// start without the focus. The player loop then stops before the
			// bootstrap unloads the splash scene, and the player never listens
			// (CI smoke 47374103567, slot 2).
			Application.runInBackground = true;
			// A fresh attempt launches at a fixed tick of the game clock. The
			// startup frames before the host runs must not move it: a slow start
			// (four players starting at once on four cores) passed that tick.
			Time.timeScale = 0;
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
			// A release player drops Debug.Log (DesktopGraphicsPipeline, also at
			// BeforeSceneLoad); a SimHost's log is the sandbox's only diagnosis,
			// and the smoke reads the host's start-up lines from it.
			Debug.unityLogger.filterLogType = LogType.Log;
			string root = Argument("-rs-sim-root", Path.Combine(WPFPrefs.PersistentDataPath, "rs-simhost"));
			string state = Argument("-rs-sim-state", Path.Combine(root, "state.txt"));
			Directory.CreateDirectory(root);
			// The splash scene's objects have woken, but none has started: stop the
			// splash before it spawns the session and loads MainMenu. The host
			// starts the session itself, as the Editor replay does.
			GameObject spawner = null;
			foreach (var splash in UnityEngine.Object.FindObjectsByType<SplashPlayer>())
			{
				splash.enabled = false;
				spawner = spawner ? spawner : splash.SingletonSpawnerPrefab;
			}
			var host = new GameObject("SimHost bootstrap");
			UnityEngine.Object.DontDestroyOnLoad(host);
			host.AddComponent<ReplayInputPump>();
			host.AddComponent<Runner>().StartHost(port, root, state, spawner);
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
			public void StartHost(int port, string root, string state, GameObject spawner) =>
				StartCoroutine(Run(port, root, state, spawner));

			private IEnumerator Run(int port, string root, string state, GameObject spawner)
			{
				// Only the staging scene stays loaded; attempts load beside it. It
				// is named SplashScreen, as in the Editor replay: Bundle starts
				// checking the startup bundles only in a scene of that name. The
				// shipped splash scene goes first, so the name is free.
				var boot = SceneManager.CreateScene("SimHost boot");
				SceneManager.SetActiveScene(boot);
				yield return UnloadAllBut(boot);
				var staging = SceneManager.CreateScene("SplashScreen");
				SceneManager.SetActiveScene(staging);
				yield return UnloadAllBut(staging);
				ReplayFixture.ProfilePath = Path.Combine(root, "fixture");
				Directory.CreateDirectory(ReplayFixture.ProfilePath);
				Application.runInBackground = true;
				string reason = null;
				try
				{
					// Stepped as the Editor's PhysicsReplay host steps it (SimHost.Flatten).
					var host = SimHost.Flatten(SimHost.Run(port, () => SimHost.StartGameSession(spawner)), e =>
					{
						Debug.LogException(e);
						reason = "error";
					});
					while (host.MoveNext())
					{
						yield return host.Current;
					}
					reason ??= SimHost.RestartRequested ? "restart" : "shutdown";
				}
				finally
				{
					File.WriteAllText(state, reason ?? "error");
					Application.Quit(0);
				}
			}

			private static IEnumerator UnloadAllBut(Scene kept)
			{
				for (int index = SceneManager.sceneCount - 1; index >= 0; index--)
				{
					var scene = SceneManager.GetSceneAt(index);
					if (scene != kept && scene.isLoaded)
					{
						SceneManager.UnloadSceneAsync(scene);
					}
				}
				while (SceneManager.sceneCount > 1)
				{
					yield return null;
				}
			}
		}
	}
	/// <summary>
	/// The player has no Editor test runner to call GuiManager.Update in a known
	/// phase, and the GUI object can be inactive until the level is built. This
	/// pump runs the fixture's input hook before IngameCamera.Update; ApplyGadgets
	/// ignores a second call in the same frame, so the Editor's GuiManager path and
	/// this one cannot apply an action twice.
	/// </summary>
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
}
#endif
