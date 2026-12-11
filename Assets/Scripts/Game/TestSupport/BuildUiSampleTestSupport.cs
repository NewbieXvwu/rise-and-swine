#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Button = RiseAndSwine.Ui.Button;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// The build screen sample of the resource IDs note (I2-5c): level 1-1, the
	/// sandbox S-F with sandbox parts to unlock and the secret pumpkin found,
	/// and the race level R-1 with some race stars bought, each from a profile
	/// with a few skins unlocked. For each level it records the build menu
	/// (part descriptors, unlocked parts, the part selector's order and
	/// buttons), every lookup by part (FindPartDesc, FindPartButton), the part
	/// listing the customize button opens (its parts in enumeration order,
	/// part order, which parts it lists, its icons and the arguments of their
	/// buttons, the scope and the centred part) and what pressing a skin
	/// button does; on 1-1 also a sequence of placements that clear and
	/// collect parts (golden pig, king pig, rope, spring, enclosed pigs),
	/// AddUnlockedPart for every part, the gadget buttons in flight for three
	/// shipped blueprints and the parts the rotation tutorial accepts; and the
	/// part keys saved along the way. The part-typed methods take the part
	/// enum before I2-5c and a ResourceId after it, so they are called through
	/// reflection, passing either. The test assembly cannot reference
	/// Assembly-CSharp, so it starts this runner through reflection and polls
	/// Finished/Failure.
	/// </summary>
	public static class BuildUiSampleTestSupport
	{
		private const float LoadTimeoutSeconds = 90f;
		private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
		private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
		private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

		// As BalloonSandbagSampleTestSupport.
		private const string TestInstallId = "a0b1c2d3e4f5a6b7c8d9e0f1a2b3c4d5";

		// Seeds the global Random before each skin button press (alien skins
		// draw a sound) and each start, so their draws repeat.
		private const int AttemptSeed = 20181208;
		private const int GlobalSeed = 1208;

		private const string SandboxLevel = "S-F";
		private const string RaceLevel = "R-1";
		private const int RaceStarsBought = 20;
		private const int SandboxRockets = 3;
		private const int SandboxPumpkins = 2;
		private const int LevelSprings = 4;
		private const int LevelGearboxes = 1;
		private const int SkinsUnlocked = 8;
		private const int SkinPresses = 3;

		private static readonly PropertyInfo s_enableAutoSave = typeof(GameProgress).GetProperty("EnableAutoSave", PrivateStatic);
		private static readonly FieldInfo s_progressData = typeof(GameProgress).GetField("m_data", PrivateStatic);
		private static readonly FieldInfo s_currentPlayer = typeof(GameProgress).GetField("m_currentPlayer", PrivateStatic);
		private static readonly FieldInfo s_settingsData = typeof(UserSettings).GetField("m_data", PrivateStatic);
		private static readonly FieldInfo s_settingsEntries = typeof(SettingsData).GetField("m_data", AnyInstance);

		// The part enum (LegacyPartType), found without naming it. Before I2-5c the build screen takes it,
		// and before I2-5d the sandbox part counts. A method with both overloads
		// (GameProgress.AddSandboxParts, which keeps the enum one for MAX) is
		// called with the ID, as the game calls it since then.
		private static readonly Type s_partEnum = typeof(LegacyPartIds.Row).GetProperty(nameof(LegacyPartIds.Row.LegacyType))?.PropertyType is { IsEnum: true } partEnum
			? partEnum
			: throw new InvalidOperationException("LegacyPartIds.Row.LegacyType is missing or not the part enum; update BuildUiSampleTestSupport");

		private static readonly MethodInfo s_findPartButton = PartMethod(part => typeof(ConstructionUI).GetMethod(nameof(ConstructionUI.FindPartButton), new[] { part }));
		private static readonly MethodInfo s_addUnlockedPart = PartMethod(part => typeof(ConstructionUI).GetMethod(nameof(ConstructionUI.AddUnlockedPart), new[] { part, typeof(int) }));
		private static readonly MethodInfo s_findPartIndex = typeof(ConstructionUI).GetMethod("FindPartIndex", AnyInstance, null, new[] { typeof(BasePart) }, null);
		private static readonly MethodInfo s_getPartTierInstances = PartMethod(part => typeof(PartListing).GetMethod(nameof(PartListing.GetPartTierInstances), new[] { part, typeof(BasePart.PartTier) }));
		private static readonly MethodInfo s_canListPartType = PartMethod(part => typeof(PartListing).GetMethod("CanListPartType", AnyInstance, null, new[] { part }, null));
		private static readonly MethodInfo s_openCustomization = typeof(CustomizePartWidget).GetMethod(nameof(CustomizePartWidget.OpenCustomizationForPart));
		private static readonly MethodInfo s_buttonForHotkey = typeof(GadgetButtonList).GetMethod("ButtonForHotkey", AnyInstance, null, new[] { typeof(KeyCode) }, null);
		private static readonly FieldInfo s_gadgetPart = typeof(GadgetButton).GetField("m_partType", AnyInstance);
		private static readonly FieldInfo s_counterPart = typeof(PartCounter).GetField("m_partType", AnyInstance);

		private static readonly FieldInfo s_partSelector = typeof(ConstructionUI).GetField("m_partSelector", AnyInstance);
		private static readonly FieldInfo s_selectorOrder = typeof(PartSelector).GetField("m_partOrder", AnyInstance);
		private static readonly FieldInfo s_selectorDescriptors = typeof(PartSelector).GetField("m_partDescriptors", AnyInstance);
		private static readonly FieldInfo s_selectorScrollList = typeof(PartSelector).GetField("m_partButtonScrollList", AnyInstance);
		private static readonly FieldInfo s_scrollListButtons = typeof(ExtendedScrollList).GetField("m_buttons", AnyInstance);
		private static readonly FieldInfo s_listingParts = typeof(PartListing).GetField("parts", AnyInstance);
		private static readonly FieldInfo s_listingOrder = typeof(PartListing).GetField("partOrder", AnyInstance);
		private static readonly FieldInfo s_listingScope = typeof(PartListing).GetField("customPartScope", AnyInstance);
		private static readonly FieldInfo s_listingCenter = typeof(PartListing).GetField("centerPart", AnyInstance);
		private static readonly FieldInfo s_listingPivot = typeof(PartListing).GetField("scrollPivot", AnyInstance);
		private static readonly FieldInfo s_listingColumns = typeof(PartListing).GetField("columnPositions", AnyInstance);
		private static readonly FieldInfo s_listingWidth = typeof(PartListing).GetField("totalWidth", AnyInstance);
		private static readonly FieldInfo s_listingInstance = typeof(PartListing).GetField("instance", AnyStatic);
		private static readonly FieldInfo s_widgetListing = typeof(CustomizePartWidget).GetField("partListing", AnyInstance);
		private static readonly FieldInfo s_widgetScope = typeof(CustomizePartWidget).GetField("scope", AnyInstance);
		private static readonly FieldInfo s_widgetCenter = typeof(CustomizePartWidget).GetField("centerPart", AnyInstance);
		private static readonly FieldInfo s_widgetMenu = typeof(CustomizePartWidget).GetField("customizeMenu", AnyInstance);
		private static readonly FieldInfo s_tutorialParts = typeof(RotationTutorial).GetField("m_acceptablePartsList", AnyInstance);
		private static readonly FieldInfo[] s_tutorialObjects =
		{
			typeof(RotationTutorial).GetField("m_pointerVisual", AnyInstance),
			typeof(RotationTutorial).GetField("m_clickIndicator", AnyInstance),
			typeof(RotationTutorial).GetField("m_rotationIcon", AnyInstance),
		};

		private static readonly MethodInfo s_addSandboxParts = PartMethod(part => typeof(GameProgress).GetMethod(nameof(GameProgress.AddSandboxParts), new[] { part, typeof(int), typeof(bool) }));
		private static readonly MethodInfo s_addLevelSandboxParts = PartMethod(part => typeof(GameProgress).GetMethod(nameof(GameProgress.AddSandboxParts), new[] { typeof(string), part, typeof(int), typeof(bool) }));

		// Shipped blueprints whose gadgets fill the flight menu: engines,
		// bellows, fans, rotors, rockets, bottles, umbrellas, balloons,
		// sandbags, a rope, TNT and the king pig between them.
		private static readonly string[] s_flightBlueprints =
		{
			"Assets/TextAsset/scenario_15_contraption_01.bytes",
			"Assets/TextAsset/test17_contraption.bytes",
			"Assets/Resources/menucontraptions/flying_2xrotor_umbrella_tnt_king.bytes",
		};

		// On 1-1: two rows of frames, then parts that clear or keep their
		// neighbours (ConstructionUI.ClearCollidingParts) and parts placed over
		// others, which are collected with what they enclose (CollectPart).
		private static readonly (ResourceId Part, int X, int Y)[] s_placements =
		{
			(PartIds.WoodenFrame, 0, 0),
			(PartIds.WoodenFrame, 1, 0),
			(PartIds.WoodenFrame, 2, 0),
			(PartIds.WoodenFrame, 3, 0),
			(PartIds.WoodenFrame, 4, 0),
			(PartIds.WoodenFrame, 0, 1),
			(PartIds.WoodenFrame, 1, 1),
			(PartIds.WoodenFrame, 2, 1),
			(PartIds.WoodenFrame, 3, 1),
			(PartIds.WoodenFrame, 4, 1),
			(PartIds.Pig, 0, 0),
			(PartIds.Rope, 1, 2),
			(PartIds.Spring, 2, 2),
			(PartIds.Fan, 3, 2),
			(PartIds.GoldenPig, 1, 1),
			(PartIds.Rope, 0, 2),
			(PartIds.KingPig, 3, 0),
			(PartIds.Spring, 4, 1),
			(PartIds.Rope, 2, 0),
			(PartIds.Balloon, 4, 2),
			(PartIds.GoldenPig, 3, 1),
			(PartIds.Pig, 0, 0),
			(PartIds.WoodenFrame, 0, 0),
			(PartIds.KingPig, 1, 0),
			(PartIds.Engine, 4, 0),
		};

		// Without a domain reload, put back what the type initializer set. The
		// placements above read PartIds, so the reset is registered once this
		// type is initialized instead of initializing it when Play mode starts.
		static BuildUiSampleTestSupport()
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
				s_previousSettings = null;
				s_previousSettingsEntries = null;
				s_onSceneLoaded = null;
				s_events = new List<string>();
				s_listening = false;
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
		private static SettingsData s_previousSettings;
		private static List<KeyValuePair<string, object>> s_previousSettingsEntries;
		private static UnityEngine.Events.UnityAction<Scene, LoadSceneMode> s_onSceneLoaded;
		private static List<string> s_events = new List<string>();
		private static readonly EventManager.OnEvent<CustomizePartUI.PartCustomizationEvent> s_onCustomized = OnCustomized;
		private static readonly EventManager.OnEvent<PartCountChanged> s_onCountChanged = OnCountChanged;
		private static readonly EventManager.OnEvent<PartRemovedEvent> s_onRemoved = OnRemoved;
		private static bool s_listening;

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
			Require(s_enableAutoSave != null && s_progressData != null && s_currentPlayer != null && s_settingsData != null && s_settingsEntries != null,
				"GameProgress.EnableAutoSave, m_data, m_currentPlayer, UserSettings.m_data or SettingsData.m_data was not found");
			Require(new[] { s_findPartButton, s_addUnlockedPart, s_findPartIndex, s_getPartTierInstances, s_canListPartType, s_openCustomization, s_buttonForHotkey, s_addSandboxParts, s_addLevelSandboxParts }.All(method => method != null),
				"A method the build screen sample calls was not found with the part enum or a ResourceId; update BuildUiSampleTestSupport");
			Require(new[] { s_gadgetPart, s_counterPart, s_partSelector, s_selectorOrder, s_selectorDescriptors, s_selectorScrollList, s_scrollListButtons, s_listingParts, s_listingOrder, s_listingScope, s_listingCenter, s_listingPivot, s_listingColumns, s_listingWidth, s_listingInstance, s_widgetListing, s_widgetScope, s_widgetCenter, s_widgetMenu, s_tutorialParts }.All(field => field != null),
				"A field the build screen sample reads was not found; update BuildUiSampleTestSupport");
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
				IsolateSettings();
				EventManager.Connect(s_onCustomized);
				EventManager.Connect(s_onCountChanged);
				EventManager.Connect(s_onRemoved);
				s_listening = true;
				var host = new GameObject("Build screen sample");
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
			if (s_listening)
			{
				EventManager.Disconnect(s_onCustomized);
				EventManager.Disconnect(s_onCountChanged);
				EventManager.Disconnect(s_onRemoved);
				s_listening = false;
			}
			s_events.Clear();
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
			RestoreSettings();
		}

		// TestProfile.Use rebinds only GameProgress: UserSettings keeps the
		// Settings.xml of whichever test booted the game first, and the skin
		// presses write LastUsed_ keys into it. The sample starts without any
		// LastUsed_ key, as when it was recorded, and End puts back every
		// entry in its order, so no later test sees what the sample wrote.
		// When the game boots during the sample, UserSettings loads the test
		// profile's own file; End still removes the LastUsed_ keys, because
		// the later tests keep that object.
		private static void IsolateSettings()
		{
			var settings = (SettingsData)s_settingsData.GetValue(null);
			if (settings == null)
			{
				return;
			}
			var entries = (Dictionary<string, object>)s_settingsEntries.GetValue(settings);
			s_previousSettings = settings;
			s_previousSettingsEntries = entries.ToList();
			foreach (string key in entries.Keys.Where(IsLastUsedKey).ToList())
			{
				entries.Remove(key);
			}
		}

		private static void RestoreSettings()
		{
			if (s_previousSettings != null)
			{
				var entries = (Dictionary<string, object>)s_settingsEntries.GetValue(s_previousSettings);
				entries.Clear();
				foreach (KeyValuePair<string, object> entry in s_previousSettingsEntries)
				{
					entries.Add(entry.Key, entry.Value);
				}
				Save(s_previousSettings);
			}
			var current = (SettingsData)s_settingsData.GetValue(null);
			if (current != null && current != s_previousSettings)
			{
				var entries = (Dictionary<string, object>)s_settingsEntries.GetValue(current);
				foreach (string key in entries.Keys.Where(IsLastUsedKey).ToList())
				{
					entries.Remove(key);
				}
				Save(current);
			}
			s_previousSettings = null;
			s_previousSettingsEntries = null;
		}

		// The presses saved the file; save it back unless its folder is gone
		// (an earlier test's deleted profile).
		private static void Save(SettingsData settings)
		{
			if (Directory.Exists(Path.GetDirectoryName(settings.FileName)))
			{
				settings.Save();
			}
		}

		private static bool IsLastUsedKey(string key)
		{
			return key.StartsWith("LastUsed_", StringComparison.Ordinal);
		}

		private static void OnCustomized(CustomizePartUI.PartCustomizationEvent data)
		{
			s_events.Add("customized " + Name(data.customizedPart) + " " + Integer(data.customPartIndex));
		}

		private static void OnCountChanged(PartCountChanged data)
		{
			s_events.Add("count " + Name(data.partId) + " " + Integer(data.count));
		}

		private static void OnRemoved(PartRemovedEvent data)
		{
			s_events.Add("removed " + Name(data.partId));
		}

		// The callback CustomizePartWidget hands the skin buttons, whatever part
		// value it takes.
		private static void OnPartListClosed<T>(T part)
		{
			s_events.Add("list closed with " + Name(ToId(part)));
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

		// A part value the build screen holds, the enum or a ResourceId, as an ID.
		private static ResourceId ToId(object value)
		{
			if (value is ResourceId id)
			{
				return id;
			}
			Require(value != null && value.GetType().IsEnum, "A part value of the build screen is a " + (value == null ? "null" : value.GetType().Name) + "; update BuildUiSampleTestSupport");
			return LegacyPartIds.ToId(Convert.ToInt32(value, CultureInfo.InvariantCulture));
		}

		private static object PartArgument(Type parameter, ResourceId id)
		{
			if (parameter == typeof(ResourceId))
			{
				return id;
			}
			Require(parameter.IsEnum, "A part argument of the build screen is a " + parameter.Name + "; update BuildUiSampleTestSupport");
			return Enum.ToObject(parameter, LegacyInteger(id));
		}

		private static MethodInfo PartMethod(Func<Type, MethodInfo> find)
		{
			return find(typeof(ResourceId)) ?? find(s_partEnum);
		}

		// Calls method with part as its argument at partIndex, the enum or the
		// ID the method takes.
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

		private static string Name(ResourceId id)
		{
			return id == ResourceId.None ? "none" : id.ToString();
		}

		private static string Integer(int value)
		{
			return value.ToString(CultureInfo.InvariantCulture);
		}

		private static string Number(float value)
		{
			return value.ToString("R", CultureInfo.InvariantCulture);
		}

		private static string List(IEnumerable<string> items)
		{
			string list = string.Join(",", items);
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

				var sample = new StringBuilder();
				UnlockSkins(sample);

				yield return LoadLevel(() => Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel("Episode1LevelSelection", 0), "level 1-1");
				yield return RecordLevel(sample, "level 1-1", true);
				yield return RecordPlacements(sample);
				RecordUnlockedParts(sample);
				foreach (string path in s_flightBlueprints)
				{
					yield return RecordFlight(sample, path);
				}
				yield return RecordRotationTutorial(sample);

				GameProgress.SetBool(ProgressKeys.SecretPumpkin, true, GameProgress.Location.Local);
				string sandboxScene = LevelRegistry.FindByIdentifier(LevelRegistry.Sandbox, SandboxLevel).SceneName();
				s_addSandboxParts.Invoke(null, new[] { PartArgument(s_addSandboxParts.GetParameters()[0].ParameterType, PartIds.Rocket), (object)SandboxRockets, true });
				s_addSandboxParts.Invoke(null, new[] { PartArgument(s_addSandboxParts.GetParameters()[0].ParameterType, PartIds.Pumpkin), (object)SandboxPumpkins, true });
				s_addLevelSandboxParts.Invoke(null, new[] { sandboxScene, PartArgument(s_addLevelSandboxParts.GetParameters()[1].ParameterType, PartIds.Spring), (object)LevelSprings, true });
				s_addLevelSandboxParts.Invoke(null, new[] { sandboxScene, PartArgument(s_addLevelSandboxParts.GetParameters()[1].ParameterType, PartIds.Gearbox), (object)LevelGearboxes, true });
				yield return LoadLevel(() => Singleton<GameManager>.Instance.LoadSandboxLevel(SandboxLevel, 0), "sandbox " + SandboxLevel);
				yield return RecordLevel(sample, "sandbox " + SandboxLevel, true);

				GameProgress.AddRaceLevelUnlockedStars(RaceStarsBought);
				yield return LoadLevel(() => Singleton<GameManager>.Instance.LoadRaceLevel(RaceLevel), "race level " + RaceLevel);
				yield return RecordLevel(sample, "race level " + RaceLevel, false);

				AppendSavedKeys(sample, "end");
				Sample = sample.ToString();
			}

			// The second skin of the first eight parts with skins, unlocked from
			// the main menu, so the listing has unlocked and locked skins.
			private static void UnlockSkins(StringBuilder sample)
			{
				sample.Append("# unlocked skins\n");
				foreach (CustomPartInfo customPart in WPFMonoBehaviour.gameData.m_customParts.Where(info => info.PartList != null && info.PartList.Count > 1).Take(SkinsUnlocked))
				{
					BasePart skin = customPart.PartList[1];
					CustomizationManager.UnlockPart(skin, "sample");
					sample.Append(Name(customPart.Id)).Append(' ').Append(skin.name).Append('\n');
				}
			}

			private static IEnumerator LoadLevel(Action load, string label)
			{
				LevelManager previous = WPFMonoBehaviour.levelManager;
				load();
				yield return WaitFor(() => { LevelPreviewWait.End(); return WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager != previous && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building; }, "the build screen of " + label, LoadTimeoutSeconds);
				// The customize button's Start creates the part listing.
				yield return null;
				yield return null;
			}

			private static IEnumerator RecordLevel(StringBuilder sample, string label, bool press)
			{
				LevelManager manager = WPFMonoBehaviour.levelManager;
				ConstructionUI constructionUI = manager.ConstructionUI;
				sample.Append("## ").Append(label).Append('\n');
				sample.Append("# level: race ").Append(manager.IsRaceLevel).Append(", sandbox ").Append(manager.IsSandbox).Append(", identifier ").Append(Singleton<GameManager>.Instance.CurrentLevelIdentifier).Append('\n');
				AppendDescriptors(sample, "build menu", constructionUI.PartDescriptors);
				AppendDescriptors(sample, "unlocked parts", constructionUI.UnlockedParts);
				AppendSelector(sample, constructionUI);
				AppendLookups(sample, constructionUI);
				AppendSavedKeys(sample, label + " loaded");
				yield return RecordCustomization(sample, constructionUI, press);
			}

			private static void AppendDescriptors(StringBuilder sample, string title, List<ConstructionUI.PartDesc> descriptors)
			{
				sample.Append("# ").Append(title).Append(": index ID prefab max used sort x,y skin\n");
				for (int index = 0; index < descriptors.Count; index++)
				{
					ConstructionUI.PartDesc desc = descriptors[index];
					sample.Append(Integer(index)).Append(' ').Append(Name(desc.part.Id)).Append(' ').Append(desc.part.name)
						.Append(' ').Append(Integer(desc.maxCount)).Append(' ').Append(Integer(desc.useCount))
						.Append(' ').Append(Integer(desc.sortKey)).Append(' ').Append(Integer(desc.coordX)).Append(',').Append(Integer(desc.coordY))
						.Append(' ').Append(Integer(desc.customPartIndex)).Append('\n');
				}
			}

			// PartSelector's order table in its enumeration order, its sorted
			// descriptors and its buttons in list order.
			private static void AppendSelector(StringBuilder sample, ConstructionUI constructionUI)
			{
				var selector = (PartSelector)s_partSelector.GetValue(constructionUI);
				sample.Append("# part selector order in enumeration order: ID=order\n");
				var order = new List<string>();
				foreach (DictionaryEntry entry in (IDictionary)s_selectorOrder.GetValue(selector))
				{
					order.Add(Name(ToId(entry.Key)) + "=" + Integer((int)entry.Value));
				}
				sample.Append(List(order)).Append('\n');
				var descriptors = (List<ConstructionUI.PartDesc>)s_selectorDescriptors.GetValue(selector);
				sample.Append("# part selector descriptors: ID sort skin prefab\n");
				foreach (ConstructionUI.PartDesc desc in descriptors)
				{
					sample.Append(Name(desc.part.Id)).Append(' ').Append(Integer(desc.sortKey)).Append(' ').Append(Integer(desc.customPartIndex)).Append(' ').Append(desc.part.name).Append('\n');
				}
				var scrollList = (ExtendedScrollList)s_selectorScrollList.GetValue(selector);
				sample.Append("# part buttons: index name descriptor count counter star-limit children\n");
				var buttons = (List<GameObject>)s_scrollListButtons.GetValue(scrollList);
				for (int index = 0; index < buttons.Count; index++)
				{
					GameObject button = buttons[index];
					DraggableButton draggable = button.GetComponent<DraggableButton>();
					var desc = draggable != null ? draggable.DragObject as ConstructionUI.PartDesc : null;
					Transform count = button.transform.Find("PartCount");
					Transform starLimit = button.transform.Find("Starlimit");
					PartCounter counter = count != null ? count.GetComponent<PartCounter>() : null;
					sample.Append(Integer(index)).Append(' ').Append(button.name)
						.Append(' ').Append(desc != null ? Name(desc.part.Id) : "none")
						.Append(' ').Append(TextOf(count))
						.Append(' ').Append(counter != null ? Name(ToId(s_counterPart.GetValue(counter))) : "none")
						.Append(' ').Append(TextOf(starLimit))
						.Append(' ').Append(List(button.transform.Cast<Transform>().Select(child => child.name)))
						.Append('\n');
				}
			}

			private static string TextOf(Transform transform)
			{
				TextMeshPro text = transform != null ? transform.GetComponent<TextMeshPro>() : null;
				return text != null ? "'" + text.text + "'" : "none";
			}

			// FindPartDesc and FindPartButton for every part, and FindPartIndex for
			// every prefab.
			private static void AppendLookups(StringBuilder sample, ConstructionUI constructionUI)
			{
				var selector = (PartSelector)s_partSelector.GetValue(constructionUI);
				var buttons = (List<GameObject>)s_scrollListButtons.GetValue((ExtendedScrollList)s_selectorScrollList.GetValue(selector));
				sample.Append("# by part: ID FindPartDesc FindPartButton\n");
				foreach (ResourceId part in Parts())
				{
					ConstructionUI.PartDesc desc = constructionUI.FindPartDesc(part);
					var button = (GameObject)CallPart(constructionUI, s_findPartButton, part);
					sample.Append(Name(part))
						.Append(' ').Append(desc != null ? Integer(constructionUI.PartDescriptors.IndexOf(desc)) : "none")
						.Append(' ').Append(button != null ? Integer(buttons.IndexOf(button)) : "none")
						.Append('\n');
				}
				sample.Append("# FindPartIndex by prefab: ID index\n");
				foreach (GameObject prefab in WPFMonoBehaviour.gameData.m_parts)
				{
					BasePart part = prefab.GetComponent<BasePart>();
					sample.Append(Name(part.Id)).Append(' ').Append(Integer((int)s_findPartIndex.Invoke(constructionUI, new object[] { part }))).Append('\n');
				}
			}

			// Opens the part listing as the customize button does, for the last
			// part of the build menu, records it, and presses skin buttons.
			private static IEnumerator RecordCustomization(StringBuilder sample, ConstructionUI constructionUI, bool press)
			{
				CustomizePartWidget widget = UnityEngine.Object.FindObjectsByType<CustomizePartWidget>(FindObjectsInactive.Include).FirstOrDefault(candidate => candidate.gameObject.scene.IsValid());
				Require(widget != null, "No CustomizePartWidget in the level");
				sample.Append("# customize widget: active ").Append(widget.isActiveAndEnabled)
					.Append(", listing created ").Append(s_widgetListing.GetValue(widget) as PartListing != null)
					.Append(", scope ").Append(PartList(s_widgetScope.GetValue(widget))).Append('\n');
				BasePart centred = constructionUI.PartDescriptors[constructionUI.PartDescriptors.Count - 1].part;
				Open(widget, centred);
				yield return null;
				var listing = (PartListing)s_widgetListing.GetValue(widget);
				AppendListing(sample, listing, widget);
				if (!press)
				{
					listing.Close();
					yield return null;
					yield break;
				}
				// A regular icon, then the unlocked skins, one press each; each press
				// closes the listing, so it is opened again before the next.
				List<(int Part, int Skin)> presses = SkinButtons(listing).Where(button => button.Enabled).Select(button => (button.Part, button.Skin)).ToList();
				var chosen = new List<(int Part, int Skin)>();
				chosen.AddRange(presses.Where(button => button.Skin == 0).Take(1));
				chosen.AddRange(presses.Where(button => button.Skin > 0).Take(SkinPresses));
				foreach ((int part, int skin) in chosen)
				{
					if (!listing.gameObject.activeSelf)
					{
						Open(widget, centred);
						yield return null;
					}
					var menu = (CustomizePartUI)s_widgetMenu.GetValue(widget);
					// The press goes through the icon's own action, so a
					// broken dispatch (another method, target or argument)
					// changes the sample; the icon is found again because the
					// listing may have been reopened.
					(Button Button, PressActionDispatch.Call Call) icon = SkinButtons(listing)
						.Where(found => found.Part == part && found.Skin == skin)
						.Select(found => (found.Button, found.Call))
						.FirstOrDefault();
					Require(icon.Button != null, "No skin icon passes " + part + "/" + skin + " any more.");
					Require(ReferenceEquals(icon.Call.Target, menu), "The skin icon's action does not call the widget's CustomizePartUI.");
					s_events.Clear();
					UnityEngine.Random.InitState(GlobalSeed);
					icon.Button.Action.Invoke();
					sample.Append("# press ").Append(Name(LegacyPartIds.ToId(part))).Append(" skin ").Append(Integer(skin))
						.Append(": random ").Append(JsonUtility.ToJson(UnityEngine.Random.state))
						.Append(", listing open ").Append(listing.gameObject.activeSelf)
						.Append(", events ").Append(List(s_events)).Append('\n');
					AppendIcons(sample, listing, "after the press");
					AppendDescriptors(sample, "build menu after the press", constructionUI.PartDescriptors);
					var selector = (PartSelector)s_partSelector.GetValue(constructionUI);
					sample.Append("# part selector descriptors after the press: ID skin prefab\n");
					foreach (ConstructionUI.PartDesc desc in (List<ConstructionUI.PartDesc>)s_selectorDescriptors.GetValue(selector))
					{
						sample.Append(Name(desc.part.Id)).Append(' ').Append(Integer(desc.part.customPartIndex)).Append(' ').Append(desc.part.name).Append('\n');
					}
					yield return null;
				}
				if (listing.gameObject.activeSelf)
				{
					listing.Close();
				}
				yield return null;
				AppendSavedKeys(sample, "after the presses");
			}

			private static void Open(CustomizePartWidget widget, BasePart part)
			{
				Type callbackType = s_openCustomization.GetParameters()[1].ParameterType;
				MethodInfo handler = typeof(BuildUiSampleTestSupport).GetMethod(nameof(OnPartListClosed), PrivateStatic).MakeGenericMethod(callbackType.GetGenericArguments()[0]);
				s_openCustomization.Invoke(widget, new object[] { part, Delegate.CreateDelegate(callbackType, handler) });
			}

			private static string PartList(object list)
			{
				return list == null ? "null" : List(((IList)list).Cast<object>().Select(part => Name(ToId(part))));
			}

			private static void AppendListing(StringBuilder sample, PartListing listing, CustomizePartWidget widget)
			{
				sample.Append("# part listing: same instance ").Append(ReferenceEquals(s_listingInstance.GetValue(null), listing))
					.Append(", open ").Append(listing.gameObject.activeSelf)
					.Append(", widget scope ").Append(PartList(s_widgetScope.GetValue(widget)))
					.Append(", widget centre ").Append(Name(ToId(s_widgetCenter.GetValue(widget))))
					.Append(", listing scope ").Append(PartList(s_listingScope.GetValue(listing)))
					.Append(", listing centre ").Append(Name(ToId(s_listingCenter.GetValue(listing)))).Append('\n');
				sample.Append("# part listing parts in enumeration order: ID tier:count...\n");
				foreach (DictionaryEntry entry in (IDictionary)s_listingParts.GetValue(listing))
				{
					var tiers = (IDictionary)entry.Value.GetType().GetField("parts").GetValue(entry.Value);
					var counts = new List<string>();
					foreach (DictionaryEntry tier in tiers)
					{
						counts.Add(tier.Key + ":" + Integer(((IList)tier.Value).Count));
					}
					sample.Append(Name(ToId(entry.Key))).Append(' ').Append(List(counts)).Append('\n');
				}
				sample.Append("# part listing order: ").Append(PartList(s_listingOrder.GetValue(listing))).Append('\n');
				sample.Append("# part listing lists: ").Append(List(Parts().Where(part => (bool)CallPart(listing, s_canListPartType, part)).Select(Name))).Append('\n');
				sample.Append("# part listing width ").Append(Number((float)s_listingWidth.GetValue(listing)))
					.Append(", columns ").Append(List(((List<float>)s_listingColumns.GetValue(listing)).Select(Number))).Append('\n');
				sample.Append("# GetPartTierInstances: ID tier names\n");
				var tierValues = (BasePart.PartTier[])Enum.GetValues(typeof(BasePart.PartTier));
				foreach (ResourceId part in Parts())
				{
					foreach (BasePart.PartTier tier in tierValues)
					{
						var instances = (List<GameObject>)CallPart(listing, s_getPartTierInstances, part, tier);
						if (instances != null)
						{
							sample.Append(Name(part)).Append(' ').Append(tier).Append(' ').Append(List(instances.Select(instance => instance.name))).Append('\n');
						}
					}
				}
				AppendIcons(sample, listing, "open");
				listing.ToggleScope();
				AppendIcons(sample, listing, "after ToggleScope");
				listing.ToggleScope();
				AppendIcons(sample, listing, "after a second ToggleScope");
			}

			// The listing's icons in hierarchy order: name, position, active, the
			// collider, the button's method and arguments, and each renderer's
			// material and colour (dark, grey or normal).
			private static void AppendIcons(StringBuilder sample, PartListing listing, string when)
			{
				var pivot = (Transform)s_listingPivot.GetValue(listing);
				sample.Append("# part listing icons ").Append(when).Append(": name x,y active collider button materials\n");
				if (pivot == null)
				{
					sample.Append("no pivot\n");
					return;
				}
				foreach (Transform icon in pivot)
				{
					BoxCollider collider = icon.GetComponent<BoxCollider>();
					Button button = icon.GetComponent<Button>();
					sample.Append(icon.name).Append(' ').Append(IsSelectionIcon(icon.name) ? "selection" : Number(icon.localPosition.x) + "," + Number(icon.localPosition.y))
						.Append(' ').Append(icon.gameObject.activeSelf)
						.Append(' ').Append(collider != null ? collider.enabled.ToString() : "none")
						.Append(' ').Append(button != null ? ButtonCall(button) : "none")
						.Append(' ').Append(List(icon.GetComponentsInChildren<Renderer>(true).Select(MaterialOf)))
						.Append('\n');
				}
			}

			// CreateSelectionIcons names a part's selection icon after its old enum
			// name and parents it to the pivot keeping its world position, which
			// depends on the screen and on how far the listing has scrolled, so
			// the sample records that it is there, not where.
			private static bool IsSelectionIcon(string name)
			{
				return LegacyPartIds.InLegacyOrder.Any(row => row.SaveName == name);
			}

			// The method a press calls and its int arguments, as the sample
			// wrote them for the icon's MethodCaller: read from the action's
			// IL, which CustomizePartUI gives the icon in place of it.
			private static string ButtonCall(Button button)
			{
				PressActionDispatch.Call call = button.Action != null ? PressActionDispatch.Resolve(button.Action, out string _) : null;
				if (call == null)
				{
					return "none";
				}
				return call.Method.Name + "(" + string.Join("/", call.Arguments.Select(argument => Integer((int)argument))) + ")";
			}

			private static string MaterialOf(Renderer renderer)
			{
				Material material = renderer.sharedMaterial;
				if (material == null)
				{
					return renderer.name + "=null";
				}
				string colour = material.HasProperty("_Color") ? ColorUtility.ToHtmlStringRGBA(material.color) : "-";
				return renderer.name + "=" + material.name + "/" + colour;
			}

			// The buttons InitButtons gave the listing's icons, with the call
			// their action makes: the part integer and skin index they pass to
			// CustomizePartUI.CustomButtonPressed.
			private static IEnumerable<(Button Button, PressActionDispatch.Call Call, int Part, int Skin, bool Enabled)> SkinButtons(PartListing listing)
			{
				var pivot = (Transform)s_listingPivot.GetValue(listing);
				foreach (Transform icon in pivot)
				{
					Button button = icon.GetComponent<Button>();
					BoxCollider collider = icon.GetComponent<BoxCollider>();
					// The call is read from the action's IL, so the sample shows
					// what a press passes, not what the action's fields say.
					PressActionDispatch.Call call = button != null && collider != null && button.Action != null ? PressActionDispatch.Resolve(button.Action, out string _) : null;
					if (call == null || call.Method.Name != nameof(CustomizePartUI.CustomButtonPressed))
					{
						continue;
					}
					yield return (button, call, (int)call.Arguments[0], (int)call.Arguments[1], collider.enabled && icon.gameObject.activeSelf);
				}
			}

			// Placements through ConstructionUI.SetPartAt on 1-1, which clear the
			// parts a new part collides with and collect the parts it replaces;
			// after each, the contraption, the build menu's use counts and the
			// events sent.
			private static IEnumerator RecordPlacements(StringBuilder sample)
			{
				LevelManager manager = WPFMonoBehaviour.levelManager;
				ConstructionUI constructionUI = manager.ConstructionUI;
				constructionUI.ClearContraption();
				yield return null;
				sample.Append("## placements on 1-1\n");
				foreach ((ResourceId id, int x, int y) in s_placements)
				{
					ConstructionUI.PartDesc desc = constructionUI.FindPartDesc(id);
					BasePart part = desc != null ? desc.part : WPFMonoBehaviour.gameData.GetPart(id).GetComponent<BasePart>();
					s_events.Clear();
					BasePart placed = constructionUI.SetPartAt(x, y, part, true);
					sample.Append("# place ").Append(Name(id)).Append(" at ").Append(Integer(x)).Append(',').Append(Integer(y))
						.Append(": placed ").Append(placed != null ? Name(placed.Id) : "none")
						.Append(", events ").Append(List(s_events)).Append('\n');
					AppendContraption(sample, manager.ContraptionProto);
					sample.Append("used: ").Append(List(constructionUI.PartDescriptors.Select(entry => Name(entry.part.Id) + "=" + Integer(entry.useCount)))).Append('\n');
				}
				s_events.Clear();
				constructionUI.ClearContraption();
				yield return null;
				sample.Append("# cleared: events ").Append(List(s_events))
					.Append(", used ").Append(List(constructionUI.PartDescriptors.Select(entry => Name(entry.part.Id) + "=" + Integer(entry.useCount)))).Append('\n');
			}

			private static void AppendContraption(StringBuilder sample, Contraption contraption)
			{
				sample.Append("parts: ").Append(List(contraption.Parts.Select(part =>
					Name(part.Id) + "@" + Integer(part.m_coordX) + "," + Integer(part.m_coordY) + "/" + part.m_gridRotation
					+ (part.enclosedPart ? "[" + Name(part.enclosedPart.Id) + "]" : string.Empty)))).Append('\n');
			}

			// AddUnlockedPart once for every part; the descriptors it raised and
			// the events it sent.
			private static void RecordUnlockedParts(StringBuilder sample)
			{
				ConstructionUI constructionUI = WPFMonoBehaviour.levelManager.ConstructionUI;
				sample.Append("## AddUnlockedPart on 1-1: ID events, then the build menu\n");
				foreach (ResourceId part in Parts())
				{
					s_events.Clear();
					CallPart(constructionUI, s_addUnlockedPart, part, 1);
					sample.Append(Name(part)).Append(' ').Append(List(s_events)).Append('\n');
				}
				AppendDescriptors(sample, "build menu after AddUnlockedPart", constructionUI.PartDescriptors);
			}

			// A shipped blueprint placed part by part on 1-1, as the contraption
			// sample does, and started: the flight menu's gadget buttons in their
			// sorted order and the button each hotkey drives, in the frame the
			// menu opens.
			private static IEnumerator RecordFlight(StringBuilder sample, string path)
			{
				LevelManager manager = WPFMonoBehaviour.levelManager;
				if (manager.gameState != LevelManager.GameState.Building)
				{
					manager.SetGameState(LevelManager.GameState.Building);
					yield return null;
				}
				manager.ConstructionUI.ClearContraption();
				yield return null;
				TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
				Require(asset != null, "Missing blueprint " + path);
				ContraptionDataset blueprint = WPFPrefs.LoadContraptionDataset(asset);
				foreach (ContraptionDataset.ContraptionDatasetUnit unit in blueprint.ContraptionDatasetList)
				{
					GameObject prefab = WPFMonoBehaviour.gameData.GetPart(LegacyPartIds.ToId(unit.partType));
					Require(prefab != null, "GameData has no prefab for part " + Integer(unit.partType) + " in " + path);
					manager.BuildPart(unit, prefab.GetComponent<BasePart>());
				}
				yield return null;

				ReplayFixture.AttemptSeed = AttemptSeed;
				UnityEngine.Random.InitState(GlobalSeed);
				manager.SetGameState(LevelManager.GameState.Running);
				Require(manager.gameState == LevelManager.GameState.Running, "Level 1-1 did not start running: " + manager.gameState);
				InGameFlightMenu flightMenu = manager.InGameGUI.FlightMenu;
				sample.Append("## flight with ").Append(path).Append(": menu active ").Append(flightMenu.gameObject.activeInHierarchy).Append('\n');
				sample.Append("# gadget buttons in order: name ID direction tier enabled placement active\n");
				foreach (GadgetButton button in flightMenu.ButtonList.Buttons)
				{
					sample.Append(button.name).Append(' ').Append(Name(ToId(s_gadgetPart.GetValue(button))))
						.Append(' ').Append(button.m_direction).Append(' ').Append(button.m_partTier)
						.Append(' ').Append(button.Enabled).Append(' ').Append(Number(button.PlacementOrder))
						.Append(' ').Append(button.gameObject.activeInHierarchy).Append('\n');
				}
				var hotkeys = new[] { KeyCode.Space, KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5 };
				sample.Append("# hotkeys: ").Append(List(hotkeys.Select(key =>
				{
					var button = (GadgetButton)s_buttonForHotkey.Invoke(flightMenu.ButtonList, new object[] { key });
					return key + "=" + (button != null ? button.name : "none");
				}))).Append('\n');
				manager.SetGameState(LevelManager.GameState.Building);
				yield return null;
			}

			// The parts the rotation tutorial (on 1-1, 2-28 and 2-29 among others)
			// waits for, in its order, from an instance placed on 1-1.
			private static IEnumerator RecordRotationTutorial(StringBuilder sample)
			{
				var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/RotationTutorial.prefab");
				Require(prefab != null, "Missing Assets/Prefab/RotationTutorial.prefab");
				GameObject instance = UnityEngine.Object.Instantiate(prefab);
				yield return null;
				RotationTutorial tutorial = instance.GetComponent<RotationTutorial>();
				sample.Append("## rotation tutorial parts: ").Append(PartList(s_tutorialParts.GetValue(tutorial))).Append('\n');
				foreach (FieldInfo field in s_tutorialObjects)
				{
					if (field != null && field.GetValue(tutorial) is GameObject created && created != null)
					{
						UnityEngine.Object.Destroy(created);
					}
				}
				UnityEngine.Object.Destroy(instance);
				yield return null;
			}

			// The progress and settings entries about parts and skins, in their
			// enumeration order, which is the order they are saved in.
			private static void AppendSavedKeys(StringBuilder sample, string when)
			{
				foreach ((string name, object data) in new[] { ("progress", s_progressData.GetValue(null)), ("settings", s_settingsData.GetValue(null)) })
				{
					sample.Append("# ").Append(name).Append(" part keys ").Append(when).Append(": ");
					if (data == null)
					{
						sample.Append("not loaded\n");
						continue;
					}
					var entries = (IDictionary)s_settingsEntries.GetValue(data);
					var keys = new List<string>();
					foreach (DictionaryEntry entry in entries)
					{
						string key = (string)entry.Key;
						if (key.IndexOf("part", StringComparison.OrdinalIgnoreCase) >= 0 || key.StartsWith("LastUsed_", StringComparison.Ordinal)
							|| key.EndsWith("_isNew", StringComparison.Ordinal) || key.EndsWith("_isUsed", StringComparison.Ordinal) || key == ProgressKeys.SecretPumpkin)
						{
							keys.Add(key + "=" + Convert.ToString(entry.Value, CultureInfo.InvariantCulture));
						}
					}
					sample.Append(List(keys)).Append('\n');
				}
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
