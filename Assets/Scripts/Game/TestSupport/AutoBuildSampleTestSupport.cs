#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// The auto-build sample of the resource IDs note (I2-1b): the pig mechanic
	/// building level 1-1's blueprint in the real game, and the contraption's
	/// part list afterwards: the build order, as Contraption keeps it (a part
	/// placed into a frame's cell moves that frame after it). The strict
	/// physics replay builds blueprints with GameMode.BuildContraption in file
	/// order; only the mechanic goes through LevelManager.SetAutoBuildOrder,
	/// which moves the first pig to the end. The test assembly cannot reference
	/// Assembly-CSharp, so it starts this runner through reflection and polls
	/// Finished/Failure.
	/// </summary>
	public static class AutoBuildSampleTestSupport
	{
		private const float LoadTimeoutSeconds = 60f;

		private static Runner s_runner;
		private static bool s_previousMute;
		private static bool s_previousSilentMode;
		private static string s_previousProfile;
		private static bool s_previousSkipLogin;

		public static bool Finished { get; private set; }

		public static string Failure { get; private set; }

		/// <summary>The blueprint, then one line per part of the contraption: type, x, y.</summary>
		public static string Sample { get; private set; }

		public static void Begin(string profileDirectory)
		{
			Finished = false;
			Failure = null;
			Sample = null;
			s_previousMute = EditorUtility.audioMasterMute;
			EditorUtility.audioMasterMute = true;
			s_previousSilentMode = AudioOutput.SilentMode;
			AudioOutput.SilentMode = Environment.GetEnvironmentVariable("RS_REAL_AUDIO") != "1";
			s_previousSkipLogin = HatchManager.SkipOnlineLoginForTests;
			HatchManager.SkipOnlineLoginForTests = true;
			s_previousProfile = WPFPrefs.TestProfilePath;
			TestProfile.Use(profileDirectory);
			if (s_runner != null)
			{
				UnityEngine.Object.Destroy(s_runner.gameObject);
			}
			var host = new GameObject("Auto-build sample");
			UnityEngine.Object.DontDestroyOnLoad(host);
			s_runner = host.AddComponent<Runner>();
		}

		public static void End()
		{
			if (s_runner != null)
			{
				UnityEngine.Object.Destroy(s_runner.gameObject);
				s_runner = null;
			}
			var autoSave = typeof(GameProgress).GetProperty("EnableAutoSave", BindingFlags.Static | BindingFlags.NonPublic);
			if (autoSave != null)
			{
				autoSave.SetValue(null, false);
			}
			WPFPrefs.TestProfilePath = s_previousProfile;
			HatchManager.SkipOnlineLoginForTests = s_previousSkipLogin;
			AudioOutput.SilentMode = s_previousSilentMode;
			EditorUtility.audioMasterMute = s_previousMute;
		}

		private sealed class Runner : MonoBehaviour
		{
			private void Start()
			{
				StartCoroutine(Run(Drive()));
			}

			private static IEnumerator Run(IEnumerator drive)
			{
				// Step nested iterators here, as PlayModeSmokeTestSupport does, so an
				// exception is reported without yielding inside a try/catch.
				var stack = new Stack<IEnumerator>();
				stack.Push(drive);
				while (stack.Count > 0)
				{
					object current;
					try
					{
						if (!stack.Peek().MoveNext())
						{
							stack.Pop();
							continue;
						}
						current = stack.Peek().Current;
					}
					catch (Exception exception)
					{
						Failure = exception is TimeoutException ? exception.Message : exception.GetType().Name + ": " + exception.Message + "\n" + exception.StackTrace;
						Finished = true;
						yield break;
					}
					if (current is IEnumerator nested)
					{
						stack.Push(nested);
						continue;
					}
					yield return current;
				}
				Finished = true;
			}

			private static IEnumerator Drive()
			{
				// A previous test may have left MainMenu loaded; wait for a new one.
				bool menuLoaded = false;
				UnityEngine.Events.UnityAction<Scene, LoadSceneMode> onLoaded = (scene, loadMode) => menuLoaded |= scene.name == "MainMenu";
				SceneManager.sceneLoaded += onLoaded;
				SceneManager.LoadScene("SplashScreen", LoadSceneMode.Single);
				yield return WaitFor(() => menuLoaded && UnityEngine.Object.FindAnyObjectByType<MainMenu>() != null, "the main menu", LoadTimeoutSeconds);
				SceneManager.sceneLoaded -= onLoaded;

				Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel("Episode1LevelSelection", 0);
				yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, "the build screen of level 1-1", LoadTimeoutSeconds);
				LevelManager manager = WPFMonoBehaviour.levelManager;
				Require(manager.m_oneStarContraption != null, "Level 1-1 has no blueprint for the pig mechanic.");
				Require(manager.ContraptionProto.Parts.Count == 0, "Level 1-1 started with parts on the grid.");

				// What the mechanic button does (BaseGameMode: AutoBuilding builds
				// the one-star blueprint), then the mechanic's own animation.
				manager.SetGameState(LevelManager.GameState.AutoBuilding);
				yield return WaitFor(() => manager.gameState == LevelManager.GameState.Building, "the pig mechanic to finish", LoadTimeoutSeconds);

				var sample = new StringBuilder();
				sample.Append(manager.m_oneStarContraption.name).Append('\n');
				foreach (BasePart part in manager.ContraptionProto.Parts)
				{
					sample.Append(part.m_partType)
						.Append(' ').Append(part.m_coordX.ToString(CultureInfo.InvariantCulture))
						.Append(',').Append(part.m_coordY.ToString(CultureInfo.InvariantCulture))
						.Append('\n');
				}
				Sample = sample.ToString();
			}

			private static IEnumerator WaitFor(Func<bool> condition, string stage, float timeout)
			{
				double deadline = Time.realtimeSinceStartupAsDouble + timeout;
				while (!condition())
				{
					if (Time.realtimeSinceStartupAsDouble >= deadline)
					{
						throw new TimeoutException($"Timed out after {timeout:0}s waiting for {stage}.");
					}
					yield return null;
				}
			}

			private static void Require(bool condition, string message)
			{
				if (!condition)
				{
					throw new InvalidOperationException(message);
				}
			}
		}
	}
}
#endif
