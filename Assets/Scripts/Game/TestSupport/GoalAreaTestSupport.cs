#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.TestSupport
{
	// Test-only driver for the real goal path on level 1-1: boot the game, build
	// and run the shipped one-star contraption, then enter the goal with the real
	// pig part. This exercises GoalBox.OnGoalEnter, LevelManager's notifications,
	// DisableGoal, and the converted GoalVanishing/MapVanishing playback.
	public static class GoalAreaTestSupport
	{
		private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_runner = null;
			s_previousMute = false;
			s_previousSilentMode = false;
			s_previousProfile = null;
			s_previousSkipLogin = false;
			Finished = false;
			Failure = null;
			Report = null;
		}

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

		// LateUpdate is after GoalBox.Update, so the test reads the same frame's
		// final texture offset and flag alpha without depending on coroutine phase.
		[DefaultExecutionOrder(10000)]
		private sealed class GoalProbe : MonoBehaviour
		{
			public Material Material;
			public AnimationPlayback Playback;
			public int Samples;
			public float Alpha;
			public float Texture;
			public float FlagTime;

			public Sample Last => new Sample(Alpha, Texture, FlagTime);

			private void LateUpdate()
			{
				if (!Material)
				{
					return;
				}
				Samples++;
				Alpha = Material.color.a;
				Texture = Material.mainTextureOffset.y;
				FlagTime = Playback ? Playback["GoalVanishing"].Time : 0f;
			}

			public readonly struct Sample
			{
				public readonly float Alpha;
				public readonly float Texture;
				public readonly float FlagTime;

				public Sample(float alpha, float texture, float flagTime)
				{
					Alpha = alpha;
					Texture = texture;
					FlagTime = flagTime;
				}
			}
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
				TextAsset blueprint = manager.OneStarContraption;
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
				Require(goal.name.Contains("GoalArea_01"), "Level 1-1 goal is not GoalArea_01: " + goal.name);
				BasePart pig = manager.ContraptionRunning.FindPart(BasePart.PartType.Pig);
				Require(pig != null, "The running contraption has no pig.");

				GameObject flag = (GameObject)typeof(GoalBox).GetField("m_flagObject", PrivateInstance).GetValue(goal);
				GameObject map = (GameObject)typeof(GoalBox).GetField("m_goalAchievement", PrivateInstance).GetValue(goal);
				Require(flag != null, "GoalBox has no flag.");
				Require(map != null, "GoalArea_01 has no map.");
				AnimationPlayback flagPlayback = flag.GetComponent<AnimationPlayback>();
				AnimationPlayback mapPlayback = map.GetComponent<AnimationPlayback>();
				Require(flagPlayback != null, "The goal flag has no AnimationPlayback.");
				Require(mapPlayback != null, "The goal map has no AnimationPlayback.");
				Renderer flagRenderer = flag.GetComponent<Renderer>();
				Require(flagRenderer != null, "The goal flag has no renderer.");
				Material flagMaterial = flagRenderer.material;
				var probe = flag.AddComponent<GoalProbe>();
				probe.Material = flagMaterial;
				probe.Playback = flagPlayback;
				yield return WaitFor(() => probe.Samples > 0, "the goal probe's first LateUpdate", 5f);
				float alphaBefore = probe.Last.Alpha;
				Vector3 mapScaleBefore = map.transform.localScale;

				Collider goalCollider = goal.GetComponentsInChildren<Collider>(true).FirstOrDefault(collider => collider.isTrigger);
				Require(goalCollider != null, "GoalArea_01 has no trigger collider.");
				Rigidbody pigBody = pig.CachedRigidbody;
				Require(pigBody != null, "The pig has no rigidbody.");
				pigBody.isKinematic = true;
				bool collected = false;
				for (int i = 0; i < 120 && !collected; i++)
				{
					pigBody.position = goalCollider.bounds.center;
					Physics.SyncTransforms();
					yield return new WaitForFixedUpdate();
					collected = goal.Collected;
				}
				Require(collected, "The pig never triggered GoalArea_01.");
				int firstFrame = probe.Samples;
				yield return WaitFor(() => probe.Samples > firstFrame, "the first LateUpdate after the trigger", 5f);
				GoalProbe.Sample first = probe.Last;
				Require(Mathf.Approximately(first.Alpha, alphaBefore), "The flag alpha changed inside the trigger frame.");
				Require(first.FlagTime < 1e-4f, "The flag sampled synchronously on Play: " + first.FlagTime);

				int secondFrame = probe.Samples;
				yield return WaitFor(() => probe.Samples > secondFrame, "the next flag sample", 5f);
				GoalProbe.Sample second = probe.Last;
				Require(second.Alpha < first.Alpha, "The first flag sample did not become visible on the next animation phase.");
				Require(!Mathf.Approximately(second.Texture, first.Texture), "The texture did not scroll between both observed frames.");
				GoalProbe.Sample previous = second;
				for (int i = 0; i < 3; i++)
				{
					int frame = probe.Samples;
					yield return WaitFor(() => probe.Samples > frame, "flag sample " + i, 5f);
					GoalProbe.Sample current = probe.Last;
					Require(current.Alpha < previous.Alpha, "The flag alpha did not advance on frame " + i);
					Require(!Mathf.Approximately(current.Texture, previous.Texture), "The flag texture did not scroll on frame " + i);
					previous = current;
				}
				float alphaFrame = previous.Alpha;
				yield return WaitFor(() => mapPlayback["MapVanishing"].Time > 0.7f, "the map animation to shrink", 10f);
				Vector3 mapScaleAfter = map.transform.localScale;
				Require(mapScaleAfter.x < mapScaleBefore.x - 0.1f, "The map did not visibly shrink: " + mapScaleBefore + " -> " + mapScaleAfter);
				m_report.Append("goal triggered, flag alpha ").Append(alphaBefore).Append(" -> ").Append(alphaFrame).Append(", map scale ").Append(mapScaleBefore).Append(" -> ").Append(mapScaleAfter).Append('\n');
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
}
#endif
