#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml.Serialization;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Replay;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// The level sample of the resource IDs note (I2-5f): what the levels, the
	/// game modes and the menu contraptions do with parts. In the main menu,
	/// every menu contraption built from the same seed (the skins it draws)
	/// and what its remove timer lets go. On level 1-1, the part counts the
	/// level and its game mode give every part, and on a started contraption
	/// with the pig, an egg and a pumpkin: the parts in the goal, the required
	/// objects and the camera target as parts reach the goal (with the egg,
	/// the pumpkin, both or neither required), which parts count as
	/// transported, what a goal trigger counts for every extra target part,
	/// and what a transport and a don't-use-part challenge answer for every
	/// part. In the sandbox S-F, the part counts with sandbox parts unlocked,
	/// and a contraption saved by switching slots and built again from its
	/// save. In the cake race R-1 with a king's favourite, the race's part
	/// counts with the time bomb and the favourite added or found, the hearts
	/// placed parts get and whether the started contraption holds the
	/// favourite. The part-typed members take or hold the part enum before
	/// I2-5f and a ResourceId after it, so they are used through reflection,
	/// with either. The test assembly cannot reference Assembly-CSharp, so it
	/// starts this runner through reflection and polls Finished/Failure.
	/// </summary>
	public static class LevelPartSampleTestSupport
	{
		private const float LoadTimeoutSeconds = 90f;
		private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
		private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

		// As BalloonSandbagSampleTestSupport.
		private const string TestInstallId = "a0b1c2d3e4f5a6b7c8d9e0f1a2b3c4d5";

		// Contraption.GameplayRandom and the global Random, seeded before each
		// contraption is built or started.
		private const int AttemptSeed = 20181205;
		private const int GlobalSeed = 1205;

		private const string SandboxLevel = "S-F";
		private const string RaceLevel = "R-1";
		private const int SandboxRockets = 3;
		private const int LevelSprings = 2;

		// As CutoverScreenSmokeTestSupport's opponent.
		private const int OpponentLevel = 42;

		private static readonly PropertyInfo s_enableAutoSave = typeof(GameProgress).GetProperty("EnableAutoSave", PrivateStatic);
		private static readonly FieldInfo s_progressData = typeof(GameProgress).GetField("m_data", PrivateStatic);
		private static readonly FieldInfo s_currentPlayer = typeof(GameProgress).GetField("m_currentPlayer", PrivateStatic);
		private static readonly MethodInfo s_saveNamespaces = typeof(WPFPrefs).GetMethod("SaveNamespaces", PrivateStatic);
		private static readonly FieldInfo s_cameraTarget = typeof(Contraption).GetField("m_cameraTarget", AnyInstance);
		private static readonly FieldInfo s_partTypeCounts = typeof(LevelManager).GetField("m_partTypeCounts", AnyInstance);
		private static readonly FieldInfo s_raceParts = typeof(CakeRaceMode).GetField("parts", AnyInstance);
		private static readonly MethodInfo s_hasKingsFavoritePart = typeof(CakeRaceMode).GetMethod("HasKingsFavoritePart", AnyInstance);
		private static readonly FieldInfo s_cakeRaceInfo = typeof(CakeRaceMode).GetField("cakeRaceInfo", PrivateStatic);
		private static readonly FieldInfo s_raceTrackIndex = typeof(CakeRaceMode).GetField("currentRaceTrackIndex", PrivateStatic);
		private static readonly MethodInfo s_setFavorite = typeof(CakeRaceKingsFavorite).GetProperty(nameof(CakeRaceKingsFavorite.CurrentFavorite))?.GetSetMethod(true);
		private static readonly MethodInfo s_triggerEnter = typeof(Goal).GetMethod("OnTriggerEnter", AnyInstance);
		private static readonly MethodInfo s_dontUseStart = typeof(DontUsePartChallenge).GetMethod("Start", AnyInstance);
		private static readonly MethodInfo s_menuControllerUpdate = typeof(MenuContraptionController).GetMethod("Update", AnyInstance);

		// The fields that hold a part as its old integer until I2-7.
		private static readonly FieldInfo s_partCountPart = typeof(LevelManager.PartCount).GetField(nameof(LevelManager.PartCount.PartType));
		private static readonly FieldInfo s_extraTargetPart = typeof(Goal).GetField(nameof(Goal.m_extraTargetPart));
		private static readonly FieldInfo s_partToTransport = typeof(TransportChallenge).GetField(nameof(TransportChallenge.partToTransport));
		private static readonly FieldInfo s_forbiddenPart = typeof(DontUsePartChallenge).GetField(nameof(DontUsePartChallenge.m_partType));

		// The part enum (LegacyPartType), found without naming it. Before I2-5f these members take it.
		private static readonly Type s_partEnum = typeof(LegacyPartIds.Row).GetProperty(nameof(LegacyPartIds.Row.LegacyType))?.PropertyType is { IsEnum: true } partEnum
			? partEnum
			: throw new InvalidOperationException("LegacyPartIds.Row.LegacyType is missing or not the part enum; update LevelPartSampleTestSupport");

		private static readonly MethodInfo s_getPartTypeCount = PartMethod(part => typeof(LevelManager).GetMethod(nameof(LevelManager.GetPartTypeCount), new[] { part }));
		private static readonly MethodInfo s_getPartCount = PartMethod(part => typeof(GameMode).GetMethod(nameof(GameMode.GetPartCount), new[] { part }));
		private static readonly MethodInfo s_notifyGoalReachedByPart = PartMethod(part => typeof(LevelManager).GetMethod(nameof(LevelManager.NotifyGoalReachedByPart), new[] { part }));
		private static readonly MethodInfo s_isPartTransported = PartMethod(part => typeof(LevelManager).GetMethod(nameof(LevelManager.IsPartTransported), new[] { part }));
		private static readonly MethodInfo s_addSandboxParts = PartMethod(part => typeof(GameProgress).GetMethod(nameof(GameProgress.AddSandboxParts), new[] { part, typeof(int), typeof(bool) }));
		private static readonly MethodInfo s_addLevelSandboxParts = PartMethod(part => typeof(GameProgress).GetMethod(nameof(GameProgress.AddSandboxParts), new[] { typeof(string), part, typeof(int), typeof(bool) }));

		// On level 1-1: the pig, an egg and a pumpkin in a row of frames, wheels
		// under the first and last frame and a balloon over the last. Each
		// enclosed part comes before its frame, as in the shipped blueprints.
		private static readonly (ResourceId Part, int X, int Y)[] s_goalBlueprint =
		{
			(PartIds.Pig, 0, 0),
			(PartIds.WoodenFrame, 0, 0),
			(PartIds.Egg, 1, 0),
			(PartIds.WoodenFrame, 1, 0),
			(PartIds.Pumpkin, 2, 0),
			(PartIds.WoodenFrame, 2, 0),
			(PartIds.WoodenFrame, 3, 0),
			(PartIds.Balloon, 3, 1),
			(PartIds.CartWheel, 0, -1),
			(PartIds.CartWheel, 3, -1),
		};

		// In the sandbox: frames with the pig, a rocket the player unlocked, a
		// spring of the level, an egg and a part S-F does not offer (the time
		// bomb), so building the saved contraption again skips it.
		private static readonly (ResourceId Part, int X, int Y)[] s_slotBlueprint =
		{
			(PartIds.Pig, 0, 0),
			(PartIds.WoodenFrame, 0, 0),
			(PartIds.WoodenFrame, 1, 0),
			(PartIds.Rocket, 2, 0),
			(PartIds.Spring, 1, 1),
			(PartIds.Egg, 0, 1),
			(PartIds.TimeBomb, 1, -1),
		};

		// The parts the goal is reached by, in turn, from an empty goal.
		private static readonly ResourceId[][] s_goalSequences =
		{
			new[] { PartIds.Pig, PartIds.Egg, PartIds.Pumpkin, PartIds.Pig },
			new[] { PartIds.Egg, PartIds.Pumpkin, PartIds.Pig },
			new[] { PartIds.Pumpkin, PartIds.Pig, PartIds.Egg },
			new[] { PartIds.WoodenFrame, ResourceId.None, PartIds.Balloon, PartIds.Pig },
		};

		// Without a domain reload, put back what the type initializer set. The
		// blueprints above read PartIds, so the reset is registered once this
		// type is initialized instead of initializing it when Play mode starts.
		static LevelPartSampleTestSupport()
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
				s_previousGameModeIndex = 0;
				s_previousOpponentReplay = null;
				s_previousCakeRaceInfo = null;
				s_previousRaceTrackIndex = null;
				s_previousFavorite = null;
				s_favoriteHost = null;
				s_onSceneLoaded = null;
				s_disabledMenu = null;
				Finished = false;
				Failure = null;
				Sample = null;
			});
		}

		private static Runner s_runner;
		private static bool s_active;

		// The main menu's contraption manager while the menu contraption sample
		// has it disabled; End enables it again if the sample stopped early.
		private static MenuContraptionManager s_disabledMenu;
		private static bool s_previousMute;
		private static bool s_previousSilentMode;
		private static string s_previousProfile;
		private static bool s_previousSkipLogin;
		private static bool s_previousAutoSave;
		private static object s_previousProgress;
		private static string s_previousPlayer;
		private static int? s_previousAttemptSeed;
		private static UnityEngine.Random.State s_previousRandom;
		private static int s_previousGameModeIndex;
		private static CakeRaceReplay s_previousOpponentReplay;
		private static object s_previousCakeRaceInfo;
		private static object s_previousRaceTrackIndex;
		private static BasePart s_previousFavorite;
		private static GameObject s_favoriteHost;
		private static UnityEngine.Events.UnityAction<Scene, LoadSceneMode> s_onSceneLoaded;

		public static bool Finished { get; private set; }

		public static string Failure { get; private set; }

		public static string Sample { get; private set; }

		// None first, then the table's 48 parts in their old integer order.
		private static IEnumerable<ResourceId> Parts()
		{
			yield return ResourceId.None;
			foreach (LegacyPartIds.Row row in LegacyPartIds.InLegacyOrder)
			{
				yield return row.Id;
			}
		}

		// End restores everything Begin changed, also when Begin throws half way;
		// the test calls it from its finally and its tear-down, so it runs once.
		public static void Begin(string profileDirectory)
		{
			Require(s_enableAutoSave != null && s_progressData != null && s_currentPlayer != null && s_saveNamespaces != null,
				"GameProgress.EnableAutoSave, m_data, m_currentPlayer or WPFPrefs.SaveNamespaces was not found");
			Require(new[] { s_getPartTypeCount, s_getPartCount, s_notifyGoalReachedByPart, s_isPartTransported, RecordingGoal.CheckIfReached, s_addSandboxParts, s_addLevelSandboxParts }.All(method => method != null),
				"A part method the sample calls was not found with the part enum or a ResourceId; update LevelPartSampleTestSupport");
			Require(new object[] { s_cameraTarget, s_partTypeCounts, s_raceParts, s_hasKingsFavoritePart, s_cakeRaceInfo, s_raceTrackIndex, s_setFavorite, s_triggerEnter, s_dontUseStart, s_menuControllerUpdate }.All(member => member != null),
				"A private member the sample reads was not found; update LevelPartSampleTestSupport");
			Require(new[] { s_partCountPart, s_extraTargetPart, s_partToTransport, s_forbiddenPart }.All(field => field != null),
				"A part field the sample sets was not found; update LevelPartSampleTestSupport");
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
				s_previousGameModeIndex = LevelManager.GameModeIndex;
				s_previousOpponentReplay = CakeRaceMode.OpponentReplay;
				s_previousCakeRaceInfo = s_cakeRaceInfo.GetValue(null);
				s_previousRaceTrackIndex = s_raceTrackIndex.GetValue(null);

				EditorUtility.audioMasterMute = true;
				AudioOutput.SilentMode = Environment.GetEnvironmentVariable("RS_REAL_AUDIO") != "1";
				HatchManager.SkipOnlineLoginForTests = true;
				InstallId.SetAutomationOverride(TestInstallId);
				TestProfile.Use(profileDirectory);
				var host = new GameObject("Level part sample");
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
			// A sample that failed or was stopped while it recorded the menu
			// contraptions leaves the menu's manager disabled.
			if (s_disabledMenu != null)
			{
				s_disabledMenu.enabled = true;
			}
			s_disabledMenu = null;
			// The king's favourite: the one this sample created goes, a favourite
			// that was there before gets its part back.
			if (s_favoriteHost != null)
			{
				UnityEngine.Object.Destroy(s_favoriteHost);
			}
			else if (Singleton<CakeRaceKingsFavorite>.IsInstantiated())
			{
				s_setFavorite.Invoke(Singleton<CakeRaceKingsFavorite>.Instance, new object[] { s_previousFavorite });
			}
			s_favoriteHost = null;
			s_previousFavorite = null;
			LevelManager.GameModeIndex = s_previousGameModeIndex;
			CakeRaceMode.OpponentReplay = s_previousOpponentReplay;
			s_cakeRaceInfo.SetValue(null, s_previousCakeRaceInfo);
			if (s_previousRaceTrackIndex != null)
			{
				s_raceTrackIndex.SetValue(null, s_previousRaceTrackIndex);
			}
			s_previousOpponentReplay = null;
			s_previousCakeRaceInfo = null;
			s_previousRaceTrackIndex = null;
			// As AutoBuildSampleTestSupport.End: the running game must neither save
			// into the deleted test profile nor load the everyday one.
			s_enableAutoSave.SetValue(null, false);
			if (s_previousProgress != null)
			{
				s_progressData.SetValue(null, s_previousProgress);
				s_currentPlayer.SetValue(null, s_previousPlayer);
				s_enableAutoSave.SetValue(null, s_previousAutoSave);
			}
			s_previousProgress = null;
			WPFPrefs.TestProfilePath = s_previousProfile;
			InstallId.SetAutomationOverride(null);
			HatchManager.SkipOnlineLoginForTests = s_previousSkipLogin;
			AudioOutput.SilentMode = s_previousSilentMode;
			EditorUtility.audioMasterMute = s_previousMute;
			ReplayFixture.AttemptSeed = s_previousAttemptSeed;
			UnityEngine.Random.state = s_previousRandom;
		}

		// The integer contraption data stores for a part of the table; None is 0.
		private static int LegacyInteger(ResourceId id)
		{
			if (id == ResourceId.None)
			{
				return 0;
			}
			foreach (LegacyPartIds.Row row in LegacyPartIds.InLegacyOrder)
			{
				if (row.Id == id)
				{
					return row.Integer;
				}
			}
			throw new InvalidOperationException(id + " is not in LegacyPartIds");
		}

		// A part value the game holds, the enum or a ResourceId, as an ID.
		private static ResourceId ToId(object value)
		{
			if (value is ResourceId id)
			{
				return id;
			}
			Require(value != null && value.GetType().IsEnum, "A part value is a " + (value == null ? "null" : value.GetType().Name) + "; update LevelPartSampleTestSupport");
			return LegacyPartIds.ToId(Convert.ToInt32(value, CultureInfo.InvariantCulture));
		}

		private static object PartArgument(Type parameter, ResourceId id)
		{
			if (parameter == typeof(ResourceId))
			{
				return id;
			}
			Require(parameter.IsEnum, "A part argument is a " + parameter.Name + "; update LevelPartSampleTestSupport");
			return Enum.ToObject(parameter, LegacyInteger(id));
		}

		// Stores the part integer in a field that holds the enum or a ResourceId.
		private static void SetPart(FieldInfo field, object target, int integer)
		{
			if (field.FieldType == typeof(ResourceId))
			{
				field.SetValue(target, LegacyPartIds.ToId(integer));
				return;
			}
			Require(field.FieldType.IsEnum, field.DeclaringType.Name + "." + field.Name + " is a " + field.FieldType.Name + "; update LevelPartSampleTestSupport");
			field.SetValue(target, Enum.ToObject(field.FieldType, integer));
		}

		private static string Name(ResourceId id)
		{
			return id == ResourceId.None ? "none" : id.ToString();
		}

		private static string Names(IEnumerable values)
		{
			return List(values.Cast<object>().Select(value => Name(ToId(value))));
		}

		private static MethodInfo PartMethod(Func<Type, MethodInfo> find)
		{
			return find(s_partEnum) ?? find(typeof(ResourceId));
		}

		private static object CallPart(object target, MethodInfo method, int partIndex, ResourceId part, params object[] rest)
		{
			var arguments = new List<object>(rest);
			arguments.Insert(partIndex, PartArgument(method.GetParameters()[partIndex].ParameterType, part));
			return method.Invoke(target, arguments.ToArray());
		}

		private static object CallPart(object target, MethodInfo method, ResourceId part, params object[] rest)
		{
			return CallPart(target, method, 0, part, rest);
		}

		// What a call returned, or the type of the exception it threw.
		private static string Outcome(Func<object> call)
		{
			try
			{
				object result = call();
				return result is bool answer ? (answer ? "T" : "F") : Convert.ToString(result, CultureInfo.InvariantCulture);
			}
			catch (Exception exception)
			{
				Exception thrown = exception is TargetInvocationException invocation && invocation.InnerException != null ? invocation.InnerException : exception;
				return "threw " + thrown.GetType().Name;
			}
		}

		private static string Index(List<BasePart> parts, object part)
		{
			if (part is BasePart basePart && basePart)
			{
				int index = parts.IndexOf(basePart);
				return index >= 0 ? index.ToString(CultureInfo.InvariantCulture) : "other";
			}
			return "none";
		}

		private static string Coordinates(int x, int y)
		{
			return x.ToString(CultureInfo.InvariantCulture) + "," + y.ToString(CultureInfo.InvariantCulture);
		}

		private static string Number(int value)
		{
			return value.ToString(CultureInfo.InvariantCulture);
		}

		private static string List(IEnumerable<string> items)
		{
			string list = string.Join(",", items);
			return list.Length == 0 ? "none" : list;
		}

		private static string RandomState()
		{
			return JsonUtility.ToJson(UnityEngine.Random.state);
		}

		private static void Require(bool condition, string message)
		{
			if (!condition)
			{
				throw new InvalidOperationException(message);
			}
		}

		// A goal that records the parts it was entered with instead of finishing
		// the level; the trigger and the goal check are Goal's own.
		private sealed class RecordingGoal : Goal
		{
			// Goal.CheckIfPartReachedGoal, which takes the part enum before I2-5f
			// and a ResourceId after it.
			public static readonly MethodInfo CheckIfReached = PartMethod(part => typeof(Goal).GetMethod(nameof(CheckIfPartReachedGoal), AnyInstance, null, new[] { typeof(BasePart), typeof(Collider), part }, null));

			public List<BasePart> Entered { get; } = new List<BasePart>();

			protected override void OnGoalEnter(BasePart part)
			{
				Entered.Add(part);
			}

			protected override void OnReset()
			{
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
						Exception inner = exception is TargetInvocationException invocation && invocation.InnerException != null ? invocation.InnerException : exception;
						Failure = inner is TimeoutException ? inner.Message : inner.GetType().Name + ": " + inner.Message + "\n" + inner.StackTrace;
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

				var sample = new StringBuilder();
				yield return RecordMenuContraptions(sample);

				yield return LoadLevel(() => Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel("Episode1LevelSelection", 0), "level 1-1");
				sample.Append("## level 1-1\n");
				AppendPartCounts(sample);
				yield return RecordGoals(sample);

				string sandboxScene = LevelRegistry.FindByIdentifier(LevelRegistry.Sandbox, SandboxLevel).SceneName();
				CallPart(null, s_addSandboxParts, PartIds.Rocket, SandboxRockets, false);
				CallPart(null, s_addLevelSandboxParts, 1, PartIds.Spring, sandboxScene, LevelSprings, false);
				yield return LoadLevel(() => Singleton<GameManager>.Instance.LoadSandboxLevel(SandboxLevel, 0), "sandbox " + SandboxLevel);
				sample.Append("## sandbox ").Append(SandboxLevel).Append('\n');
				AppendPartCounts(sample);
				yield return RecordSlots(sample);

				yield return RecordCakeRace(sample);
				Sample = sample.ToString();
			}

			private static IEnumerator LoadLevel(Action load, string label)
			{
				LevelManager previous = WPFMonoBehaviour.levelManager;
				load();
				yield return WaitFor(() => WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager != previous && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building, "the build screen of " + label, LoadTimeoutSeconds);
				yield return null;
			}

			// Each menu contraption from the same seed: the part, skin and cell of
			// every part it built, the Random state after it was built and
			// started, and which parts its remove timer changed. What the remove
			// timer draws from Random differs from run to run on the same code
			// (the balloon contraption), so the state after it is not recorded.
			private static IEnumerator RecordMenuContraptions(StringBuilder sample)
			{
				MenuContraptionManager menu = UnityEngine.Object.FindAnyObjectByType<MenuContraptionManager>();
				Require(menu != null && menu.m_menuContraptionControllerPrefab != null, "The main menu has no menu contraption manager with a controller prefab");
				// Its own Update builds contraptions and draws from Random.
				menu.enabled = false;
				s_disabledMenu = menu;
				TextAsset[] assets = Resources.LoadAll<TextAsset>("MenuContraptions").OrderBy(asset => asset.name, StringComparer.Ordinal).ToArray();
				Require(assets.Length > 0, "No menu contraptions were found");
				sample.Append("## menu contraptions\n");
				foreach (TextAsset asset in assets)
				{
					ReplayFixture.AttemptSeed = AttemptSeed;
					UnityEngine.Random.InitState(GlobalSeed);
					GameObject controllerObject = UnityEngine.Object.Instantiate(menu.m_menuContraptionControllerPrefab.gameObject);
					var controller = controllerObject.GetComponent<MenuContraptionController>();
					Contraption contraption = controller.CreateContraption(asset);
					var parts = new List<BasePart>(contraption.Parts);
					sample.Append("# ").Append(asset.name).Append(": random ").Append(RandomState()).Append('\n');
					for (int index = 0; index < parts.Count; index++)
					{
						BasePart part = parts[index];
						sample.Append(Number(index)).Append(' ').Append(Name(part.Id))
							.Append(' ').Append(part.name)
							.Append(' ').Append(Number(part.customPartIndex))
							.Append(' ').Append(Coordinates(part.m_coordX, part.m_coordY))
							.Append(' ').Append(part.m_gridRotation).Append(' ').Append(part.m_flipped).Append('\n');
					}
					// A negative time starts the remove phase on the first Update
					// whatever the frame's delta time.
					string[] before = States(contraption, parts);
					controller.StartRemoveTimer(-1f);
					s_menuControllerUpdate.Invoke(controller, null);
					string[] after = States(contraption, parts);
					sample.Append("removed: ").Append(List(Enumerable.Range(0, parts.Count).Where(index => after[index] != before[index])
						.Select(index => Number(index) + " " + before[index] + ">" + after[index])))
						.Append('\n');
					UnityEngine.Object.Destroy(contraption.gameObject);
					UnityEngine.Object.Destroy(controllerObject);
					yield return null;
				}
				menu.enabled = true;
				s_disabledMenu = null;
			}

			// What the level and its game mode count for every part.
			private static void AppendPartCounts(StringBuilder sample)
			{
				LevelManager manager = WPFMonoBehaviour.levelManager;
				GameMode mode = manager.CurrentGameMode;
				sample.Append("# part counts: ID level game mode\n");
				foreach (ResourceId part in Parts())
				{
					sample.Append(Name(part))
						.Append(' ').Append(Outcome(() => CallPart(manager, s_getPartTypeCount, part)))
						.Append(' ').Append(Outcome(() => CallPart(mode, s_getPartCount, part)))
						.Append('\n');
				}
				sample.Append("# egg required ").Append(manager.EggRequired).Append(", pumpkin required ").Append(manager.PumpkinRequired).Append('\n');
			}

			// On level 1-1 with the goal blueprint started.
			private static IEnumerator RecordGoals(StringBuilder sample)
			{
				LevelManager manager = WPFMonoBehaviour.levelManager;
				BuildBlueprint(sample, s_goalBlueprint);
				yield return null;

				ReplayFixture.AttemptSeed = AttemptSeed;
				UnityEngine.Random.InitState(GlobalSeed);
				manager.SetGameState(LevelManager.GameState.Running);
				Require(manager.gameState == LevelManager.GameState.Running, "Level 1-1 did not start running: " + manager.gameState);
				Contraption running = manager.ContraptionRunning;
				var started = new List<BasePart>(running.Parts);
				sample.Append("# running parts: index ID class x,y\n");
				for (int index = 0; index < started.Count; index++)
				{
					BasePart part = started[index];
					sample.Append(Number(index)).Append(' ').Append(Name(part.Id)).Append(' ').Append(part.GetType().Name)
						.Append(' ').Append(Coordinates(part.m_coordX, part.m_coordY)).Append('\n');
				}

				AppendRequiredObjects(sample, manager, running, started);

				sample.Append("# transported: ID\n");
				sample.Append(List(Parts().Where(part => (bool)CallPart(manager, s_isPartTransported, part)).Select(Name))).Append('\n');

				AppendGoalTriggers(sample, running, started);
				AppendChallenges(sample);

				manager.SetGameState(LevelManager.GameState.Building);
				yield return null;
				manager.ConstructionUI.ClearContraption();
				yield return null;
			}

			// The parts in the goal, whether the player has the required objects
			// and the camera target after each part reaches the goal, with the
			// egg, the pumpkin, both or neither among the level's parts.
			private static void AppendRequiredObjects(StringBuilder sample, LevelManager manager, Contraption running, List<BasePart> started)
			{
				var counts = (List<LevelManager.PartCount>)s_partTypeCounts.GetValue(manager);
				var original = new List<LevelManager.PartCount>(counts);
				try
				{
					foreach (ResourceId[] required in new[] { new ResourceId[0], new[] { PartIds.Egg }, new[] { PartIds.Pumpkin }, new[] { PartIds.Egg, PartIds.Pumpkin } })
					{
						counts.Clear();
						counts.AddRange(original);
						// In front: the level's own entry for a part, often a count of
						// zero, would end the search for it first.
						foreach (ResourceId part in required.Reverse())
						{
							var count = new LevelManager.PartCount { Count = 1 };
							SetPart(s_partCountPart, count, LegacyInteger(part));
							counts.Insert(0, count);
						}
						sample.Append("# required ").Append(List(required.Select(Name)))
							.Append(": egg required ").Append(manager.EggRequired).Append(", pumpkin required ").Append(manager.PumpkinRequired).Append('\n');
						foreach (ResourceId[] sequence in s_goalSequences)
						{
							ClearGoal(manager, running);
							sample.Append(List(sequence.Select(Name))).Append(':');
							foreach (ResourceId part in sequence)
							{
								CallPart(manager, s_notifyGoalReachedByPart, part);
								sample.Append(" [").Append(Names(manager.PartsInGoal)).Append(' ').Append(manager.PlayerHasRequiredObjects())
									.Append(' ').Append(Index(started, s_cameraTarget.GetValue(running))).Append(']');
							}
							sample.Append('\n');
						}
						sample.Append("one part:");
						foreach (ResourceId part in Parts())
						{
							ClearGoal(manager, running);
							CallPart(manager, s_notifyGoalReachedByPart, part);
							sample.Append(' ').Append(Name(part)).Append('=').Append(Names(manager.PartsInGoal)).Append('/').Append(manager.PlayerHasRequiredObjects() ? 'T' : 'F');
						}
						sample.Append('\n');
					}
				}
				finally
				{
					counts.Clear();
					counts.AddRange(original);
					ClearGoal(manager, running);
				}
			}

			private static void ClearGoal(LevelManager manager, Contraption running)
			{
				manager.PartsInGoal.Clear();
				running.SetCameraTarget(running.FindPig());
			}

			// A goal trigger entered by each started part, for every extra target
			// part, and Goal's check for every target and part.
			private static void AppendGoalTriggers(StringBuilder sample, Contraption running, List<BasePart> started)
			{
				var host = new GameObject("Level part sample goal");
				try
				{
					RecordingGoal goal = host.AddComponent<RecordingGoal>();
					var colliders = started.Select(PartCollider).ToList();
					sample.Append("# goal trigger: extra target, then part index>the part indices the goal was entered with\n");
					for (int integer = 0; integer <= LegacyPartIds.InLegacyOrder.Max(row => row.Integer); integer++)
					{
						SetPart(s_extraTargetPart, goal, integer);
						var entries = new List<string>();
						for (int index = 0; index < started.Count; index++)
						{
							if (colliders[index] == null)
							{
								entries.Add(Number(index) + ">nocollider");
								continue;
							}
							goal.Entered.Clear();
							s_triggerEnter.Invoke(goal, new object[] { colliders[index] });
							entries.Add(Number(index) + ">" + Entries(started, goal));
						}
						sample.Append(Name(LegacyPartIds.ToId(integer))).Append(' ').Append(List(entries)).Append('\n');
					}
					sample.Append("# goal check: target, then part index:reached>the part indices the goal was entered with\n");
					foreach (ResourceId target in Parts())
					{
						var entries = new List<string>();
						for (int index = 0; index < started.Count; index++)
						{
							if (colliders[index] == null)
							{
								continue;
							}
							goal.Entered.Clear();
							string reached = Outcome(() => CallPart(goal, RecordingGoal.CheckIfReached, 2, target, started[index], colliders[index]));
							entries.Add(Number(index) + ":" + reached + ">" + Entries(started, goal));
						}
						sample.Append(Name(target)).Append(' ').Append(List(entries)).Append('\n');
					}
				}
				finally
				{
					UnityEngine.Object.DestroyImmediate(host);
				}
			}

			private static string Entries(List<BasePart> started, RecordingGoal goal)
			{
				return goal.Entered.Count == 0 ? "none" : string.Join("+", goal.Entered.Select(part => Index(started, part)));
			}

			private static Collider PartCollider(BasePart part)
			{
				Collider own = part.GetComponent<Collider>();
				return own != null ? own : part.GetComponentInChildren<Collider>();
			}

			// A transport and a don't-use-part challenge for every part: whether
			// each is completed, and the icon the don't-use-part challenge shows.
			private static void AppendChallenges(StringBuilder sample)
			{
				var host = new GameObject("Level part sample challenges");
				try
				{
					TransportChallenge transport = host.AddComponent<TransportChallenge>();
					DontUsePartChallenge dontUse = host.AddComponent<DontUsePartChallenge>();
					dontUse.m_icons = new List<Challenge.IconPlacement> { new Challenge.IconPlacement() };
					sample.Append("# challenges: part transport completed, don't use completed, don't use icon\n");
					for (int integer = 0; integer <= LegacyPartIds.InLegacyOrder.Max(row => row.Integer); integer++)
					{
						SetPart(s_partToTransport, transport, integer);
						SetPart(s_forbiddenPart, dontUse, integer);
						dontUse.m_icons[0].icon = null;
						string started = Outcome(() => s_dontUseStart.Invoke(dontUse, null));
						GameObject icon = dontUse.m_icons[0].icon;
						sample.Append(Name(LegacyPartIds.ToId(integer)))
							.Append(' ').Append(Outcome(() => transport.IsCompleted()))
							.Append(' ').Append(Outcome(() => dontUse.IsCompleted()))
							.Append(' ').Append(started.StartsWith("threw", StringComparison.Ordinal) ? started : icon != null ? icon.name : "none")
							.Append('\n');
					}
				}
				finally
				{
					UnityEngine.Object.DestroyImmediate(host);
				}
			}

			// In the sandbox: the slot blueprint saved by switching to the second
			// slot, the saved data, and the contraption built again from it when
			// switching back.
			private static IEnumerator RecordSlots(StringBuilder sample)
			{
				LevelManager manager = WPFMonoBehaviour.levelManager;
				GameMode mode = manager.CurrentGameMode;
				Require(mode.CurrentContraptionIndex == 0, "The sandbox did not start on its first slot: " + mode.CurrentContraptionIndex);
				string firstSlot = mode.GetCurrentContraptionName();
				BuildBlueprint(sample, s_slotBlueprint);
				yield return null;

				EventManager.Send(new UIEvent(UIEvent.Type.LoadContraptionSlot2));
				yield return null;
				sample.Append("# second slot: index ").Append(Number(mode.CurrentContraptionIndex)).Append(", parts ").Append(Number(manager.ContraptionProto.Parts.Count)).Append('\n');
				AppendSaved(sample, firstSlot);

				EventManager.Send(new UIEvent(UIEvent.Type.LoadContraptionSlot1));
				yield return null;
				sample.Append("# first slot again: index ").Append(Number(mode.CurrentContraptionIndex)).Append('\n');
				AppendProto(sample, manager.ContraptionProto);
				sample.Append("# build menu: ID use count\n");
				foreach (ConstructionUI.PartDesc partDesc in manager.ConstructionUI.PartDescriptors)
				{
					sample.Append(Name(partDesc.part.Id)).Append(' ').Append(Number(partDesc.useCount)).Append('\n');
				}

				// Saved once more, the data comes out the same.
				EventManager.Send(new UIEvent(UIEvent.Type.LoadContraptionSlot2));
				yield return null;
				AppendSaved(sample, firstSlot);
				EventManager.Send(new UIEvent(UIEvent.Type.LoadContraptionSlot1));
				yield return null;
				manager.ConstructionUI.ClearContraption();
				yield return null;
			}

			private static void AppendSaved(StringBuilder sample, string slot)
			{
				ContraptionDataset saved = WPFPrefs.LoadContraptionDataset(slot);
				Require(saved != null, "Nothing was saved in the slot " + slot);
				var serializer = new XmlSerializer(typeof(ContraptionDataset));
				using (var writer = new StringWriter(CultureInfo.InvariantCulture))
				{
					serializer.Serialize(writer, saved, (XmlSerializerNamespaces)s_saveNamespaces.Invoke(null, null));
					sample.Append("# saved\n").Append(writer.ToString().Replace("\r\n", "\n")).Append('\n');
				}
			}

			private static void AppendProto(StringBuilder sample, Contraption proto)
			{
				sample.Append("# contraption: index ID name skin x,y rotation flipped\n");
				for (int index = 0; index < proto.Parts.Count; index++)
				{
					BasePart part = proto.Parts[index];
					sample.Append(Number(index)).Append(' ').Append(Name(part.Id)).Append(' ').Append(part.name)
						.Append(' ').Append(Number(part.customPartIndex)).Append(' ').Append(Coordinates(part.m_coordX, part.m_coordY))
						.Append(' ').Append(part.m_gridRotation).Append(' ').Append(part.m_flipped).Append('\n');
				}
			}

			// As the samples before: level 1-1 offers only frames and the pig, and
			// BuildContraption skips the parts a level does not offer, so each part
			// is placed directly from its prefab.
			private static void BuildBlueprint(StringBuilder sample, IEnumerable<(ResourceId Part, int X, int Y)> blueprint)
			{
				LevelManager manager = WPFMonoBehaviour.levelManager;
				var data = new ContraptionDataset();
				foreach ((ResourceId part, int x, int y) in blueprint)
				{
					data.AddPart(x, y, LegacyInteger(part), 0, BasePart.GridRotation.Deg_0, false);
				}
				foreach (ContraptionDataset.ContraptionDatasetUnit unit in data.ContraptionDatasetList)
				{
					GameObject prefab = WPFMonoBehaviour.gameData.GetPart(LegacyPartIds.ToId(unit.partType));
					Require(prefab != null, "GameData has no prefab for the part " + unit.partType);
					manager.BuildPart(unit, prefab.GetComponent<BasePart>());
				}
				AppendProto(sample, manager.ContraptionProto);
			}

			// The cake race R-1 with a king's favourite that the race does not
			// offer, then with one it offers.
			private static IEnumerator RecordCakeRace(StringBuilder sample)
			{
				if (!Singleton<CakeRaceKingsFavorite>.IsInstantiated() && UnityEngine.Object.FindAnyObjectByType<CakeRaceKingsFavorite>() == null)
				{
					s_favoriteHost = new GameObject("CakeRaceKingsFavorite");
					s_favoriteHost.AddComponent<CakeRaceKingsFavorite>();
				}
				CakeRaceKingsFavorite favorite = Singleton<CakeRaceKingsFavorite>.Instance;
				Require(favorite != null, "There is no king's favourite");
				if (s_favoriteHost == null)
				{
					s_previousFavorite = favorite.CurrentFavorite;
				}
				Require(WPFMonoBehaviour.gameData.m_cakeRaceData.GetInfo(RaceLevel, 0, out CakeRaceInfo? info) && info.HasValue, "The cake race data has no first track for " + RaceLevel);
				var offered = new HashSet<ResourceId>(info.Value.CustomParts.Select(count => ToId(s_partCountPart.GetValue(count))));
				// The first skin of the first part with skins the track does not
				// offer, then the first skin of the first part with skins it does.
				CustomPartInfo outside = WPFMonoBehaviour.gameData.m_customParts.First(custom => custom.PartList != null && custom.PartList.Count > 0 && !offered.Contains(custom.Id) && WPFMonoBehaviour.gameData.GetPart(custom.Id) != null);
				CustomPartInfo inside = WPFMonoBehaviour.gameData.m_customParts.First(custom => custom.PartList != null && custom.PartList.Count > 0 && offered.Contains(custom.Id) && custom.Id != PartIds.Pig);

				CakeRaceMode.OpponentReplay = new CakeRaceReplay("sample", "Hogster", OpponentLevel, false, new Dictionary<int, int> { { 0, 120 }, { 1, 90 }, { 2, 60 } });
				LevelManager.GameModeIndex = 1;
				CakeRaceMode.CurrentCakeRaceInfo = info.Value;
				s_setFavorite.Invoke(favorite, new object[] { outside.PartList[0] });
				yield return LoadLevel(() => Singleton<GameManager>.Instance.LoadRaceLevel(RaceLevel), "the cake race " + RaceLevel);
				LevelManager manager = WPFMonoBehaviour.levelManager;
				Require(manager.CurrentGameMode is CakeRaceMode, "The race level did not load as a cake race");
				var mode = (CakeRaceMode)manager.CurrentGameMode;
				sample.Append("## cake race ").Append(RaceLevel).Append('\n');

				foreach (CustomPartInfo custom in new[] { outside, inside })
				{
					BasePart favoritePart = custom.PartList[0];
					s_setFavorite.Invoke(favorite, new object[] { favoritePart });
					// The game mode counted the race's parts while the level loaded;
					// counted again, they include this favourite.
					s_raceParts.SetValue(mode, null);
					sample.Append("# favourite ").Append(Name(favoritePart.Id)).Append(' ').Append(favoritePart.name).Append(' ').Append(Number(favoritePart.customPartIndex)).Append('\n');
					AppendPartCounts(sample);
					sample.Append("# race parts: ID count\n");
					foreach (LevelManager.PartCount count in (IEnumerable)s_raceParts.GetValue(mode))
					{
						sample.Append(Name(ToId(s_partCountPart.GetValue(count)))).Append(' ').Append(Number(count.Count)).Append('\n');
					}

					// The favourite's own skin, then its plain part: a placed part gets
					// hearts when its part and tier are the favourite's, and only the
					// skin is the favourite itself.
					foreach (BasePart placed in new[] { favoritePart, WPFMonoBehaviour.gameData.GetPart(favoritePart.Id).GetComponent<BasePart>() })
					{
						var blueprint = new (ResourceId, int, int)[] { (PartIds.Pig, 0, 0), (PartIds.WoodenFrame, 0, 0), (PartIds.WoodenFrame, 1, 0) };
						BuildBlueprint(sample, blueprint);
						var unit = new ContraptionDataset.ContraptionDatasetUnit { x = 1, y = 1, partType = LegacyInteger(placed.Id), customPartIndex = placed.customPartIndex };
						manager.BuildPart(unit, placed);
						yield return null;
						sample.Append("# placed ").Append(placed.name).Append(": hearts ")
							.Append(List(manager.ContraptionProto.Parts.Select(part => Number(Hearts(part))))).Append('\n');
						ReplayFixture.AttemptSeed = AttemptSeed;
						UnityEngine.Random.InitState(GlobalSeed);
						manager.SetGameState(LevelManager.GameState.Running);
						Require(manager.gameState == LevelManager.GameState.Running, "The cake race did not start running: " + manager.gameState);
						sample.Append("# has the favourite: ").Append(s_hasKingsFavoritePart.Invoke(mode, null)).Append('\n');
						manager.SetGameState(LevelManager.GameState.Building);
						yield return null;
						manager.ConstructionUI.ClearContraption();
						yield return null;
					}
				}
			}

			// The heart particles a part got when it was placed.
			private static int Hearts(BasePart part)
			{
				string hearts = WPFMonoBehaviour.gameData.m_heartParticles.name;
				int count = 0;
				foreach (Transform child in part.transform)
				{
					if (child.name.StartsWith(hearts, StringComparison.Ordinal))
					{
						count++;
					}
				}
				return count;
			}

			private static string[] States(Contraption contraption, List<BasePart> parts)
			{
				var states = new string[parts.Count];
				for (int index = 0; index < parts.Count; index++)
				{
					BasePart part = parts[index];
					if (!part)
					{
						states[index] = "gone";
						continue;
					}
					var state = new StringBuilder();
					state.Append(contraption.Parts.Contains(part) ? 'p' : '-');
					state.Append(part.IsEnabled() ? 'e' : '-');
					if (part is Sandbag sandbag)
					{
						state.Append(sandbag.IsAttached() ? 'a' : '-');
					}
					states[index] = state.ToString();
				}
				return states;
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
