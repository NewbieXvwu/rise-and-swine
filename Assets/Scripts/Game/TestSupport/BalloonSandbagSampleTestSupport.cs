#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using RiseAndSwine.Audio;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Replay;
using RiseAndSwine.Saves;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// The balloon and sandbag sample of the resource IDs note (I2-5a): a
	/// contraption with Balloons2, Balloons3 and Sandbag3 started on level 1-1.
	/// Those parts rewrite their own identity in Initialize (Balloons2 becomes
	/// Balloon, Sandbag3 becomes Sandbag) and copy themselves after the rewrite,
	/// and the contraption then matches the rewritten identity: only Balloon
	/// parts get the balance joint configured, and ActivateOnePartOfType picks
	/// the farthest Balloon, or the farthest attached Sandbag. The sample
	/// records each running part's ID, every balance joint, the parts that
	/// ActivateOnePartOfType selects one after another, and the one-shot
	/// counts the gadget buttons read (after the start, after the last balloon
	/// popped and after the last sandbag dropped), before any physics step.
	/// The test assembly cannot reference Assembly-CSharp, so it starts
	/// this runner through reflection and polls Finished/Failure.
	/// </summary>
	public static class BalloonSandbagSampleTestSupport
	{
		private const float LoadTimeoutSeconds = 60f;
		private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
		private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

		// The test runs as an Automation session (PlayModeSmokeAutomationSetup),
		// whose install ID is in memory only; a fixed one keeps the run the same
		// as the next, as in AutoBuildSampleTestSupport.
		private const string TestInstallId = "a0b1c2d3e4f5a6b7c8d9e0f1a2b3c4d5";

		// Contraption.GameplayRandom offsets each balloon by a draw, and the
		// selection compares distances, so the seed is fixed.
		private const int AttemptSeed = 20181205;

		// More activations than there are balloons or sandbags: the last ones
		// select nothing.
		private const int MaxActivations = 10;

		private static readonly PropertyInfo s_enableAutoSave = typeof(GameProgress).GetProperty("EnableAutoSave", PrivateStatic);
		private static readonly FieldInfo s_progressData = typeof(GameProgress).GetField("m_data", PrivateStatic);
		private static readonly FieldInfo s_currentPlayer = typeof(GameProgress).GetField("m_currentPlayer", PrivateStatic);

		// ActivateOnePartOfType and the one-shot counts live in the
		// ContraptionPower that Contraption.m_power holds; the method takes the
		// contraption after the part and reads its parts and pig itself. The
		// part argument is the enum before I2-5b and a ResourceId after it;
		// PartArgument passes either.
		private static readonly FieldInfo s_power = typeof(Contraption).GetField("m_power", PrivateInstance);
		private static readonly MethodInfo s_activateOnePartOfType = typeof(ContraptionPower).GetMethod("ActivateOnePartOfType", PrivateInstance);

		// What the gadget buttons read: the one-shot counts by direction that
		// balloons and sandbags add in Initialize and remove when they pop or
		// drop, keyed like the part argument above.
		private static readonly MethodInfo s_hasOneShotParts = typeof(Contraption).GetMethod("HasOneShotParts", BindingFlags.Instance | BindingFlags.Public);
		private static readonly MethodInfo s_hasActiveParts = typeof(Contraption).GetMethod("HasActiveParts", BindingFlags.Instance | BindingFlags.Public);
		private static readonly FieldInfo s_oneShotPartAmount = typeof(ContraptionPower).GetField("m_oneShotPartAmount", PrivateInstance);
		private static readonly FieldInfo s_balancerJoint = typeof(BalloonBalancer).GetField("m_joint", PrivateInstance);
		private static readonly FieldInfo s_balancerCount = typeof(BalloonBalancer).GetField("m_balloonCount", PrivateInstance);

		// The blueprint, x and y on the grid: a frame, the pig and two more
		// frames in a row; Balloons2 on the first frame, a Balloon on the pig,
		// Balloons3 on the second frame; Sandbag3 under the first frame and
		// Sandbag2 under the third; and a Sandbag with nothing above it, the
		// farthest sandbag but never attached.
		private static readonly (ResourceId Part, int X, int Y)[] s_blueprint =
		{
			(PartIds.WoodenFrame, 0, 0),
			(PartIds.Pig, 1, 0),
			(PartIds.WoodenFrame, 2, 0),
			(PartIds.WoodenFrame, 3, 0),
			(PartIds.Balloons2, 0, 1),
			(PartIds.Balloon, 1, 1),
			(PartIds.Balloons3, 2, 1),
			(PartIds.Sandbag3, 0, -1),
			(PartIds.Sandbag2, 3, -1),
			(PartIds.Sandbag, 7, -3),
		};

		// Without a domain reload, put back what the type initializer set. The
		// blueprint above reads PartIds, so the reset is registered once this
		// type is initialized instead of initializing it when Play mode starts.
		static BalloonSandbagSampleTestSupport()
		{
			StaticState.ResetOnPlay(() =>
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
				s_previousAttemptSeed = null;
				s_previousRandom = default;
				s_onSceneLoaded = null;
				Finished = false;
				Failure = null;
				Sample = null;
			});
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
		private static int? s_previousAttemptSeed;
		private static UnityEngine.Random.State s_previousRandom;
		private static UnityEngine.Events.UnityAction<Scene, LoadSceneMode> s_onSceneLoaded;

		public static bool Finished { get; private set; }

		public static string Failure { get; private set; }

		/// <summary>The blueprint, the running parts, the balance joints and the selections.</summary>
		public static string Sample { get; private set; }

		// End restores everything Begin changed, also when Begin throws half way;
		// the test calls it from its finally and its tear-down, so it runs once.
		public static void Begin(string profileDirectory)
		{
			Require(s_enableAutoSave != null && s_progressData != null && s_currentPlayer != null,
				"GameProgress.EnableAutoSave, m_data or m_currentPlayer was not found; the sample restores them");
			Require(s_power != null && s_activateOnePartOfType != null
				&& s_activateOnePartOfType.GetParameters().Skip(1).Select(parameter => parameter.ParameterType).SequenceEqual(new[] { typeof(Contraption) }),
				"Contraption.m_power or ContraptionPower.ActivateOnePartOfType(part, contraption) was not found; update their lookups in BalloonSandbagSampleTestSupport");
			Require(s_balancerJoint != null && s_balancerCount != null,
				"BalloonBalancer.m_joint or m_balloonCount was not found; the sample reads them");
			Require(s_hasOneShotParts != null && s_hasActiveParts != null && s_oneShotPartAmount != null,
				"Contraption.HasOneShotParts, HasActiveParts or ContraptionPower.m_oneShotPartAmount was not found; update their lookups in BalloonSandbagSampleTestSupport");
			End();
			Finished = false;
			Failure = null;
			Sample = null;
			s_active = true;
			try
			{
				s_previousRandom = UnityEngine.Random.state;
				s_previousAttemptSeed = ReplayFixture.AttemptSeed;
				s_previousAutoSave = (bool)s_enableAutoSave.GetValue(null);
				s_previousProgress = s_progressData.GetValue(null);
				s_previousPlayer = (string)s_currentPlayer.GetValue(null);
				s_previousMute = EditorUtility.audioMasterMute;
				s_previousSilentMode = AudioOutput.SilentMode;
				s_previousSkipLogin = HatchManager.SkipOnlineLoginForTests;
				s_previousProfile = WPFPrefs.TestProfilePath;

				EditorUtility.audioMasterMute = true;
				AudioOutput.SilentMode = Environment.GetEnvironmentVariable("RS_REAL_AUDIO") != "1";
				HatchManager.SkipOnlineLoginForTests = true;
				InstallId.SetAutomationOverride(TestInstallId);
				TestProfile.Use(profileDirectory);
				var host = new GameObject("Balloon and sandbag sample");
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
			// As AutoBuildSampleTestSupport.End: the running game must neither save
			// into the deleted test profile nor load the everyday one.
			TestProfile.Leave(s_previousProfile);
			if (s_previousProgress != null)
			{
				s_progressData.SetValue(null, s_previousProgress);
				s_currentPlayer.SetValue(null, s_previousPlayer);
				s_enableAutoSave.SetValue(null, s_previousAutoSave);
			}
			s_previousProgress = null;
			InstallId.SetAutomationOverride(null);
			HatchManager.SkipOnlineLoginForTests = s_previousSkipLogin;
			AudioOutput.SilentMode = s_previousSilentMode;
			EditorUtility.audioMasterMute = s_previousMute;
			ReplayFixture.AttemptSeed = s_previousAttemptSeed;
			UnityEngine.Random.state = s_previousRandom;
		}

		// The integer contraption data stores for a part of the table.
		private static int LegacyInteger(ResourceId id)
		{
			foreach (LegacyPartIds.Row row in LegacyPartIds.InLegacyOrder)
			{
				if (row.Id == id)
				{
					return row.Integer;
				}
			}
			throw new InvalidOperationException(id + " is not in LegacyPartIds");
		}

		// What Contraption's ActivatePartType does for a balloon or a sandbag.
		private static void ActivateOnePartOfType(Contraption running, ResourceId id)
		{
			s_activateOnePartOfType.Invoke(s_power.GetValue(running), new object[] { PartArgument(id), running });
		}

		private static object PartArgument(ResourceId id)
		{
			return PartArgument(s_activateOnePartOfType.GetParameters()[0].ParameterType, id);
		}

		private static object PartArgument(Type parameter, ResourceId id)
		{
			if (parameter == typeof(ResourceId))
			{
				return id;
			}
			Require(parameter.IsEnum, "A part argument of Contraption is a " + parameter.Name + "; update PartArgument in BalloonSandbagSampleTestSupport");
			return Enum.ToObject(parameter, LegacyInteger(id));
		}

		// One line per part: its one-shot count for each direction, then the
		// directions HasOneShotParts and HasActiveParts answer true for.
		private static void AppendOneShotParts(StringBuilder sample, Contraption running, string stage)
		{
			sample.Append("# one-shot parts ").Append(stage).Append(": part, count by direction, HasOneShotParts, HasActiveParts\n");
			var amounts = (IDictionary)s_oneShotPartAmount.GetValue(s_power.GetValue(running));
			Type keyType = s_oneShotPartAmount.FieldType.GetGenericArguments()[0];
			Type partParameter = s_hasOneShotParts.GetParameters()[0].ParameterType;
			var directions = (BasePart.Direction[])Enum.GetValues(typeof(BasePart.Direction));
			foreach (ResourceId part in new[] { PartIds.Balloon, PartIds.Sandbag })
			{
				object key = PartArgument(keyType, part);
				var counts = amounts.Contains(key) ? (int[])amounts[key] : null;
				object argument = PartArgument(partParameter, part);
				sample.Append(part)
					.Append(' ').Append(counts == null ? "none" : string.Join(",", counts.Select(count => count.ToString(CultureInfo.InvariantCulture))))
					.Append(' ').Append(Directions(directions.Where(direction => (bool)s_hasOneShotParts.Invoke(running, new[] { argument, direction }))))
					.Append(' ').Append(Directions(directions.Where(direction => (bool)s_hasActiveParts.Invoke(running, new[] { argument, direction }))))
					.Append('\n');
			}
		}

		private static string Directions(IEnumerable<BasePart.Direction> directions)
		{
			string list = string.Join(",", directions);
			return list.Length == 0 ? "none" : list;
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
				// The end of the script ends the transitions this test is
				// compared on, whatever the frames until the test reads them do.
				GameStateRecorder.Close();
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
				// The previous test's scene is gone: from here the transitions are this test's.
				GameStateRecorder.Open();

				Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel("Episode1LevelSelection", 0);
				yield return WaitFor(() => { LevelPreviewWait.End(); return WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building; }, "the build screen of level 1-1", LoadTimeoutSeconds);
				LevelManager manager = WPFMonoBehaviour.levelManager;
				manager.ConstructionUI.ClearContraption();

				// Level 1-1 offers only frames and the pig, and BuildContraption skips
				// the parts a level does not offer; each part is placed directly from
				// its prefab with LevelManager.BuildPart.
				var blueprint = new ContraptionDataset();
				var sample = new StringBuilder();
				sample.Append("# blueprint: part x,y\n");
				foreach ((ResourceId part, int x, int y) in s_blueprint)
				{
					blueprint.AddPart(x, y, LegacyInteger(part), 0, BasePart.GridRotation.Deg_0, false);
					sample.Append(part).Append(' ').Append(Coordinates(x, y)).Append('\n');
				}
				for (int index = 0; index < s_blueprint.Length; index++)
				{
					GameObject prefab = WPFMonoBehaviour.gameData.GetPart(s_blueprint[index].Part);
					Require(prefab != null, "GameData has no prefab for " + s_blueprint[index].Part);
					manager.BuildPart(blueprint.ContraptionDatasetList[index], prefab.GetComponent<BasePart>());
				}
				Require(manager.ContraptionProto.Parts.Count == s_blueprint.Length,
					$"Built {manager.ContraptionProto.Parts.Count} of the blueprint's {s_blueprint.Length} parts.");

				// Everything below runs in this frame, with no physics step between
				// the start and the last selection.
				ReplayFixture.AttemptSeed = AttemptSeed;
				manager.SetGameState(LevelManager.GameState.Running);
				Require(manager.gameState == LevelManager.GameState.Running, "Level 1-1 did not start running: " + manager.gameState);
				Contraption running = manager.ContraptionRunning;
				List<BasePart> started = new List<BasePart>(running.Parts);

				sample.Append("# running parts: index ID component x,y\n");
				for (int index = 0; index < started.Count; index++)
				{
					BasePart part = started[index];
					sample.Append(index.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(part.Id)
						.Append(' ').Append(part.GetType().Name)
						.Append(' ').Append(Coordinates(part.m_coordX, part.m_coordY)).Append('\n');
				}

				BalloonBalancer[] balancers = running.GetComponentsInChildren<BalloonBalancer>();
				int joints = balancers.Count(balancer => (ConfigurableJoint)s_balancerJoint.GetValue(balancer));
				sample.Append("# balance joints: ").Append(joints.ToString(CultureInfo.InvariantCulture)).Append("; part index, balloons, spring\n");
				foreach (BalloonBalancer balancer in balancers.OrderBy(balancer => started.IndexOf(balancer.GetComponent<BasePart>())))
				{
					var joint = (ConfigurableJoint)s_balancerJoint.GetValue(balancer);
					sample.Append(started.IndexOf(balancer.GetComponent<BasePart>()).ToString(CultureInfo.InvariantCulture))
						.Append(' ').Append(((int)s_balancerCount.GetValue(balancer)).ToString(CultureInfo.InvariantCulture))
						.Append(' ').Append(joint ? joint.angularXLimitSpring.spring.ToString("R", CultureInfo.InvariantCulture) : "no joint")
						.Append('\n');
				}

				AppendOneShotParts(sample, running, "after the start");
				sample.Append("# ActivateOnePartOfType(balloon), repeated: the popped part's index\n");
				for (int activation = 0; activation < MaxActivations; activation++)
				{
					var before = new List<BasePart>(running.Parts);
					ActivateOnePartOfType(running, PartIds.Balloon);
					BasePart[] popped = before.Where(part => !running.Parts.Contains(part)).ToArray();
					Require(popped.Length <= 1, $"One activation removed {popped.Length} parts.");
					if (popped.Length == 0)
					{
						sample.Append("none\n");
						break;
					}
					sample.Append(started.IndexOf(popped[0]).ToString(CultureInfo.InvariantCulture)).Append('\n');
				}

				AppendOneShotParts(sample, running, "after the last balloon popped");
				sample.Append("# ActivateOnePartOfType(sandbag), repeated: the dropped part's index\n");
				for (int activation = 0; activation < MaxActivations; activation++)
				{
					Sandbag[] attached = running.Parts.OfType<Sandbag>().Where(sandbag => sandbag.IsAttached()).ToArray();
					ActivateOnePartOfType(running, PartIds.Sandbag);
					Sandbag[] dropped = attached.Where(sandbag => !sandbag.IsAttached()).ToArray();
					Require(dropped.Length <= 1, $"One activation dropped {dropped.Length} sandbags.");
					if (dropped.Length == 0)
					{
						sample.Append("none\n");
						break;
					}
					sample.Append(started.IndexOf(dropped[0]).ToString(CultureInfo.InvariantCulture)).Append('\n');
				}
				AppendOneShotParts(sample, running, "after the last sandbag dropped");
				Sample = sample.ToString();
			}

			private static string Coordinates(int x, int y)
			{
				return x.ToString(CultureInfo.InvariantCulture) + "," + y.ToString(CultureInfo.InvariantCulture);
			}

			private static IEnumerator WaitFor(Func<bool> condition, string stage, float timeout)
			{
				var limit = new TestTimeout(timeout);
				while (!condition())
				{
					if (limit.Expired())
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
