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
		private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

		// The install ID a fresh Editor would otherwise get in its real
		// PlayerPrefs: HatchManager.InitPlayer writes one when there is none,
		// also with the online login skipped.
		private const string TestInstallId = "a0b1c2d3e4f5a6b7c8d9e0f1a2b3c4d5";

		private static readonly PropertyInfo s_enableAutoSave = typeof(GameProgress).GetProperty("EnableAutoSave", PrivateStatic);
		private static readonly FieldInfo s_progressData = typeof(GameProgress).GetField("m_data", PrivateStatic);
		private static readonly FieldInfo s_currentPlayer = typeof(GameProgress).GetField("m_currentPlayer", PrivateStatic);

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_runner = null;
			s_active = false;
			s_previousMute = false;
			s_previousSilentMode = false;
			s_previousProfile = null;
			s_previousSkipLogin = false;
			s_previousAutoSave = false;
			s_previousProgress = null;
			s_previousPlayer = null;
			s_previousRandom = default;
			s_seededInstallId = false;
			s_onSceneLoaded = null;
			Finished = false;
			Failure = null;
			Sample = null;
		}

		private static Runner s_runner;
		private static bool s_active;
		private static bool s_previousMute;
		private static bool s_previousSilentMode;
		private static string s_previousProfile;
		private static bool s_previousSkipLogin;
		private static bool s_previousAutoSave;
		private static object s_previousProgress;
		private static string s_previousPlayer;
		private static UnityEngine.Random.State s_previousRandom;
		private static bool s_seededInstallId;
		private static UnityEngine.Events.UnityAction<Scene, LoadSceneMode> s_onSceneLoaded;

		public static bool Finished { get; private set; }

		public static string Failure { get; private set; }

		/// <summary>The blueprint, then one line per part of the contraption: type, x, y.</summary>
		public static string Sample { get; private set; }

		// End restores everything Begin changed, also when Begin throws half way;
		// the test calls it from its finally and its tear-down, so it runs once.
		public static void Begin(string profileDirectory)
		{
			Require(s_enableAutoSave != null && s_progressData != null && s_currentPlayer != null,
				"GameProgress.EnableAutoSave, m_data or m_currentPlayer was not found; the sample restores them");
			End();
			Finished = false;
			Failure = null;
			Sample = null;
			s_active = true;
			try
			{
				s_previousRandom = UnityEngine.Random.state;
				s_previousAutoSave = (bool)s_enableAutoSave.GetValue(null);
				s_previousProgress = s_progressData.GetValue(null);
				s_previousPlayer = (string)s_currentPlayer.GetValue(null);
				s_previousMute = EditorUtility.audioMasterMute;
				s_previousSilentMode = AudioOutput.SilentMode;
				s_previousSkipLogin = HatchManager.SkipOnlineLoginForTests;
				s_previousProfile = WPFPrefs.TestProfilePath;
				s_seededInstallId = !PlayerPrefs.HasKey(HatchManager.InstallIdKey);

				EditorUtility.audioMasterMute = true;
				AudioOutput.SilentMode = Environment.GetEnvironmentVariable("RS_REAL_AUDIO") != "1";
				HatchManager.SkipOnlineLoginForTests = true;
				if (s_seededInstallId)
				{
					PlayerPrefs.SetString(HatchManager.InstallIdKey, TestInstallId);
				}
				TestProfile.Use(profileDirectory);
				var host = new GameObject("Auto-build sample");
				UnityEngine.Object.DontDestroyOnLoad(host);
				s_runner = host.AddComponent<Runner>();
			}
			catch
			{
				End();
				throw;
			}
		}

		public static void End()
		{
			if (!s_active)
			{
				return;
			}
			s_active = false;
			if (s_onSceneLoaded != null)
			{
				SceneManager.sceneLoaded -= s_onSceneLoaded;
				s_onSceneLoaded = null;
			}
			if (s_runner != null)
			{
				UnityEngine.Object.Destroy(s_runner.gameObject);
				s_runner = null;
			}
			// The game keeps running after the test; it must not save into the
			// deleted test profile, nor load the everyday one. A profile that was
			// bound before goes back, with its autosave setting. Before the first
			// boot there was none, and the test profile stays bound with autosave
			// off until the next test binds its own (TestProfile.Use): clearing it
			// would leave the running game without progress.
			s_enableAutoSave.SetValue(null, false);
			if (s_previousProgress != null)
			{
				s_progressData.SetValue(null, s_previousProgress);
				s_currentPlayer.SetValue(null, s_previousPlayer);
				s_enableAutoSave.SetValue(null, s_previousAutoSave);
			}
			s_previousProgress = null;
			WPFPrefs.TestProfilePath = s_previousProfile;
			if (s_seededInstallId)
			{
				PlayerPrefs.DeleteKey(HatchManager.InstallIdKey);
				PlayerPrefs.Save();
				s_seededInstallId = false;
			}
			HatchManager.SkipOnlineLoginForTests = s_previousSkipLogin;
			AudioOutput.SilentMode = s_previousSilentMode;
			EditorUtility.audioMasterMute = s_previousMute;
			UnityEngine.Random.state = s_previousRandom;
		}

		private static void Require(bool condition, string message)
		{
			if (!condition)
			{
				throw new InvalidOperationException(message);
			}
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
				// End unsubscribes it if the wait throws.
				bool menuLoaded = false;
				s_onSceneLoaded = (scene, loadMode) => menuLoaded |= scene.name == "MainMenu";
				SceneManager.sceneLoaded += s_onSceneLoaded;
				SceneManager.LoadScene("SplashScreen", LoadSceneMode.Single);
				yield return WaitFor(() => menuLoaded && UnityEngine.Object.FindAnyObjectByType<MainMenu>() != null, "the main menu", LoadTimeoutSeconds);
				SceneManager.sceneLoaded -= s_onSceneLoaded;
				s_onSceneLoaded = null;

				Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel("Episode1LevelSelection", 0);
				yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, "the build screen of level 1-1", LoadTimeoutSeconds);
				LevelManager manager = WPFMonoBehaviour.levelManager;
				Require(manager.OneStarContraption != null, "Level 1-1 has no blueprint for the pig mechanic.");
				Require(manager.ContraptionProto.Parts.Count == 0, "Level 1-1 started with parts on the grid.");

				// What the mechanic button does (BaseGameMode: AutoBuilding builds
				// the one-star blueprint), then the mechanic's own animation.
				manager.SetGameState(LevelManager.GameState.AutoBuilding);
				yield return WaitFor(() => manager.gameState == LevelManager.GameState.Building, "the pig mechanic to finish", LoadTimeoutSeconds);

				var sample = new StringBuilder();
				sample.Append(manager.OneStarContraption.name).Append('\n');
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

		}
	}
}
#endif
