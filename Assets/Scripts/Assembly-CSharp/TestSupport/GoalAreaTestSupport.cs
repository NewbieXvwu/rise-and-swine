#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// Test-only driver for the real goal path on level 1-1: boot the game, build
// and run the shipped one-star contraption, then enter the goal with the real
// pig part. This exercises GoalBox.OnGoalEnter, LevelManager's notifications,
// DisableGoal, and the converted GoalVanishing/MapVanishing playback.
public static class GoalAreaTestSupport
{
	private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

	private static Runner s_runner;
	private static bool s_previousMute;
	private static bool s_previousSilentMode;
	private static string s_previousProfile;
	private static bool s_previousSkipLogin;

	public static bool Finished { get; private set; }

	public static string Failure { get; private set; }

	public static string Report { get; private set; }

	public static void Begin(string profileDirectory)
	{
		Finished = false;
		Failure = null;
		Report = null;
		s_previousMute = EditorUtility.audioMasterMute;
		EditorUtility.audioMasterMute = true;
		s_previousSilentMode = AudioOutput.SilentMode;
		AudioOutput.SilentMode = true;
		s_previousSkipLogin = HatchManager.SkipOnlineLoginForTests;
		HatchManager.SkipOnlineLoginForTests = true;
		s_previousProfile = WPFPrefs.TestProfilePath;
		TestProfile.Use(profileDirectory);
		if (s_runner != null)
		{
			UnityEngine.Object.Destroy(s_runner.gameObject);
		}
		var host = new GameObject("Goal area test");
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
		GameTime.Pause(false);
		WPFPrefs.TestProfilePath = s_previousProfile;
		HatchManager.SkipOnlineLoginForTests = s_previousSkipLogin;
		AudioOutput.SilentMode = s_previousSilentMode;
		EditorUtility.audioMasterMute = s_previousMute;
	}

	private sealed class Runner : MonoBehaviour
	{
		private readonly StringBuilder m_report = new StringBuilder();

		private void Start()
		{
			StartCoroutine(Run(Drive()));
		}

		private static IEnumerator Run(IEnumerator drive)
		{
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

		private IEnumerator Drive()
		{
			bool menuLoaded = false;
			UnityEngine.Events.UnityAction<Scene, LoadSceneMode> onLoaded = (scene, mode) => menuLoaded |= scene.name == "MainMenu";
			SceneManager.sceneLoaded += onLoaded;
			SceneManager.LoadScene("SplashScreen", LoadSceneMode.Single);
			yield return WaitFor(() => menuLoaded && UnityEngine.Object.FindAnyObjectByType<MainMenu>() != null && LootCrateRewards.Initialized, "the main menu", 60f);
			SceneManager.sceneLoaded -= onLoaded;
			Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel("Episode1LevelSelection", 0);
			yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, "the build screen", 60f);
			LevelManager manager = WPFMonoBehaviour.levelManager;
			TextAsset blueprint = manager.m_oneStarContraption;
			Require(blueprint != null, "Level 1-1 has no shipped contraption.");
			manager.ConstructionUI.ClearContraption();
			manager.CurrentGameMode.BuildContraption(WPFPrefs.LoadContraptionDataset(blueprint));
			yield return null;
			Button play = null;
			foreach (Button button in UnityEngine.Object.FindObjectsByType<Button>())
			{
				if (button.isActiveAndEnabled && button.EventToSend.HasEvent() && button.EventToSend.EventType == EventProperty.EventType.UI && button.EventToSend.UIEventType == UIEvent.Type.Play)
				{
					play = button;
				}
			}
			Require(play != null, "Could not find the build screen's play button.");
			play.Activate();
			yield return WaitFor(() => manager.gameState == LevelManager.GameState.Running, "the level to start running", 30f);

			GoalBox goal = UnityEngine.Object.FindAnyObjectByType<GoalBox>();
			Require(goal != null, "Level 1-1 has no GoalBox.");
			BasePart pig = manager.ContraptionRunning.FindPart(BasePart.PartType.Pig);
			Require(pig != null, "The running contraption has no pig.");

			GameObject flag = (GameObject)typeof(GoalBox).GetField("m_flagObject", PrivateInstance).GetValue(goal);
			GameObject map = (GameObject)typeof(GoalBox).GetField("m_goalAchievement", PrivateInstance).GetValue(goal);
			Require(flag != null, "GoalBox has no flag.");
			AnimationPlayback flagPlayback = flag.GetComponent<AnimationPlayback>();
			AnimationPlayback mapPlayback = map ? map.GetComponent<AnimationPlayback>() : null;
			Require(flagPlayback != null, "The goal flag has no AnimationPlayback.");
			Renderer flagRenderer = flag.GetComponent<Renderer>();
			Require(flagRenderer != null, "The goal flag has no renderer.");
			float alphaBefore = flagRenderer.material.color.a;

			MethodInfo enter = typeof(GoalBox).GetMethod("OnGoalEnter", PrivateInstance);
			Require(enter != null, "GoalBox.OnGoalEnter");
			enter.Invoke(goal, new object[] { pig });
			Require(goal.Collected, "GoalBox did not set collected.");
			Require(goal.Disabled, "GoalBox did not disable the goal.");
			Require(manager.HasCompleted, "LevelManager did not mark the level completed.");
			Require(flagPlayback.IsPlayingClip("GoalVanishing"), "The flag did not start GoalVanishing.");
			if (mapPlayback)
			{
				Require(mapPlayback.IsPlayingClip("MapVanishing"), "The map did not start MapVanishing.");
			}

			yield return WaitFor(() => flagPlayback["GoalVanishing"].Time > 0.25f, "the flag animation to advance", 10f);
			if (mapPlayback)
			{
				yield return WaitFor(() => mapPlayback["MapVanishing"].Time > 0.25f, "the map animation to advance", 10f);
			}
			float alphaAfter = flagRenderer.material.color.a;
			Require(alphaAfter < alphaBefore - 0.05f, "The flag material did not fade; before=" + alphaBefore + " after=" + alphaAfter);
			m_report.Append("goal collected, flag alpha ").Append(alphaBefore).Append(" -> ").Append(alphaAfter).Append('\n');
			Report = m_report.ToString();
		}

		private static IEnumerator WaitFor(Func<bool> condition, string what, float timeout)
		{
			float deadline = Time.realtimeSinceStartup + timeout;
			while (!condition())
			{
				if (Time.realtimeSinceStartup > deadline)
				{
					throw new TimeoutException("Timed out waiting for " + what + ".");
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
#endif
