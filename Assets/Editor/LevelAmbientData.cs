using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace RiseAndSwine.EditorTools
{
	/// <summary>
	/// The level definitions' ambient loops (<see cref="LevelDefinition.Ambient" />,
	/// phase H5 step 2b): the original rule that chose them, applied to every
	/// level's data, to write the definitions or to check them.
	/// </summary>
	/// <remarks>
	/// The original game chose a level's loop in LevelManager.OnDataLoaded by
	/// probing the loaded level for background object names (OriginalRule). This
	/// keeps that rule as the oracle: it reads every level's data with the game's
	/// own reader, in edit mode, as the level baker does (OpenScratchScene),
	/// applies the rule to what the reader built, and writes the result into the
	/// definitions (Write) or compares it with them (CheckStored, run by
	/// LevelAmbientTests). The rule reads the level data, so the oracle goes with
	/// the binary data when the baked levels replace it (the baked levels note,
	/// step (d)); from then on the definitions are the source.
	///
	/// Why the reader's scene gives the game's answer: GameObject.Find matches an
	/// active object of that exact name in any loaded scene. When OnDataLoaded
	/// runs, the level scene holds the level's records, LevelStub (or, in the
	/// replay harness, nothing else) and the singletons. Only the level selection
	/// scenes and the main menu, which are unloaded by then, have objects of the
	/// probed names; no code names an object so. What the level's code makes
	/// before the probe (PositionSerializer's copies of a background's children,
	/// for one) is named "&lt;name&gt;(Clone)", which no probed name is. Level data
	/// sets no GameObject's active state, so a record is active when its template
	/// is.
	/// </remarks>
	public static class LevelAmbientData
	{
		// The names the original rule probed for, in its order.
		internal static readonly string[] ProbedNames =
		{
			"Background_Jungle_01_SET",
			"Background_Plateau_01_SET",
			"Background_Cave_01_SET 1",
			"Background_Night_01_SET 1",
			"Background_Forest_01_SET 1",
			"Background_Halloween",
			"Background_MM_01_SET",
			"Background_MM_Temple_01_SET_01",
		};

		// LevelManager.OnDataLoaded before H5 2b, branch for branch: Jungle and
		// Plateau win over the dark level flag, which wins over the rest. A level
		// with none of the names and no flag played no ambient sound (all of
		// episode 6, whose backgrounds are records named "BackgroundObject").
		internal static LevelAmbient OriginalRule(Func<string, bool> find, bool darkLevel)
		{
			if (find("Background_Jungle_01_SET"))
			{
				return LevelAmbient.Jungle;
			}
			if (find("Background_Plateau_01_SET"))
			{
				return LevelAmbient.Plateau;
			}
			if (darkLevel || find("Background_Cave_01_SET 1"))
			{
				return LevelAmbient.Cave;
			}
			if (find("Background_Night_01_SET 1"))
			{
				return LevelAmbient.Night;
			}
			if (find("Background_Forest_01_SET 1"))
			{
				return LevelAmbient.Morning;
			}
			if (find("Background_Halloween"))
			{
				return LevelAmbient.Halloween;
			}
			if (find("Background_MM_01_SET"))
			{
				return LevelAmbient.Maya;
			}
			if (find("Background_MM_Temple_01_SET_01"))
			{
				return LevelAmbient.Maya;
			}
			return LevelAmbient.None;
		}

		private const string AmbientField = "m_ambient";

		/// <summary>What the original rule picks for one level, and what it saw.</summary>
		public sealed class Result
		{
			public LevelDefinition Level;
			public string Path;
			public LevelAmbient Ambient;
			public bool DarkLevel;
			public string Found;
			public string Problem;
		}

		// Every level definition asset, with what the original rule picks for it.
		public static List<Result> Evaluate()
		{
			List<Result> results = new List<Result>();
			Scene previousActive = SceneManager.GetActiveScene();
			Scene scene = OpenScratchScene(out bool opened);
			try
			{
				SceneManager.SetActiveScene(scene);
				foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(LevelDefinition)))
				{
					string path = AssetDatabase.GUIDToAssetPath(guid);
					LevelDefinition level = AssetDatabase.LoadAssetAtPath<LevelDefinition>(path);
					Result result = new Result { Level = level, Path = path };
					HashSet<GameObject> before = new HashSet<GameObject>(scene.GetRootGameObjects());
					try
					{
						Read(level, scene, before, result);
					}
					catch (Exception exception)
					{
						result.Problem = "reading it threw " + exception;
					}
					finally
					{
						foreach (GameObject root in scene.GetRootGameObjects())
						{
							if (!before.Contains(root))
							{
								Object.DestroyImmediate(root);
							}
						}
					}
					results.Add(result);
				}
			}
			finally
			{
				if (opened)
				{
					if (previousActive.IsValid())
					{
						SceneManager.SetActiveScene(previousActive);
					}
					EditorSceneManager.CloseScene(scene, true);
				}
			}
			results.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
			return results;
		}

		// One line per level: what the rule picks, what the definition has, and
		// what the rule saw; then the time it took.
		public static string DryRun()
		{
			Stopwatch watch = Stopwatch.StartNew();
			List<Result> results = Evaluate();
			StringBuilder text = new StringBuilder();
			foreach (Result result in results)
			{
				text.Append(result.Level != null ? result.Level.Id.ToString() : result.Path)
					.Append('\t').Append(result.Ambient)
					.Append("\tstored=").Append(result.Level != null ? result.Level.Ambient.ToString() : "-")
					.Append("\tdark=").Append(result.DarkLevel ? 1 : 0)
					.Append("\tfound=").Append(result.Found)
					.Append(result.Problem != null ? "\tPROBLEM: " + result.Problem : string.Empty)
					.Append('\n');
			}
			text.Append("Levels: ").Append(results.Count).Append(", problems: ").Append(results.Count(r => r.Problem != null))
				.Append(", by ambient: ").Append(string.Join(", ", results.GroupBy(r => r.Ambient).OrderBy(g => g.Key).Select(g => g.Key + " " + g.Count())))
				.Append(", ").Append(watch.ElapsedMilliseconds).Append(" ms\n");
			return text.ToString();
		}

		// Writes what the original rule picks into every definition, through
		// Unity's serialization; returns null, or why it wrote nothing.
		public static string Write()
		{
			List<Result> results = Evaluate();
			string problems = Problems(results, false);
			if (problems != null)
			{
				return problems;
			}
			foreach (Result result in results)
			{
				SerializedObject serialized = new SerializedObject(result.Level);
				SerializedProperty ambient = serialized.FindProperty(AmbientField);
				if (ambient == null)
				{
					return result.Path + " has no " + AmbientField + ".";
				}
				ambient.intValue = (int)result.Ambient;
				serialized.ApplyModifiedPropertiesWithoutUndo();
			}
			AssetDatabase.SaveAssets();
			return null;
		}

		// Null when every definition has what the original rule picks for its
		// level, or the levels that do not.
		public static string CheckStored()
		{
			return Problems(Evaluate(), true);
		}

		private static string Problems(List<Result> results, bool compareStored)
		{
			List<string> problems = new List<string>();
			if (results.Count == 0)
			{
				problems.Add("There is no level definition.");
			}
			foreach (Result result in results)
			{
				if (result.Problem != null)
				{
					problems.Add(result.Path + ": " + result.Problem);
				}
				else if (compareStored && result.Level.Ambient != result.Ambient)
				{
					problems.Add($"{result.Path}: the definition has {result.Level.Ambient}, but the original rule picks {result.Ambient} (dark level {result.DarkLevel}, found {result.Found}).");
				}
			}
			return problems.Count == 0 ? null : string.Join("\n", problems);
		}

		// Reads the level's data into the scene and applies the rule to the
		// root objects that were not there before.
		private static void Read(LevelDefinition level, Scene scene, HashSet<GameObject> before, Result result)
		{
			GameObject loaderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(level.Content);
			LevelLoader loader = loaderPrefab != null ? loaderPrefab.GetComponent<LevelLoader>() : null;
			if (loader == null)
			{
				result.Problem = "its content '" + level.Content + "' is not a level loader";
				return;
			}
			string dataPath = DataPath(loader);
			if (!File.Exists(dataPath))
			{
				result.Problem = "its level data '" + dataPath + "' is missing";
				return;
			}
			byte[] bytes = File.ReadAllBytes(dataPath);
			ReadSession session = new ReadSession(scene);
			List<string> errors = new List<string>();
			Application.LogCallback onLog = (message, stack, type) =>
			{
				if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
				{
					errors.Add(message);
				}
			};
			LevelLoader reader = Object.Instantiate(loaderPrefab).GetComponent<LevelLoader>();
			Application.logMessageReceived += onLog;
			try
			{
				reader.ReadForBake(bytes, session);
			}
			finally
			{
				Application.logMessageReceived -= onLog;
				Object.DestroyImmediate(reader.gameObject);
			}
			if (errors.Count > 0)
			{
				result.Problem = "the reader logged " + string.Join(" | ", errors);
				return;
			}
			GameObject[] roots = scene.GetRootGameObjects().Where(root => !before.Contains(root)).ToArray();
			LevelManager[] managers = roots.SelectMany(root => root.GetComponentsInChildren<LevelManager>(true)).ToArray();
			if (managers.Length != 1)
			{
				result.Problem = "the level has " + managers.Length + " LevelManagers, not one";
				return;
			}
			// Every active object by name, as GameObject.Find sees them.
			HashSet<string> active = new HashSet<string>(StringComparer.Ordinal);
			foreach (GameObject root in roots)
			{
				foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
				{
					if (session.ActiveInGame(transform))
					{
						active.Add(transform.gameObject.name);
					}
				}
			}
			result.DarkLevel = managers[0].IsDarkLevel;
			result.Found = string.Join(",", ProbedNames.Where(active.Contains));
			result.Ambient = OriginalRule(active.Contains, result.DarkLevel);
		}

		// Where BundleDataObject finds the level data in the Editor, as the level
		// baker reads it (LevelBaker.DataPath).
		private static string DataPath(LevelLoader loader)
		{
			return $"Assets/BundledAssets/{loader.LevelData.AssetBundle.ToLowerInvariant()}.unity3d/{loader.LevelData.AssetName}.bytes";
		}

		// The reader's copies of the templates, made inactive, as the level baker
		// makes them, so that no edit-mode script wakes on them; each remembers
		// whether the game's copy is active, which is its template's state.
		private sealed class ReadSession : LevelLoader.IBakeSession
		{
			private readonly GameObject m_holder;
			private readonly Dictionary<GameObject, bool> m_activeInGame = new Dictionary<GameObject, bool>();

			public ReadSession(Scene scene)
			{
				m_holder = new GameObject("LevelAmbientDataInactiveHolder");
				m_holder.SetActive(false);
				SceneManager.MoveGameObjectToScene(m_holder, scene);
			}

			public GameObject InstantiateTemplate(GameObject template, LevelLoader.DataType dataType)
			{
				GameObject instance = Object.Instantiate(template, m_holder.transform, false);
				m_activeInGame[instance] = instance.activeSelf;
				instance.SetActive(false);
				instance.transform.SetParent(null, false);
				return instance;
			}

			public void ParentRead(int record, GameObject obj, Vector3 position, int childCount)
			{
			}

			public void PrefabRead(int record, GameObject obj, GameObject template, LevelLoader.DataType dataType, Vector3 position, Vector3 euler, Vector3 localScale, int dataStart, int dataEnd, string unread)
			{
			}

			// Whether the object is active in the game's copy of the level: it and
			// every parent are, a copy counting as its template.
			public bool ActiveInGame(Transform transform)
			{
				if (transform.gameObject == m_holder)
				{
					return false;
				}
				for (Transform t = transform; t != null; t = t.parent)
				{
					bool active = m_activeInGame.TryGetValue(t.gameObject, out bool inGame) ? inGame : t.gameObject.activeSelf;
					if (!active)
					{
						return false;
					}
				}
				return true;
			}
		}

		// The reader creates objects in the active scene. An untitled one (a
		// batch Editor's, the test runner's) is read into and its new objects
		// destroyed again; next to a saved one, which the objects would make
		// dirty, a scratch scene is opened, as the level baker's is
		// (LevelBaker.OpenScratchScene). Opening a scene alone would unload the
		// definitions loaded meanwhile, so neither replaces the open scenes.
		private static Scene OpenScratchScene(out bool opened)
		{
			Scene active = SceneManager.GetActiveScene();
			opened = !string.IsNullOrEmpty(active.path);
			return opened ? EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive) : active;
		}
	}
}
