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
	/// The contraption sample of the resource IDs note (I2-5b): shipped
	/// blueprints that together hold every part with a prefab but Sandbag3,
	/// ObsoleteWheel and TimeBomb, and a small blueprint with those three,
	/// built and started on level 1-1. For every part of the table and None,
	/// it records what Contraption answers about it: on the blueprint the part
	/// counts and lookups, the parts at each cell by rotation and the joint
	/// directions; on the started contraption the contraption data it would
	/// save, the pig, the joints, the connected components, the one-shot,
	/// powered and pushable counts in their dictionaries' enumeration order,
	/// the gadget placements, every query the gadget buttons make, and what
	/// each ActivatePartType call changes, one part and direction after the
	/// other, all before any physics step; back on the blueprint, the
	/// rotation AutoAlign gives each part. Contraption's part arguments are
	/// the enum before I2-5b and a ResourceId after it, so every call goes
	/// through reflection and passes either. The test assembly cannot
	/// reference Assembly-CSharp, so it starts this runner through reflection
	/// and polls Finished/Failure.
	/// </summary>
	public static class ContraptionSampleTestSupport
	{
		private const float LoadTimeoutSeconds = 60f;
		private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
		private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

		// As BalloonSandbagSampleTestSupport.
		private const string TestInstallId = "a0b1c2d3e4f5a6b7c8d9e0f1a2b3c4d5";

		// Contraption.GameplayRandom and the global Random, seeded before each
		// start, so balloon offsets and anything the parts draw repeat.
		private const int AttemptSeed = 20181205;
		private const int GlobalSeed = 1205;

		private static readonly PropertyInfo s_enableAutoSave = typeof(GameProgress).GetProperty("EnableAutoSave", PrivateStatic);
		private static readonly FieldInfo s_progressData = typeof(GameProgress).GetField("m_data", PrivateStatic);
		private static readonly FieldInfo s_currentPlayer = typeof(GameProgress).GetField("m_currentPlayer", PrivateStatic);
		private static readonly MethodInfo s_saveNamespaces = typeof(WPFPrefs).GetMethod("SaveNamespaces", PrivateStatic);

		// Contraption's private state the sample reads.
		private static readonly FieldInfo s_pig = typeof(Contraption).GetField("m_pig", AnyInstance);
		private static readonly FieldInfo s_cameraTarget = typeof(Contraption).GetField("m_cameraTarget", AnyInstance);
		// The joint tables live in the ContraptionJoints that Contraption.m_joints holds.
		private static readonly FieldInfo s_joints = typeof(Contraption).GetField("m_joints", AnyInstance);
		private static readonly FieldInfo s_jointMap = typeof(ContraptionJoints).GetField("m_jointMap", AnyInstance);
		private static readonly FieldInfo s_connectedComponents = typeof(ContraptionJoints).GetField("m_connectedComponents", AnyInstance);
		private static readonly FieldInfo s_componentsConnectedByRope = typeof(ContraptionJoints).GetField("m_componentsConnectedByRope", AnyInstance);
		// The count tables live in the ContraptionPower that Contraption.m_power holds.
		private static readonly FieldInfo s_power = typeof(Contraption).GetField("m_power", AnyInstance);
		private static readonly (string Name, FieldInfo Field)[] s_countFields =
		{
			("m_oneShotPartAmount", typeof(ContraptionPower).GetField("m_oneShotPartAmount", AnyInstance)),
			("m_poweredPartAmount", typeof(ContraptionPower).GetField("m_poweredPartAmount", AnyInstance)),
			("m_pushablePartAmount", typeof(ContraptionPower).GetField("m_pushablePartAmount", AnyInstance)),
		};

		// The part enum (LegacyPartType), found without naming it. Before I2-5b Contraption takes it, and
		// its enum methods are the ones callers used, so they are preferred.
		private static readonly Type s_partEnum = typeof(LegacyPartIds.Row).GetProperty(nameof(LegacyPartIds.Row.LegacyType))?.PropertyType is { IsEnum: true } partEnum
			? partEnum
			: throw new InvalidOperationException("LegacyPartIds.Row.LegacyType is missing or not the part enum; update ContraptionSampleTestSupport");

		private static readonly MethodInfo s_hasPart = PartMethod(part => typeof(Contraption).GetMethod(nameof(Contraption.HasPart), new[] { part }));
		private static readonly MethodInfo s_hasPartOfTier = PartMethod(part => typeof(Contraption).GetMethod(nameof(Contraption.HasPart), new[] { part, typeof(BasePart.PartTier) }));
		private static readonly MethodInfo s_getPartCount = PartMethod(part => typeof(Contraption).GetMethod(nameof(Contraption.GetPartCount), new[] { part }));
		private static readonly MethodInfo s_findPart = PartMethod(part => typeof(Contraption).GetMethod(nameof(Contraption.FindPart), new[] { part }));
		private static readonly MethodInfo s_findPartOfType = PartMethod(part => typeof(Contraption).GetMethod(nameof(Contraption.FindPartOfType), new[] { part }));
		private static readonly MethodInfo s_isPartTypeAt = PartMethod(part => typeof(Contraption).GetMethod(nameof(Contraption.IsPartTypeAt), new[] { typeof(int), typeof(int), part, typeof(BasePart.GridRotation) }));
		private static readonly MethodInfo s_hasActiveParts = PartMethod(part => typeof(Contraption).GetMethod(nameof(Contraption.HasActiveParts), new[] { part, typeof(BasePart.Direction) }));
		private static readonly MethodInfo s_hasOneShotParts = PartMethod(part => typeof(Contraption).GetMethod(nameof(Contraption.HasOneShotParts), new[] { part, typeof(BasePart.Direction) }));
		private static readonly MethodInfo s_hasPoweredParts = PartMethod(part => typeof(Contraption).GetMethod(nameof(Contraption.HasPoweredParts), new[] { part, typeof(BasePart.Direction) }));
		private static readonly MethodInfo s_hasPushableParts = PartMethod(part => typeof(Contraption).GetMethod(nameof(Contraption.HasPushableParts), new[] { part, typeof(BasePart.Direction) }));
		private static readonly MethodInfo s_anyPartsEnabled = PartMethod(part => typeof(Contraption).GetMethod(nameof(Contraption.AnyPartsEnabled), new[] { part, typeof(BasePart.Direction) }));
		private static readonly MethodInfo s_anyPartsOfTierEnabled = PartMethod(part => typeof(Contraption).GetMethod(nameof(Contraption.AnyPartsEnabled), new[] { part, typeof(BasePart.PartTier), typeof(BasePart.Direction) }));
		private static readonly MethodInfo s_activatePartType = PartMethod(part => typeof(Contraption).GetMethod(nameof(Contraption.ActivatePartType), new[] { part, typeof(BasePart.Direction) }));

		// Shipped blueprints, chosen greedily to hold every part type any
		// blueprint holds, then one blueprint for the parts none holds.
		private static readonly string[] s_blueprints =
		{
			"Assets/TextAsset/scenario_15_contraption_01.bytes",
			"Assets/TextAsset/scenario_02_contraption_01.bytes",
			"Assets/TextAsset/episode_6_level_17_contraption_01.bytes",
			"Assets/TextAsset/test17_contraption.bytes",
			"Assets/TextAsset/episode_6_level_VI_contraption_01.bytes",
			"Assets/TextAsset/episode_6_level_8_contraption.bytes",
			"Assets/Resources/menucontraptions/flying_2xrotor_umbrella_tnt_king.bytes",
			"Assets/TextAsset/test41_contraption_01.bytes",
			"Assets/TextAsset/Level_36_contraption.bytes",
		};

		// Frames in a row with the pig in the second; ObsoleteWheel under the
		// first, TimeBomb on the third, Sandbag3 under the fourth.
		private static readonly (ResourceId Part, int X, int Y)[] s_extraBlueprint =
		{
			(PartIds.WoodenFrame, 0, 0),
			(PartIds.WoodenFrame, 1, 0),
			(PartIds.Pig, 1, 0),
			(PartIds.WoodenFrame, 2, 0),
			(PartIds.WoodenFrame, 3, 0),
			(PartIds.ObsoleteWheel, 0, -1),
			(PartIds.TimeBomb, 2, 1),
			(PartIds.Sandbag3, 3, -1),
		};

		// Without a domain reload, put back what the type initializer set. The
		// blueprints above read PartIds, so the reset is registered once this
		// type is initialized instead of initializing it when Play mode starts.
		static ContraptionSampleTestSupport()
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
			Require(new[] { s_hasPart, s_hasPartOfTier, s_getPartCount, s_findPart, s_findPartOfType, s_isPartTypeAt, s_hasActiveParts, s_hasOneShotParts, s_hasPoweredParts, s_hasPushableParts, s_anyPartsEnabled, s_anyPartsOfTierEnabled, s_activatePartType }.All(method => method != null),
				"A Contraption method the sample calls was not found with the part enum or a ResourceId; update ContraptionSampleTestSupport");
			Require(s_pig != null && s_cameraTarget != null && s_joints != null && s_power != null,
				"Contraption.m_pig, m_cameraTarget, m_joints or m_power was not found; update ContraptionSampleTestSupport");
			Require(s_jointMap != null && s_connectedComponents != null && s_componentsConnectedByRope != null,
				"ContraptionJoints.m_jointMap, m_connectedComponents or m_componentsConnectedByRope was not found; update ContraptionSampleTestSupport");
			foreach ((string name, FieldInfo field) in s_countFields)
			{
				Require(field != null, "ContraptionPower." + name + " was not found; update ContraptionSampleTestSupport");
			}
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
				var host = new GameObject("Contraption sample");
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

		// A part value Contraption holds, the enum or a ResourceId, as an ID.
		private static ResourceId ToId(object value)
		{
			if (value is ResourceId id)
			{
				return id;
			}
			Require(value != null && value.GetType().IsEnum, "A part value of Contraption is a " + (value == null ? "null" : value.GetType().Name) + "; update ContraptionSampleTestSupport");
			return LegacyPartIds.ToId(Convert.ToInt32(value, CultureInfo.InvariantCulture));
		}

		private static object PartArgument(Type parameter, ResourceId id)
		{
			if (parameter == typeof(ResourceId))
			{
				return id;
			}
			Require(parameter.IsEnum, "A part argument of Contraption is a " + parameter.Name + "; update ContraptionSampleTestSupport");
			return Enum.ToObject(parameter, LegacyInteger(id));
		}

		private static string Name(ResourceId id)
		{
			return id == ResourceId.None ? "none" : id.ToString();
		}

		private static MethodInfo PartMethod(Func<Type, MethodInfo> find)
		{
			return find(s_partEnum) ?? find(typeof(ResourceId));
		}

		// Calls method with part as its argument at partIndex, the enum or the
		// ID the method takes.
		private static object CallPart(Contraption contraption, MethodInfo method, int partIndex, ResourceId part, params object[] rest)
		{
			var arguments = new List<object>(rest);
			arguments.Insert(partIndex, PartArgument(method.GetParameters()[partIndex].ParameterType, part));
			return method.Invoke(contraption, arguments.ToArray());
		}

		private static object CallPart(Contraption contraption, MethodInfo method, ResourceId part, params object[] rest)
		{
			return CallPart(contraption, method, 0, part, rest);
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

		private static string Number(float value)
		{
			return value.ToString("R", CultureInfo.InvariantCulture);
		}

		private static string Vector(Vector3 value)
		{
			return Number(value.x) + "," + Number(value.y) + "," + Number(value.z);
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

				Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel("Episode1LevelSelection", 0);
				yield return WaitFor(() => { LevelPreviewWait.End(); return WPFMonoBehaviour.levelManager != null && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building; }, "the build screen of level 1-1", LoadTimeoutSeconds);

				var sample = new StringBuilder();
				foreach (string path in s_blueprints)
				{
					TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
					Require(asset != null, "Missing blueprint " + path);
					ContraptionDataset blueprint = WPFPrefs.LoadContraptionDataset(asset);
					Require(blueprint.ContraptionDatasetList.Count > 0, "Empty blueprint " + path);
					yield return Record(sample, path, blueprint);
				}
				var extra = new ContraptionDataset();
				foreach ((ResourceId part, int x, int y) in s_extraBlueprint)
				{
					extra.AddPart(x, y, LegacyInteger(part), 0, BasePart.GridRotation.Deg_0, false);
				}
				yield return Record(sample, "sandbag3, obsolete wheel and time bomb", extra);
				Sample = sample.ToString();
			}

			private static IEnumerator Record(StringBuilder sample, string label, ContraptionDataset blueprint)
			{
				LevelManager manager = WPFMonoBehaviour.levelManager;
				if (manager.gameState != LevelManager.GameState.Building)
				{
					manager.SetGameState(LevelManager.GameState.Building);
					yield return null;
				}
				manager.ConstructionUI.ClearContraption();
				yield return null;

				sample.Append("## ").Append(label).Append('\n');
				// Level 1-1 offers only frames and the pig, and BuildContraption skips
				// the parts a level does not offer; each part is placed directly from
				// its prefab with LevelManager.BuildPart.
				foreach (ContraptionDataset.ContraptionDatasetUnit unit in blueprint.ContraptionDatasetList)
				{
					ResourceId id = LegacyPartIds.ToId(unit.partType);
					GameObject prefab = WPFMonoBehaviour.gameData.GetPart(id);
					Require(prefab != null, "GameData has no prefab for " + Name(id) + " in " + label);
					manager.BuildPart(unit, prefab.GetComponent<BasePart>());
				}
				yield return null;
				// The started contraption copies the blueprint's parts, serialized
				// state included, and some of that state is only settled by the
				// blueprint's first physics step: Bellows.FixedUpdate clears the
				// m_enabled its prefab stores. Whether that step falls in the frame
				// above depends on frame timing, so wait for one explicitly, as a
				// player always has before pressing play.
				yield return new WaitForFixedUpdate();

				Contraption proto = manager.ContraptionProto;
				var built = new List<BasePart>(proto.Parts);
				sample.Append("# blueprint parts: index ID class x,y rotation flipped joint direction\n");
				for (int index = 0; index < built.Count; index++)
				{
					BasePart part = built[index];
					sample.Append(index.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(Name(part.Id))
						.Append(' ').Append(part.GetType().Name)
						.Append(' ').Append(Coordinates(part.m_coordX, part.m_coordY))
						.Append(' ').Append(part.m_gridRotation).Append(' ').Append(part.m_flipped)
						.Append(' ').Append(part.GetCustomJointConnectionDirection()).Append('\n');
				}
				sample.Append("# blueprint valid: ").Append(proto.ValidateContraption()).Append('\n');
				AppendPartQueries(sample, proto, built);
				AppendPartsAtCells(sample, proto, built);

				ReplayFixture.AttemptSeed = AttemptSeed;
				UnityEngine.Random.InitState(GlobalSeed);
				manager.SetGameState(LevelManager.GameState.Running);
				Require(manager.gameState == LevelManager.GameState.Running, "Level 1-1 did not start running: " + manager.gameState);
				Contraption running = manager.ContraptionRunning;
				var started = new List<BasePart>(running.Parts);
				AppendRunning(sample, running, started);
				AppendActivations(sample, running, started);

				manager.SetGameState(LevelManager.GameState.Building);
				yield return null;
				proto = manager.ContraptionProto;
				sample.Append("# AutoAlign: blueprint part index rotation\n");
				for (int index = 0; index < built.Count; index++)
				{
					BasePart part = built[index];
					if (!part)
					{
						sample.Append(index.ToString(CultureInfo.InvariantCulture)).Append(" gone\n");
						continue;
					}
					proto.AutoAlign(part);
					sample.Append(index.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(part.m_gridRotation).Append('\n');
				}
			}

			// HasPart, HasPart by tier, GetPartCount, FindPart and FindPartOfType
			// for every part, on the blueprint.
			private static void AppendPartQueries(StringBuilder sample, Contraption proto, List<BasePart> built)
			{
				var tiers = (BasePart.PartTier[])Enum.GetValues(typeof(BasePart.PartTier));
				sample.Append("# blueprint by part: ID HasPart tiers GetPartCount FindPart FindPartOfType\n");
				foreach (ResourceId part in Parts())
				{
					sample.Append(Name(part))
						.Append(' ').Append((bool)CallPart(proto, s_hasPart, part))
						.Append(' ').Append(List(tiers.Where(tier => (bool)CallPart(proto, s_hasPartOfTier, part, tier)).Select(tier => tier.ToString())))
						.Append(' ').Append(((int)CallPart(proto, s_getPartCount, part)).ToString(CultureInfo.InvariantCulture))
						.Append(' ').Append(Index(built, CallPart(proto, s_findPart, part)))
						.Append(' ').Append(Index(built, CallPart(proto, s_findPartOfType, part)))
						.Append('\n');
				}
			}

			// IsPartTypeAt for every occupied cell, part and rotation.
			private static void AppendPartsAtCells(StringBuilder sample, Contraption proto, List<BasePart> built)
			{
				var rotations = (BasePart.GridRotation[])Enum.GetValues(typeof(BasePart.GridRotation));
				var cells = built.Select(part => (part.m_coordX, part.m_coordY)).Distinct().OrderBy(cell => cell.m_coordX).ThenBy(cell => cell.m_coordY);
				sample.Append("# IsPartTypeAt: x,y ID@rotation\n");
				foreach ((int x, int y) in cells)
				{
					var matches = new List<string>();
					foreach (ResourceId part in Parts())
					{
						foreach (BasePart.GridRotation rotation in rotations)
						{
							if ((bool)CallPart(proto, s_isPartTypeAt, 2, part, x, y, rotation))
							{
								matches.Add(Name(part) + "@" + rotation);
							}
						}
					}
					sample.Append(Coordinates(x, y)).Append(' ').Append(List(matches)).Append('\n');
				}
			}

			private static void AppendRunning(StringBuilder sample, Contraption running, List<BasePart> started)
			{
				var serializer = new XmlSerializer(typeof(ContraptionDataset));
				using (var writer = new StringWriter(CultureInfo.InvariantCulture))
				{
					serializer.Serialize(writer, running.DataSet, (XmlSerializerNamespaces)s_saveNamespaces.Invoke(null, null));
					sample.Append("# contraption data\n").Append(writer.ToString().Replace("\r\n", "\n")).Append('\n');
				}

				sample.Append("# running parts: index ID class x,y\n");
				for (int index = 0; index < started.Count; index++)
				{
					BasePart part = started[index];
					sample.Append(index.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(Name(part.Id))
						.Append(' ').Append(part.GetType().Name)
						.Append(' ').Append(Coordinates(part.m_coordX, part.m_coordY)).Append('\n');
				}
				sample.Append("# pig, camera target: ").Append(Index(started, s_pig.GetValue(running)))
					.Append(' ').Append(Index(started, s_cameraTarget.GetValue(running))).Append('\n');

				object joints = s_joints.GetValue(running);
				sample.Append("# joints: part A, part B, joint\n");
				foreach (object connection in (IList)s_jointMap.GetValue(joints))
				{
					Type type = connection.GetType();
					var joint = (Joint)type.GetField("joint").GetValue(connection);
					sample.Append(Index(started, type.GetField("partA").GetValue(connection)))
						.Append(' ').Append(Index(started, type.GetField("partB").GetValue(connection)))
						.Append(' ').Append(joint ? joint.GetType().Name : "none").Append('\n');
				}

				sample.Append("# connected components: parts, engine, gearbox, motor wheels, engine power, power consumption\n");
				foreach (object component in (IList)s_connectedComponents.GetValue(joints))
				{
					Type type = component.GetType();
					var motorWheels = (IList)type.GetField("motorWheels").GetValue(component);
					sample.Append(((int)type.GetField("partCount").GetValue(component)).ToString(CultureInfo.InvariantCulture))
						.Append(' ').Append((bool)type.GetField("hasEngine").GetValue(component))
						.Append(' ').Append((bool)type.GetField("hasGearbox").GetValue(component))
						.Append(' ').Append(motorWheels == null ? "null" : motorWheels.Count.ToString(CultureInfo.InvariantCulture))
						.Append(' ').Append(Number((float)type.GetField("enginePower").GetValue(component)))
						.Append(' ').Append(Number((float)type.GetField("powerConsumption").GetValue(component)))
						.Append('\n');
				}
				var ropeComponents = (List<int>)s_componentsConnectedByRope.GetValue(joints);
				sample.Append("# components connected by rope: ").Append(List(ropeComponents.Select(component => component.ToString(CultureInfo.InvariantCulture)))).Append('\n');
				sample.Append("# connected to the pig: ").Append(List(Enumerable.Range(0, started.Count).Where(index => running.IsConnectedToPig(started[index])).Select(index => index.ToString(CultureInfo.InvariantCulture)))).Append('\n');
				Rect box = running.BoundingBox();
				sample.Append("# bounding box: ").Append(Number(box.xMin)).Append(',').Append(Number(box.yMin)).Append(',').Append(Number(box.xMax)).Append(',').Append(Number(box.yMax)).Append('\n');

				object power = s_power.GetValue(running);
				foreach ((string name, FieldInfo field) in s_countFields)
				{
					sample.Append("# ").Append(name).Append(" in enumeration order: ID counts by direction\n");
					var counts = (IDictionary)field.GetValue(power);
					foreach (DictionaryEntry entry in counts)
					{
						sample.Append(Name(ToId(entry.Key))).Append(' ')
							.Append(string.Join(",", ((int[])entry.Value).Select(count => count.ToString(CultureInfo.InvariantCulture)))).Append('\n');
					}
				}

				sample.Append("# gadget placements: ID direction count average position\n");
				foreach (Contraption.PartPlacementInfo placement in running.PartPlacements)
				{
					FieldInfo partField = typeof(Contraption.PartPlacementInfo).GetField("partId") ?? typeof(Contraption.PartPlacementInfo).GetField("partType");
					Require(partField != null, "Contraption.PartPlacementInfo has no partId or partType; update ContraptionSampleTestSupport");
					sample.Append(Name(ToId(partField.GetValue(placement))))
						.Append(' ').Append(placement.direction)
						.Append(' ').Append(placement.count.ToString(CultureInfo.InvariantCulture))
						.Append(' ').Append(Vector(placement.averagePosition)).Append('\n');
				}
				sample.Append("# engine powered part type count: ").Append(running.EnginePoweredPartTypeCount().ToString(CultureInfo.InvariantCulture)).Append('\n');

				var directions = (BasePart.Direction[])Enum.GetValues(typeof(BasePart.Direction));
				var tiers = (BasePart.PartTier[])Enum.GetValues(typeof(BasePart.PartTier));
				sample.Append("# gadget button queries by part: ID; HasActiveParts; HasOneShotParts; HasPoweredParts; HasPushableParts; AnyPartsEnabled; AnyPartsEnabled by tier\n");
				foreach (ResourceId part in Parts())
				{
					sample.Append(Name(part));
					foreach (MethodInfo query in new[] { s_hasActiveParts, s_hasOneShotParts, s_hasPoweredParts, s_hasPushableParts, s_anyPartsEnabled })
					{
						sample.Append("; ").Append(List(directions.Where(direction => (bool)CallPart(running, query, part, direction)).Select(direction => direction.ToString())));
					}
					var byTier = new List<string>();
					foreach (BasePart.PartTier tier in tiers)
					{
						foreach (BasePart.Direction direction in directions)
						{
							if ((bool)CallPart(running, s_anyPartsOfTierEnabled, part, tier, direction))
							{
								byTier.Add(tier + "/" + direction);
							}
						}
					}
					sample.Append("; ").Append(List(byTier)).Append('\n');
				}
			}

			// ActivatePartType for every part and direction in turn; after each
			// call, the started parts whose state changed: in the contraption or
			// not, enabled or not, a sandbag attached or not; and the entries of
			// the one-shot, powered and pushable counts that changed. Some parts
			// throw when touched before their Start has run (a rope has no line
			// renderer yet), which the game never does; the exception is part of
			// the sample, and the parts after the thrower stay untouched. A part
			// can change a count before it throws (Rope.Cut lowers the one-shot
			// count first), so the counts are compared after a throw too.
			private static void AppendActivations(StringBuilder sample, Contraption running, List<BasePart> started)
			{
				var directions = (BasePart.Direction[])Enum.GetValues(typeof(BasePart.Direction));
				sample.Append("# ActivatePartType: ID direction, then index before>after for each part that changed (p in the contraption, e enabled, a attached), then count field ID before>after for each count that changed\n");
				string[] state = States(running, started);
				Dictionary<string, string> counts = Counts(running);
				foreach (ResourceId part in Parts())
				{
					foreach (BasePart.Direction direction in directions)
					{
						string thrown = null;
						try
						{
							CallPart(running, s_activatePartType, part, direction);
						}
						catch (TargetInvocationException exception) when (exception.InnerException != null)
						{
							thrown = exception.InnerException.GetType().Name;
						}
						string[] next = States(running, started);
						var changes = Enumerable.Range(0, started.Count).Where(index => next[index] != state[index])
							.Select(index => index.ToString(CultureInfo.InvariantCulture) + " " + state[index] + ">" + next[index]).ToArray();
						Dictionary<string, string> nextCounts = Counts(running);
						var countChanges = nextCounts.Where(entry => !counts.TryGetValue(entry.Key, out string before) || before != entry.Value)
							.Select(entry => entry.Key + " " + (counts.TryGetValue(entry.Key, out string before) ? before : "none") + ">" + entry.Value).ToArray();
						if (changes.Length > 0 || thrown != null || countChanges.Length > 0)
						{
							sample.Append(Name(part)).Append(' ').Append(direction).Append(": ").Append(List(changes));
							if (thrown != null)
							{
								sample.Append(" threw ").Append(thrown);
							}
							if (countChanges.Length > 0)
							{
								sample.Append("; counts ").Append(string.Join(",", countChanges.Select(change => change.Replace(',', '/'))));
							}
							sample.Append('\n');
						}
						state = next;
						counts = nextCounts;
					}
				}
			}

			// Each entry of the three count dictionaries, keyed "field ID", in
			// their enumeration order; the value is the counts by direction.
			private static Dictionary<string, string> Counts(Contraption running)
			{
				var counts = new Dictionary<string, string>();
				object power = s_power.GetValue(running);
				foreach ((string name, FieldInfo field) in s_countFields)
				{
					foreach (DictionaryEntry entry in (IDictionary)field.GetValue(power))
					{
						counts.Add(name + " " + Name(ToId(entry.Key)), string.Join(",", ((int[])entry.Value).Select(count => count.ToString(CultureInfo.InvariantCulture))));
					}
				}
				return counts;
			}

			private static string[] States(Contraption running, List<BasePart> started)
			{
				var states = new string[started.Count];
				for (int index = 0; index < started.Count; index++)
				{
					BasePart part = started[index];
					if (!part)
					{
						states[index] = "gone";
						continue;
					}
					var state = new StringBuilder();
					state.Append(running.Parts.Contains(part) ? 'p' : '-');
					state.Append(part.IsEnabled() ? 'e' : '-');
					if (part is Sandbag sandbag)
					{
						state.Append(sandbag.IsAttached() ? 'a' : '-');
					}
					states[index] = state.ToString();
				}
				return states;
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
