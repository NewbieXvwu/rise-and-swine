using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using RiseAndSwine.Cameras;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Bakes a level's binary data into a level prefab (BakedLevel), the format
// that replaces it (docs/architecture/modding.md, I3).
//
// The baker does not reimplement the level format. It runs the game's own
// reader, LevelLoader and ObjectDeserializer, in edit mode in a scratch scene,
// through LevelLoader.IBakeSession, and saves what that reader builds:
//
// - Every record of the data becomes a row of BakedLevel's table, in the
//   reader's order, with what BakedLevelLoader needs to make it as the reader
//   does.
// - A record with prefab overrides also becomes a nested instance of its
//   template prefab below the prefab's root, with the level's values as
//   prefab overrides, so references resolve to the same assets and later
//   changes to a template reach the level as they reach the binary loader's
//   copies. The instance is kept inactive while it is read, so no Awake or
//   OnEnable runs in the bake: what is saved is the template plus the level's
//   values, which the game's initializers then see once. The engine values
//   the data sets and the place the reader gives the record go back to the
//   template's before saving: BakedLevelLoader wakes a copy where and as the
//   binary loader's copy of the template woke and sets them after, in the
//   data's order. The instance keeps only the overrides the level needs: the
//   values the data sets on its MonoBehaviours, and the root's name and place
//   that every nested instance overrides. The groups are saved too, as the
//   level has them.
// - A record without prefab overrides is a row only: BakedLevelLoader makes
//   it with LevelLoader's own code, as from the binary data. A terrain
//   record's section of the level data (meshes, colour, textures by index,
//   control texture) is copied unchanged into <level>_terrain.bytes, which
//   LevelLoader reads with the code it reads the binary data with. Saved as
//   Unity meshes, materials and textures, the same terrain takes about eight
//   times the bytes.
//
// For every record with prefab overrides it also keeps the engine values the
// data sets, in its order, so BakedLevelLoader can put the copy through the
// binary loader's steps (see BakedLevelLoader).
//
// The bake reads copies only and fails if any source asset ends up modified.
// Its report (<level>.bake.md next to the prefab) accounts for every record
// and every name the data sets, including the override text the reader never
// reaches (the game never applies it either). The bake fails on anything a
// prefab cannot hold or BakedLevelLoader cannot repeat: a value that is not
// serialized or does not survive saving and loading the prefab, an engine
// value it cannot set again or give back its template's value, a component
// the data adds that must not wake with its record, a reference between
// records, an object built at run time on a record with prefab overrides, or
// anything the reader logs (a value or block it does not read, a name that
// matches nothing). A failed bake puts back the files it wrote and leaves the
// loader as it was; its report goes to Library/LevelBake.
//
// Rebaking an unchanged level writes the same bytes: the prefab's objects get
// file IDs derived from their records (StableFileIds) instead of Unity's
// random ones, and everything else is written from the data alone. Every
// level is baked (BakeAll) into Assets/LevelBaked/<its loader's folder>;
// LevelBakeTests rebakes them and fails on any byte that differs, so a
// change to a level's data, a template or the baker comes with its rebake.
public static class LevelBaker
{
	public const string OutputRoot = "Assets/LevelBaked";

	// The files a change to which can change what BakeAll writes, for
	// tools/ci/affected.py (see WriteInputs). BakeAll writes it.
	public const string InputsPath = "tools/ci/level-bake-inputs.txt";

	// The pilot: the level with the most terrain, the one whose objects finish
	// their setup in OnDataLoaded most (bridges, hinge doors and their pressure
	// button, a collectable, fans) and a race level; then a dark level with a
	// LitArea and hinge joints, the wind level whose WindArea children have
	// rotations the Transform setter changes, and the dark sandbox (spring
	// joint ropes, floating star boxes with such a rotation, no blueprint).
	public static readonly string[] PilotLoaders =
	{
		"Assets/Resources/levels/episode_6/episode_6_level_iii_loader.prefab",
		"Assets/Resources/levels/episode_6/episode_6_level_24_loader.prefab",
		"Assets/Resources/levels/episode_race/level_race_02_loader.prefab",
		"Assets/Resources/levels/episode_6/episode_6_level_17_loader.prefab",
		"Assets/Resources/levels/episode_3/level_01_loader.prefab",
		"Assets/Resources/levels/episode_6_sandbox/episode_6_dark sandbox_loader.prefab",
	};

	// The folder a level's bake goes to: its loader's folder name under
	// OutputRoot (Assets/Resources/levels/episode_6/x_loader.prefab bakes to
	// Assets/LevelBaked/episode_6/x.prefab).
	public static string OutputFolder(string loaderPath) =>
		OutputRoot + "/" + Path.GetFileName(Path.GetDirectoryName(loaderPath));

	// Every level loader prefab, in path order.
	public static string[] AllLoaders() =>
		AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Resources/levels" })
			.Select(AssetDatabase.GUIDToAssetPath)
			.Where(path => path.EndsWith("_loader.prefab", StringComparison.Ordinal))
			.Where(path =>
			{
				GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				return prefab != null && prefab.GetComponent<LevelLoader>() != null;
			})
			.Distinct()
			.OrderBy(path => path, StringComparer.Ordinal)
			.ToArray();

	// unity command script eval 'return LevelBaker.BakePilot();'
	public static string BakePilot()
	{
		RequireScratchableScene();
		var lines = new List<string>();
		foreach (string loader in PilotLoaders)
		{
			LevelBakeReport report = Bake(loader, OutputFolder(loader));
			lines.Add(report.Summary);
		}
		return string.Join("\n", lines);
	}

	// Bakes every level, deletes the baked files of levels that no longer
	// exist and writes the input list (InputsPath). About 100 seconds.
	// unity command script eval 'return LevelBaker.BakeAll();' --timeout 1800
	public static string BakeAll()
	{
		RequireScratchableScene();
		string[] loaders = AllLoaders();
		var lines = new List<string>();
		var written = new HashSet<string>(StringComparer.Ordinal);
		foreach (string loader in loaders)
		{
			LevelBakeReport report = Bake(loader, OutputFolder(loader));
			lines.Add(report.Summary);
			written.UnionWith(OutputFiles(loader));
		}
		foreach (string file in OutputRootFiles().Where(file => !file.EndsWith(".meta", StringComparison.Ordinal) && !written.Contains(file)))
		{
			lines.Add("Deleted " + file + ": no level loader bakes it any more.");
			AssetDatabase.DeleteAsset(file);
		}
		foreach (string folder in Directory.GetDirectories(OutputRoot).Select(path => path.Replace('\\', '/')).Where(path => !Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Any()))
		{
			AssetDatabase.DeleteAsset(folder);
		}
		WriteInputs(loaders);
		return string.Join("\n", lines);
	}

	// The loader folders whose levels load from their baked levels
	// (m_dataSource Baked); every other level loads its binary data. Units
	// switch one pull request at a time, each with its evidence (the baked
	// levels note, I3): add the unit's folders here and run
	// ApplyDataSources(). The baker itself never writes m_dataSource, so a
	// rebake never switches a level back.
	public static readonly string[] BakedFolders =
	{
		"episode_1",
		"episode_1_cave",
		"episode_2",
		"episode_2_cave",
		"episode_3",
		"episode_3_cave",
		"episode_4",
		"episode_4_cave",
		"episode_5",
		"episode_5_cave",
		"episode_race",
		"episode_6",
		"episode_1_sandbox",
		"episode_2_sandbox",
		"episode_4_sandbox",
		"episode_6_sandbox",
		"episode_mm",
	};

	// Sets every loader's m_dataSource to what BakedFolders says, through
	// Unity's serialization, and returns the loaders it changed.
	// unity command script eval 'return LevelBaker.ApplyDataSources();'
	public static string ApplyDataSources()
	{
		var changed = new List<string>();
		foreach (string path in AllLoaders())
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			var serialized = new SerializedObject(prefab.GetComponent<LevelLoader>());
			SerializedProperty source = serialized.FindProperty("m_dataSource");
			Require(source != null, path + " has no serialized m_dataSource.");
			int wanted = (int)DataSourceFor(path);
			if (source.intValue == wanted)
			{
				continue;
			}
			source.intValue = wanted;
			serialized.ApplyModifiedPropertiesWithoutUndo();
			AssetDatabase.SaveAssetIfDirty(prefab);
			changed.Add(path + ": " + (LevelLoader.DataSource)wanted);
		}
		return changed.Count == 0 ? "Every loader already selects its source." : string.Join("\n", changed);
	}

	// Null when every loader selects the source BakedFolders gives it,
	// otherwise each one that does not. LevelBakeTests runs it.
	public static string CheckDataSources()
	{
		var problems = new List<string>();
		var badFolders = new List<string>();
		string[] loaders = AllLoaders();
		foreach (string path in loaders)
		{
			var serialized = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<LevelLoader>());
			SerializedProperty source = serialized.FindProperty("m_dataSource");
			LevelLoader.DataSource wanted = DataSourceFor(path);
			if (source == null || source.intValue != (int)wanted)
			{
				problems.Add(path + " selects " + (source == null ? "nothing" : ((LevelLoader.DataSource)source.intValue).ToString()) + ", not " + wanted + ".");
			}
		}
		foreach (string folder in BakedFolders.Where(folder => !loaders.Any(path => LoaderFolder(path) == folder)))
		{
			badFolders.Add("LevelBaker.BakedFolders names " + folder + ", which has no level loader: correct the list.");
		}
		if (problems.Count != 0)
		{
			badFolders.Add("Run LevelBaker.ApplyDataSources():\n" + string.Join("\n", problems));
		}
		return badFolders.Count == 0 ? null : string.Join("\n", badFolders);
	}

	private static LevelLoader.DataSource DataSourceFor(string loaderPath) =>
		BakedFolders.Contains(LoaderFolder(loaderPath)) ? LevelLoader.DataSource.Baked : LevelLoader.DataSource.Bytes;

	// "Assets/Resources/levels/episode_1/level_05_loader.prefab" → "episode_1".
	private static string LoaderFolder(string loaderPath) => Path.GetFileName(Path.GetDirectoryName(loaderPath));

	// The files a level's bake writes (those that exist), with their .meta.
	private static IEnumerable<string> OutputFiles(string loaderPath)
	{
		string folder = OutputFolder(loaderPath);
		string level = LevelName(loaderPath);
		foreach (string path in new[] { $"{folder}/{level}.prefab", $"{folder}/{level}_terrain.bytes", $"{folder}/{level}.bake.md" })
		{
			if (File.Exists(path))
			{
				yield return path;
				yield return path + ".meta";
			}
		}
	}

	private static List<string> OutputRootFiles() =>
		Directory.Exists(OutputRoot)
			? Directory.GetFiles(OutputRoot, "*", SearchOption.AllDirectories).Select(path => path.Replace('\\', '/')).ToList()
			: new List<string>();

	// Rebakes the pilot twice and compares every file the bakes write (and the
	// loaders they point at their bakes) with what was there before, and the
	// second bake with the first; puts the files back as they were and returns
	// what differed, or null. A difference from before is a stale bake (rebake
	// with BakeAll()); one between the two bakes is a baker that is not
	// deterministic. LevelBakeTests runs it.
	public static string CheckRebake()
	{
		return CheckRebake(PilotFiles, () => BakePilot(), twice: true);
	}

	// Rebakes every level and compares every file BakeAll writes (the baked
	// levels, the loaders that point at them and the input list) with what
	// was there before; puts the files back and returns what differed, or
	// null. LevelBakeTests runs it on pull requests that change what the
	// baker reads (tools/ci/affected.py level-bake): about two minutes.
	public static string CheckRebakeAll()
	{
		return CheckRebake(AllFiles, () => BakeAll(), twice: false);
	}

	private static string CheckRebake(Func<Dictionary<string, byte[]>> files, Action bake, bool twice)
	{
		try
		{
			RequireScratchableScene();
		}
		catch (InvalidOperationException e)
		{
			return e.Message;
		}
		Dictionary<string, byte[]> before = files();
		try
		{
			bake();
			Dictionary<string, byte[]> first = files();
			var problems = new List<string>();
			foreach (string path in Changed(before, first))
			{
				problems.Add($"{path} is not what the baker writes now: rebake with LevelBaker.BakeAll().\n{Differences(before, first, path)}");
			}
			if (twice)
			{
				bake();
				Dictionary<string, byte[]> second = files();
				foreach (string path in Changed(first, second))
				{
					problems.Add($"{path} changed between two bakes of the same data: the baker is not deterministic.\n{Differences(first, second, path)}");
				}
			}
			return problems.Count == 0 ? null : string.Join("\n", problems);
		}
		finally
		{
			Dictionary<string, byte[]> after = files();
			var restored = new List<string>();
			foreach (string path in Changed(before, after))
			{
				if (before.TryGetValue(path, out byte[] bytes))
				{
					Directory.CreateDirectory(Path.GetDirectoryName(path));
					File.WriteAllBytes(path, bytes);
					restored.Add(path.EndsWith(".meta", StringComparison.Ordinal) ? path.Substring(0, path.Length - ".meta".Length) : path);
				}
				else
				{
					File.Delete(path);
				}
			}
			// A folder the bake created goes with its .meta.
			foreach (string folder in Directory.Exists(OutputRoot) ? Directory.GetDirectories(OutputRoot, "*", SearchOption.AllDirectories).OrderByDescending(f => f.Length) : Enumerable.Empty<string>())
			{
				if (!Directory.EnumerateFileSystemEntries(folder).Any())
				{
					Directory.Delete(folder);
				}
			}
			AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
			// Refresh can take a file written back at the size and time it had
			// for unchanged, and keeps what Unity holds only in memory; reading
			// each one again drops both.
			foreach (string path in restored.Distinct().Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) && File.Exists(path)))
			{
				AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
			}
		}
	}

	// The files the pilot bake writes: the pilot levels' baked files and
	// their loaders.
	private static Dictionary<string, byte[]> PilotFiles()
	{
		return Read(PilotLoaders.SelectMany(OutputFiles).Concat(PilotLoaders));
	}

	// The files BakeAll writes: everything below OutputRoot, the loaders and
	// the input list.
	private static Dictionary<string, byte[]> AllFiles()
	{
		var paths = OutputRootFiles().Concat(AllLoaders());
		return Read(File.Exists(InputsPath) ? paths.Append(InputsPath) : paths);
	}

	private static Dictionary<string, byte[]> Read(IEnumerable<string> paths)
	{
		var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
		foreach (string path in paths)
		{
			files[path] = File.ReadAllBytes(path);
		}
		return files;
	}

	// The files whose changes can change what BakeAll writes, sorted, for
	// tools/ci/affected.py: every loader, its level data, its templates with
	// the prefabs they nest or derive from, and the scripts on all of them (a
	// renamed field moves an override). Assets the templates only refer to are
	// not inputs: the baked level refers to them the same way. The baker's
	// and the loaders' own code are listed in affected.py.
	private static void WriteInputs(string[] loaders)
	{
		var inputs = new SortedSet<string>(StringComparer.Ordinal);
		foreach (string loaderPath in loaders)
		{
			inputs.Add(loaderPath);
			LevelLoader loader = AssetDatabase.LoadAssetAtPath<GameObject>(loaderPath).GetComponent<LevelLoader>();
			inputs.Add(DataPath(loader));
			foreach (GameObject template in loader.Prefabs.Where(template => template != null))
			{
				AddPrefabInputs(AssetDatabase.GetAssetPath(template), inputs);
			}
		}
		// A component the level data adds is saved whole.
		foreach (MonoScript script in MonoImporter.GetAllRuntimeMonoScripts().Where(script => Session.AddedComponentsThatMayWakeWithTheRecord.Contains(script.GetClass())))
		{
			inputs.Add(AssetDatabase.GetAssetPath(script));
		}
		File.WriteAllText(InputsPath,
			"# Written by LevelBaker.BakeAll() (Assets/Editor/LevelBake/LevelBaker.cs); do not edit.\n" +
			"# The files a change to which can change the baked levels; tools/ci/affected.py reads it.\n" +
			string.Concat(inputs.Select(input => input + "\n")),
			new System.Text.UTF8Encoding(false));
	}

	private static IEnumerable<string> Changed(Dictionary<string, byte[]> a, Dictionary<string, byte[]> b) =>
		a.Keys.Union(b.Keys).OrderBy(path => path, StringComparer.Ordinal)
			.Where(path => !a.TryGetValue(path, out byte[] x) || !b.TryGetValue(path, out byte[] y) || !x.AsSpan().SequenceEqual(y));

	// The lines where a file differs between a and b, so a failure on a
	// machine whose bake cannot be looked at afterwards (a CI runner; the
	// check puts the files back) still says what changed. Lines are paired by
	// number, which shows a changed value; after a line was added or removed
	// only the first difference means much. Binary files (the terrain data)
	// are compared by byte: decoded as text, two different invalid bytes both
	// become the replacement character and the difference would vanish.
	private static string Differences(Dictionary<string, byte[]> a, Dictionary<string, byte[]> b, string path)
	{
		const int shown = 6;
		if (!a.TryGetValue(path, out byte[] x) || !b.TryGetValue(path, out byte[] y))
		{
			return a.ContainsKey(path) ? "  (the bake no longer writes it)" : "  (a file the bake did not write before)";
		}
		if (!IsText(path, x) || !IsText(path, y))
		{
			return ByteDifferences(x, y, shown);
		}
		string[] before = Encoding.UTF8.GetString(x).Split('\n');
		string[] after = Encoding.UTF8.GetString(y).Split('\n');
		var text = new StringBuilder();
		int differing = 0;
		for (int line = 0; line < Math.Max(before.Length, after.Length); line++)
		{
			string removed = line < before.Length ? before[line].TrimEnd('\r') : "(no line)";
			string added = line < after.Length ? after[line].TrimEnd('\r') : "(no line)";
			if (removed != added && differing++ < shown)
			{
				text.Append($"  line {line + 1}:\n  - {removed}\n  + {added}\n");
			}
		}
		text.Append($"  {differing} lines differ ({before.Length} lines before, {after.Length} now).");
		return text.ToString();
	}

	private static readonly UTF8Encoding s_strictUtf8 = new UTF8Encoding(false, true);

	// Text a line diff can show: not a .bytes file, valid UTF-8, no NUL.
	private static bool IsText(string path, byte[] contents)
	{
		if (path.EndsWith(".bytes", StringComparison.OrdinalIgnoreCase) || Array.IndexOf(contents, (byte)0) >= 0)
		{
			return false;
		}
		try
		{
			s_strictUtf8.GetString(contents);
			return true;
		}
		catch (DecoderFallbackException)
		{
			return false;
		}
	}

	// The first offsets where two binary files differ, with the bytes there.
	private static string ByteDifferences(byte[] before, byte[] after, int shown)
	{
		var text = new StringBuilder();
		int differing = 0;
		int common = Math.Min(before.Length, after.Length);
		for (int offset = 0; offset < common; offset++)
		{
			if (before[offset] != after[offset] && differing++ < shown)
			{
				text.Append($"  byte {offset}: {before[offset]:x2} → {after[offset]:x2}\n");
			}
		}
		text.Append($"  {differing} of the first {common} bytes differ ({before.Length} bytes before, {after.Length} now).");
		return text.ToString();
	}

	// Bakes the level of the loader prefab at loaderPath into outputFolder
	// and, unless told not to, points the loader at the result.
	public static LevelBakeReport Bake(string loaderPath, string outputFolder, bool setLoaderReference = true)
	{
		GameObject loaderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(loaderPath);
		LevelLoader loader = loaderPrefab != null ? loaderPrefab.GetComponent<LevelLoader>() : null;
		Require(loader != null, $"{loaderPath} is not a level loader prefab.");
		string dataPath = DataPath(loader);
		TextAsset data = AssetDatabase.LoadAssetAtPath<TextAsset>(dataPath);
		Require(data != null, $"{loaderPath} names level data {dataPath}, which does not exist.");

		string levelName = LevelName(loaderPath);
		string prefabPath = $"{outputFolder}/{levelName}.prefab";
		string terrainPath = $"{outputFolder}/{levelName}_terrain.bytes";
		string reportPath = Path.ChangeExtension(prefabPath, ".bake.md");
		var report = new LevelBakeReport(levelName, loaderPath, dataPath, prefabPath);

		List<Object> sources = SourceAssets(loaderPrefab, loader);
		Require(sources.All(source => !EditorUtility.IsDirty(source)), "A source asset of " + loaderPath + " has unsaved changes; save or revert them before baking.");

		// A bake keeps what it wrote only when it is verified: a bake that fails
		// or throws puts the prefab, the terrain data, the report and the loader
		// back as they were (the loader is written last, but may be left half
		// written or modified in memory by a throw while it is), and deletes the
		// folders it created.
		Dictionary<string, byte[]> previous = Snapshot(prefabPath, terrainPath, reportPath, loaderPath);
		var createdFolders = new List<string>();
		bool kept = false;
		try
		{
			EnsureFolder(outputFolder, createdFolders);
			BakeInto(loaderPrefab, loader, data.bytes, levelName, prefabPath, terrainPath, report);
			foreach (Object source in sources)
			{
				if (source != null && EditorUtility.IsDirty(source))
				{
					report.Fail("The bake modified the source asset " + AssetDatabase.GetAssetPath(source) + " (" + source.name + ").");
				}
			}
			EditorUtility.UnloadUnusedAssetsImmediate();
			if (report.Failures.Count == 0)
			{
				report.Write(reportPath);
				AssetDatabase.ImportAsset(reportPath);
				if (setLoaderReference)
				{
					SetBakedLevelReference(loaderPath, prefabPath);
				}
				kept = true;
			}
		}
		finally
		{
			if (!kept)
			{
				Restore(previous, prefabPath, terrainPath, reportPath, loaderPath);
				for (int i = createdFolders.Count - 1; i >= 0; i--)
				{
					AssetDatabase.DeleteAsset(createdFolders[i]);
				}
			}
		}
		if (!kept)
		{
			string failed = Path.Combine("Library", "LevelBake", Path.GetFileName(reportPath));
			Directory.CreateDirectory(Path.GetDirectoryName(failed));
			report.Write(failed);
			throw new InvalidOperationException("LevelBaker: " + report.Summary + "\n" + string.Join("\n", report.Failures) +
				"\nThe bake's files were put back as they were; its report is " + failed + ".");
		}
		return report;
	}

	// A prefab, the prefabs it nests or derives from, and its scripts.
	private static void AddPrefabInputs(string path, SortedSet<string> inputs)
	{
		if (!inputs.Add(path))
		{
			return;
		}
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
		foreach (Transform t in prefab.GetComponentsInChildren<Transform>(true))
		{
			Object source = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
			if (source != null && AssetDatabase.GetAssetPath(source) is string sourcePath && sourcePath != path)
			{
				AddPrefabInputs(sourcePath, inputs);
			}
			foreach (MonoBehaviour behaviour in t.GetComponents<MonoBehaviour>())
			{
				MonoScript script = behaviour != null ? MonoScript.FromMonoBehaviour(behaviour) : null;
				if (script != null)
				{
					inputs.Add(AssetDatabase.GetAssetPath(script));
				}
			}
		}
	}

	// The level's name: its loader's file name without "_loader".
	private static string LevelName(string loaderPath)
	{
		string name = Path.GetFileNameWithoutExtension(loaderPath);
		return name.EndsWith("_loader", StringComparison.Ordinal) ? name.Substring(0, name.Length - "_loader".Length) : name;
	}

	// Reads the level in a scratch scene and saves the prefab and the terrain
	// data, then compares the saved prefab with what the reader built.
	private static void BakeInto(GameObject loaderPrefab, LevelLoader loader, byte[] bytes, string levelName, string prefabPath, string terrainPath, LevelBakeReport report)
	{
		Scene previousActive = SceneManager.GetActiveScene();
		Scene scene = OpenScratchScene(out bool replacedUntitled);
		var session = new Session(scene);
		try
		{
			SceneManager.SetActiveScene(scene);
			LevelLoader reader = Object.Instantiate(loaderPrefab).GetComponent<LevelLoader>();
			var logs = new List<string>();
			Application.LogCallback onLog = (message, stack, type) =>
			{
				if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
				{
					logs.Add(message);
				}
			};
			Application.logMessageReceived += onLog;
			ObjectDeserializer.Observer = session;
			try
			{
				reader.ReadForBake(bytes, session);
			}
			finally
			{
				ObjectDeserializer.Observer = null;
				Application.logMessageReceived -= onLog;
				Object.DestroyImmediate(reader.gameObject);
			}
			foreach (string log in logs)
			{
				report.Fail("The reader logged an error: " + log);
			}

			GameObject root = session.BuildRoot(levelName, report);
			session.BuildTable(report, out List<BakedLevel.Record> records, out List<BakedLevel.Override> overrides);
			TextAsset terrain = SaveTerrain(session, bytes, terrainPath, report, out List<BakedLevel.TerrainSection> sections);
			VerifyTerrain(loaderPrefab, session, terrain, sections, report);
			root.AddComponent<BakedLevel>().Initialize(loader.SceneName, session.TopLevelCount, records, overrides, terrain, sections, loader.References.ToList());

			GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool success);
			Require(success && saved != null, "Unity could not save " + prefabPath + ".");
			session.StableKeys(root, saved, out List<(Object, string)> objects, out List<(GameObject, string)> instances, report);
			StableFileIds.Renumber(prefabPath, objects, instances);
			saved = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
			report.VerifyRoundTrip(root, saved, session.Records);
			// The game loads what was saved: its checks before a baked level
			// makes anything accept it, among them that the terrain scan reads
			// every section exactly as far as the reader did above.
			string unloadable = BakedLevelLoader.Validate(BakedLevelLoader.Table.Of(saved.GetComponent<BakedLevel>()), loader.SceneName);
			if (unloadable != null)
			{
				report.Fail("The game would not load the baked level: " + unloadable + ".");
			}
		}
		finally
		{
			if (replacedUntitled)
			{
				EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			}
			else
			{
				if (previousActive.IsValid())
				{
					SceneManager.SetActiveScene(previousActive);
				}
				EditorSceneManager.CloseScene(scene, true);
			}
		}
	}

	// The files at these asset paths (a file, or a folder and every file in
	// it, each with its .meta) and their bytes.
	private static Dictionary<string, byte[]> Snapshot(params string[] paths)
	{
		var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
		foreach (string file in Files(paths))
		{
			files[file] = File.ReadAllBytes(file);
		}
		return files;
	}

	private static List<string> Files(string[] paths)
	{
		var files = new List<string>();
		foreach (string path in paths)
		{
			if (File.Exists(path))
			{
				files.Add(path);
			}
			if (Directory.Exists(path))
			{
				files.AddRange(Directory.GetFiles(path, "*", SearchOption.AllDirectories).Select(file => file.Replace('\\', '/')));
			}
			if (File.Exists(path + ".meta"))
			{
				files.Add(path + ".meta");
			}
		}
		return files;
	}

	// Puts the files at these paths back as the snapshot has them, and has
	// Unity read them again, which also drops a change it holds only in
	// memory.
	private static void Restore(Dictionary<string, byte[]> snapshot, params string[] paths)
	{
		foreach (string file in Files(paths).Where(file => !snapshot.ContainsKey(file)))
		{
			File.Delete(file);
		}
		foreach (string path in paths.Where(path => Directory.Exists(path) && !snapshot.ContainsKey(path + ".meta")))
		{
			Directory.Delete(path, true);
		}
		foreach (KeyValuePair<string, byte[]> file in snapshot)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(file.Key));
			File.WriteAllBytes(file.Key, file.Value);
		}
		AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
		foreach (string path in paths.Where(path => snapshot.ContainsKey(path)))
		{
			AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
		}
	}

	// The bake needs a scene of its own (OpenScratchScene) next to the open
	// one. Only a batch Editor's untitled scene is thrown away for it.
	private static void RequireScratchableScene()
	{
		Scene active = SceneManager.GetActiveScene();
		if (SceneManager.sceneCount == 1 && string.IsNullOrEmpty(active.path) && active.rootCount > 0)
		{
			Require(!active.isDirty || Application.isBatchMode, "Save or close the untitled scene before baking.");
			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
		}
	}

	// The reader creates objects in the active scene, so it gets a scratch
	// scene of its own. An untitled scene cannot stay open next to a new one
	// (batch mode starts with one); an empty one is replaced, and an empty one
	// comes back after the bake.
	private static Scene OpenScratchScene(out bool replacedUntitled)
	{
		Scene active = SceneManager.GetActiveScene();
		replacedUntitled = SceneManager.sceneCount == 1 && string.IsNullOrEmpty(active.path);
		Require(!replacedUntitled || active.rootCount == 0, "Save or close the untitled scene before baking.");
		return EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, replacedUntitled ? NewSceneMode.Single : NewSceneMode.Additive);
	}

	// Where BundleDataObject finds the level data in the Editor
	// (PhysicsReplay.LoadEpisodeAsset uses the same layout).
	private static string DataPath(LevelLoader loader)
	{
		return $"Assets/BundledAssets/{loader.LevelData.AssetBundle.ToLowerInvariant()}.unity3d/{loader.LevelData.AssetName}.bytes";
	}

	// The loader, its templates and every asset its data can reference.
	private static List<Object> SourceAssets(GameObject loaderPrefab, LevelLoader loader)
	{
		var sources = new List<Object> { loaderPrefab };
		foreach (Object source in loader.Prefabs.Cast<Object>().Concat(loader.References))
		{
			if (source != null && !sources.Contains(source))
			{
				sources.Add(source);
			}
		}
		return sources;
	}

	// The loader refers to its baked level directly, so the level reaches a
	// player with the loader (LevelLoader.BakedLevel). Only m_bakedLevel is
	// written: the level keeps loading the source its loader selects
	// (m_dataSource), and a rebake never switches a level back.
	private static void SetBakedLevelReference(string loaderPath, string prefabPath)
	{
		GameObject loaderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(loaderPath);
		LevelLoader loader = loaderPrefab.GetComponent<LevelLoader>();
		BakedLevel level = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath).GetComponent<BakedLevel>();
		if (loader.BakedLevel == level)
		{
			return;
		}
		loader.SetBakedLevel(level);
		EditorUtility.SetDirty(loader);
		AssetDatabase.SaveAssetIfDirty(loaderPrefab);
	}

	// The terrain records' sections of the level data, unchanged and in record
	// order, in one file next to the prefab, and where each one is in it; none
	// when the level has no terrain.
	private static TextAsset SaveTerrain(Session session, byte[] data, string path, LevelBakeReport report, out List<BakedLevel.TerrainSection> sections)
	{
		var terrain = new MemoryStream();
		sections = new List<BakedLevel.TerrainSection>();
		foreach (Session.RecordInfo record in session.Records.Where(r => !r.IsParent && r.DataType == LevelLoader.DataType.Terrain))
		{
			int start = (int)terrain.Length;
			terrain.Write(data, record.DataStart, record.DataEnd - record.DataStart);
			sections.Add(new BakedLevel.TerrainSection
			{
				Record = record.Index,
				Start = start,
				End = (int)terrain.Length,
				Hash = BakedLevel.TerrainSection.HashOf(data, record.DataStart, record.DataEnd),
			});
		}
		report.Terrain(path, sections.Count, (int)terrain.Length);
		if (sections.Count == 0)
		{
			if (AssetDatabase.LoadMainAssetAtPath(path) != null)
			{
				AssetDatabase.DeleteAsset(path);
			}
			return null;
		}
		File.WriteAllBytes(path, terrain.ToArray());
		AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
		TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
		Require(asset != null && asset.bytes.Length == terrain.Length, "Unity did not import " + path + " as the terrain data it was written with.");
		return asset;
	}

	// Reads every terrain section back from the saved terrain data through the
	// game's own reader and compares the terrain it builds with the one the
	// reader built from the level data: the section has to be exactly the
	// record's data, which the reader then reads to its end and no further.
	private static void VerifyTerrain(GameObject loaderPrefab, Session session, TextAsset terrain, List<BakedLevel.TerrainSection> sections, LevelBakeReport report)
	{
		if (terrain == null)
		{
			return;
		}
		LevelLoader reader = Object.Instantiate(loaderPrefab).GetComponent<LevelLoader>();
		try
		{
			using (var stream = new MemoryStream(terrain.bytes, false))
			{
				var data = new BinaryReader(stream);
				foreach (BakedLevel.TerrainSection section in sections)
				{
					Session.RecordInfo record = session.Records[section.Record];
					stream.Position = section.Start;
					GameObject copy = reader.ReadTerrainForBake(record.Index, record.Template, record.Name, record.Position, record.Euler, record.Scale, data, reader.References, new SectionSession());
					if (stream.Position != section.End)
					{
						report.Fail($"Terrain record {record.Index} ({record.Name}): the reader read {stream.Position - section.Start} bytes of its {section.End - section.Start}-byte section.");
					}
					else if (TerrainFingerprint(copy) != record.TerrainFingerprint)
					{
						report.Fail($"Terrain record {record.Index} ({record.Name}): its section builds a different terrain than the level data did.");
					}
					Object.DestroyImmediate(copy);
				}
			}
		}
		finally
		{
			Object.DestroyImmediate(reader.gameObject);
		}
	}

	// Reads a terrain section only: a terrain template is copied by the
	// reader itself, and nothing is reported.
	private sealed class SectionSession : LevelLoader.IBakeSession
	{
		public GameObject InstantiateTemplate(GameObject template, LevelLoader.DataType dataType) =>
			throw new InvalidOperationException("LevelBaker: a terrain record's template has no e2dTerrain.");

		public void ParentRead(int record, GameObject obj, Vector3 position, int childCount)
		{
		}

		public void PrefabRead(int record, GameObject obj, GameObject template, LevelLoader.DataType dataType, Vector3 position, Vector3 euler, Vector3 localScale, int dataStart, int dataEnd, string unread)
		{
		}
	}

	// What the terrain reader built, as a hash: every object below the
	// record's root (the root's place comes from the table), with its meshes,
	// collider, materials and the e2dTerrain values the section sets.
	internal static string TerrainFingerprint(GameObject obj)
	{
		var text = new StringBuilder();
		foreach (Transform t in obj.GetComponentsInChildren<Transform>(true))
		{
			text.Append('\n').Append(Session.RelativePath(obj.transform, t));
			if (t != obj.transform)
			{
				text.Append(' ').Append(t.gameObject.activeSelf).Append(' ').Append(t.gameObject.layer)
					.Append(' ').Append(Bits(t.localPosition)).Append(' ').Append(Bits(new Vector4(t.localRotation.x, t.localRotation.y, t.localRotation.z, t.localRotation.w))).Append(' ').Append(Bits(t.localScale));
			}
			foreach (Component component in t.GetComponents<Component>())
			{
				text.Append(" |").Append(component == null ? "missing" : component.GetType().Name);
				switch (component)
				{
					case MeshFilter filter:
						Fingerprint(text, filter.sharedMesh);
						break;
					case MeshCollider collider:
						text.Append(collider.enabled).Append(collider.convex).Append((int)collider.cookingOptions);
						Fingerprint(text, collider.sharedMesh);
						break;
					case Renderer renderer:
						text.Append(renderer.enabled);
						foreach (Material material in renderer.sharedMaterials)
						{
							Fingerprint(text, material);
						}
						break;
					case e2dTerrain terrain:
						text.Append(Bits(new Vector2(terrain.FillTextureTileOffsetX, terrain.FillTextureTileOffsetY)));
						foreach (e2dCurveTexture curve in terrain.CurveTextures)
						{
							Fingerprint(text, curve.texture);
							text.Append(Bits(curve.size)).Append(curve.fixedAngle).Append(Bits(new Vector2(curve.fadeThreshold, 0f)));
						}
						foreach (Texture2D control in terrain.CurveMesh?.ControlTextures ?? new List<Texture2D>())
						{
							Fingerprint(text, control);
						}
						break;
				}
			}
		}
		using (var sha = SHA256.Create())
		{
			return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-", string.Empty);
		}
	}

	private static void Fingerprint(StringBuilder text, Mesh mesh)
	{
		if (mesh == null || Persistent(text, mesh))
		{
			text.Append(mesh == null ? " null" : string.Empty);
			return;
		}
		text.Append(" mesh ").Append(mesh.vertexCount);
		foreach (Vector3 v in mesh.vertices)
		{
			text.Append(Bits(v));
		}
		foreach (Vector2 uv in mesh.uv)
		{
			text.Append(Bits(uv));
		}
		foreach (Color color in mesh.colors)
		{
			text.Append(Bits((Vector4)color));
		}
		foreach (int index in mesh.triangles)
		{
			text.Append(index).Append(',');
		}
	}

	private static void Fingerprint(StringBuilder text, Material material)
	{
		if (material == null || Persistent(text, material))
		{
			text.Append(material == null ? " null" : string.Empty);
			return;
		}
		text.Append(" material ").Append(material.shader != null ? material.shader.name : "null");
		if (material.HasProperty("_Color"))
		{
			text.Append(Bits((Vector4)material.color));
		}
		Fingerprint(text, material.mainTexture);
	}

	private static void Fingerprint(StringBuilder text, Texture texture)
	{
		if (texture == null || Persistent(text, texture))
		{
			text.Append(texture == null ? " null" : string.Empty);
			return;
		}
		text.Append(" texture ").Append(texture.width).Append('x').Append(texture.height);
		if (texture is Texture2D texture2D)
		{
			text.Append(' ').Append(texture2D.format);
			using (var sha = SHA256.Create())
			{
				text.Append(' ').Append(BitConverter.ToString(sha.ComputeHash(texture2D.GetRawTextureData())));
			}
		}
	}

	// An asset, by its GUID and file ID.
	private static bool Persistent(StringBuilder text, Object obj)
	{
		if (!EditorUtility.IsPersistent(obj) || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out string guid, out long fileId))
		{
			return false;
		}
		text.Append(" asset ").Append(guid).Append(':').Append(fileId);
		return true;
	}

	private static string Bits(Vector4 v) =>
		$"({BitConverter.SingleToInt32Bits(v.x):x8},{BitConverter.SingleToInt32Bits(v.y):x8},{BitConverter.SingleToInt32Bits(v.z):x8},{BitConverter.SingleToInt32Bits(v.w):x8})";

	// The meshes, materials and textures the record's objects refer to that
	// exist only in memory, and the ones those refer to (a material's
	// textures), in the order they are found.
	private static List<Object> GeneratedObjects(GameObject root)
	{
		var found = new List<Object>();
		var queue = new Queue<Object>(root.GetComponentsInChildren<Component>(true).Where(c => c != null));
		while (queue.Count > 0)
		{
			SerializedProperty property = new SerializedObject(queue.Dequeue()).GetIterator();
			while (property.Next(true))
			{
				if (property.propertyType != SerializedPropertyType.ObjectReference)
				{
					continue;
				}
				Object target = property.objectReferenceValue;
				if ((target is Mesh || target is Material || target is Texture) && !EditorUtility.IsPersistent(target) && !found.Contains(target))
				{
					found.Add(target);
					queue.Enqueue(target);
				}
			}
		}
		return found;
	}

	// Creates the folder and the folders above it that do not exist yet, and
	// adds the ones it created to created, outermost first.
	private static void EnsureFolder(string folder, List<string> created)
	{
		if (AssetDatabase.IsValidFolder(folder))
		{
			return;
		}
		string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
		EnsureFolder(parent, created);
		AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
		created.Add(folder);
	}

	private static void Require(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException("LevelBaker: " + message);
		}
	}

	// Takes the reader's records and the names ObjectDeserializer sets, and
	// assembles the prefab's content from them.
	internal sealed class Session : LevelLoader.IBakeSession, ObjectDeserializer.IObserver
	{
		internal sealed class Member
		{
			public string Owner;        // the component (or value) type that has the member
			public string Name;         // the name in the level data
			public string Kind;         // field, property, [LevelDataName] field/property, engine, skipped
			public MemberInfo Info;
			public Component Component; // the component the value belongs to (for nested values, the outermost)
			public string Path;         // where in the record's hierarchy, for the report
			public bool Nested;         // set on a value inside a component's field
		}

		internal sealed class RecordInfo
		{
			public int Index;
			public string Name;
			// The reader's object, for a group or a record with prefab overrides
			// (the ones the prefab keeps); null for the others once the root is
			// built.
			public GameObject Object;
			public GameObject Template;
			public bool IsParent;
			public int ChildCount;
			public Vector3 Position;
			public LevelLoader.DataType DataType;
			public int DataStart;
			public int DataEnd;
			public bool TemplateWasActive = true;
			public Vector3 Euler;
			public Vector3 Scale = Vector3.one;
			// TerrainFingerprint of what the reader built, for a terrain record.
			public string TerrainFingerprint;
			public readonly List<BakedLevel.EngineValue> TemplateValues = new List<BakedLevel.EngineValue>();
			public readonly List<BakedLevel.EngineValue> LevelValues = new List<BakedLevel.EngineValue>();
			public readonly List<string> Unreplayable = new List<string>();
			public string Unread;
			public readonly List<Member> Members = new List<Member>();
			public readonly List<Component> AddedComponents = new List<Component>();
			public readonly List<string> Added = new List<string>();

			public bool HasOverrides => DataType == LevelLoader.DataType.PrefabOverrides;
		}

		public readonly List<RecordInfo> Records = new List<RecordInfo>();

		// The records outside any group.
		public int TopLevelCount { get; private set; }

		private readonly Scene m_scene;
		private readonly GameObject m_holder;
		private readonly Dictionary<GameObject, bool> m_wasActive = new Dictionary<GameObject, bool>();
		private List<Member> m_pending = new List<Member>();
		private List<Component> m_pendingAdded = new List<Component>();
		private List<(Component Component, BakedLevel.EngineMember Member, Vector4 Before, Vector4 Value)> m_pendingEngine = new List<(Component, BakedLevel.EngineMember, Vector4, Vector4)>();
		private readonly List<string> m_pendingUnreplayable = new List<string>();
		private Component m_lastComponent;
		private string m_lastMember;

		// Components the level data may add to a record. The binary loader
		// adds such a component after it placed the record, so its Awake and
		// OnEnable run at the record's place and name; BakedLevelLoader wakes
		// it with the rest of the record, at the template's. A component is
		// listed only when that cannot matter: CameraPreview's Awake is empty,
		// it has no OnEnable, and IngameCamera finds it in Start. It is the
		// only one the 277 levels add; any other fails the bake (a physics
		// component would be created at the wrong place).
		internal static readonly HashSet<Type> AddedComponentsThatMayWakeWithTheRecord = new HashSet<Type> { typeof(CameraPreview) };

		public Session(Scene scene)
		{
			m_scene = scene;
			m_holder = new GameObject("LevelBakerInactiveHolder");
			m_holder.SetActive(false);
			SceneManager.MoveGameObjectToScene(m_holder, scene);
		}

		public GameObject InstantiateTemplate(GameObject template, LevelLoader.DataType dataType)
		{
			// Inactive from the start, so no Awake or OnEnable runs on it here.
			// Only a record with prefab overrides is saved, as a nested instance;
			// the others are copied as the game copies them (a template can be
			// an object inside a prefab, which cannot be a nested instance).
			GameObject instance = dataType == LevelLoader.DataType.PrefabOverrides
				? (GameObject)PrefabUtility.InstantiatePrefab(template, m_holder.transform)
				: Object.Instantiate(template, m_holder.transform, false);
			m_wasActive[instance] = instance.activeSelf;
			instance.SetActive(false);
			instance.transform.SetParent(null, false);
			return instance;
		}

		public void ParentRead(int record, GameObject obj, Vector3 position, int childCount)
		{
			CountTopLevel(obj);
			Records.Add(new RecordInfo { Index = record, Name = obj.name, Object = obj, IsParent = true, ChildCount = childCount, Position = position });
		}

		public void PrefabRead(int record, GameObject obj, GameObject template, LevelLoader.DataType dataType, Vector3 position, Vector3 euler, Vector3 localScale, int dataStart, int dataEnd, string unread)
		{
			CountTopLevel(obj);
			var info = new RecordInfo
			{
				Index = record,
				Name = obj.name,
				Object = obj,
				Template = template,
				DataType = dataType,
				DataStart = dataStart,
				DataEnd = dataEnd,
				Position = position,
				Euler = euler,
				Scale = localScale,
				TerrainFingerprint = dataType == LevelLoader.DataType.Terrain ? LevelBaker.TerrainFingerprint(obj) : null,
				Unread = unread,
			};
			foreach (var set in m_pendingEngine)
			{
				// The target is the component the reader set; saving the prefab
				// turns the reference into one to the saved instance's component.
				var value = new BakedLevel.EngineValue { Target = set.Component, Member = set.Member, Value = set.Value };
				// The value before the first set is the template's (or a
				// component's default, for one the data adds), which the saved
				// instance gets back; the record's root place is the template's.
				bool rootPlace = set.Component == obj.transform;
				bool first = !info.TemplateValues.Any(v => v.Member == value.Member && v.Target == value.Target);
				if (first && !rootPlace)
				{
					info.TemplateValues.Add(new BakedLevel.EngineValue { Target = set.Component, Member = set.Member, Value = set.Before });
				}
				info.LevelValues.Add(value);
			}
			info.Unreplayable.AddRange(m_pendingUnreplayable);
			m_pendingEngine = new List<(Component, BakedLevel.EngineMember, Vector4, Vector4)>();
			m_pendingUnreplayable.Clear();
			if (m_wasActive.TryGetValue(obj, out bool active))
			{
				info.TemplateWasActive = active;
			}
			foreach (Member member in m_pending)
			{
				member.Path = member.Component != null ? RelativePath(obj.transform, member.Component.transform) : string.Empty;
			}
			info.Members.AddRange(m_pending);
			info.AddedComponents.AddRange(m_pendingAdded);
			info.Added.AddRange(m_pendingAdded.Select(c => $"{c.GetType().Name} on `{RelativePath(obj.transform, c.transform)}`"));
			m_pending = new List<Member>();
			m_pendingAdded = new List<Component>();
			m_lastComponent = null;
			Records.Add(info);
		}

		private void CountTopLevel(GameObject obj)
		{
			if (obj.transform.parent == null)
			{
				TopLevelCount++;
			}
		}

		public void Applied(object target, string name, MemberInfo member)
		{
			Add(target, name, member, member == null ? "engine" : Kind(target, name, member));
		}

		public void Skipped(object target, string name)
		{
			Add(target, name, null, "skipped");
		}

		public void ComponentAdded(Component component)
		{
			m_pendingAdded.Add(component);
		}

		public void EngineSet(Component component, string name, object value)
		{
			if (!BakedLevelLoader.TryGetMember(component, name, out BakedLevel.EngineMember member))
			{
				m_pendingUnreplayable.Add($"{component.GetType().Name}.{name}");
				return;
			}
			m_pendingEngine.Add((component, member, BakedLevelLoader.Read(component, member), BakedLevelLoader.Encode(value)));
		}

		private void Add(object target, string name, MemberInfo member, string kind)
		{
			bool nested = !(target is Component);
			if (!nested)
			{
				m_lastComponent = (Component)target;
				m_lastMember = name;
			}
			m_pending.Add(new Member
			{
				Owner = target.GetType().Name,
				Name = nested && m_lastMember != null ? m_lastMember + "/" + name : name,
				Kind = kind,
				Info = member,
				Component = m_lastComponent,
				Nested = nested,
			});
		}

		private static string Kind(object target, string name, MemberInfo member)
		{
			bool alias = member.Name != name && !(target is Keyframe);
			string type = member is FieldInfo ? "field" : "property";
			return alias ? "[LevelDataName] " + type : type;
		}

		// Keeps the groups and the records with prefab overrides, under one
		// inactive root in the reader's hierarchy, and returns the root. The
		// other records are rows only (BuildTable). The nested instances get
		// back the active state of their template, which cannot wake them
		// under the inactive root.
		public GameObject BuildRoot(string name, LevelBakeReport report)
		{
			Records.Sort((a, b) => a.Index.CompareTo(b.Index));
			foreach (RecordInfo record in Records.Where(r => !r.IsParent && !r.HasOverrides))
			{
				Object.DestroyImmediate(record.Object);
				record.Object = null;
			}
			var root = new GameObject(name);
			SceneManager.MoveGameObjectToScene(root, m_scene);
			root.SetActive(false);
			foreach (RecordInfo record in Records.Where(r => r.Object != null))
			{
				if (record.Object.transform.parent == null)
				{
					record.Object.transform.SetParent(root.transform, false);
				}
			}
			foreach (RecordInfo record in Records.Where(r => r.HasOverrides))
			{
				foreach (Object generated in GeneratedObjects(record.Object))
				{
					report.Fail($"Record {record.Index} ({record.Name}) refers to a {generated.GetType().Name} built at run time, which a prefab cannot hold.");
				}
				RestoreTemplateValues(record);
				record.Object.SetActive(record.TemplateWasActive);
			}
			foreach (RecordInfo record in Records.Where(r => r.HasOverrides))
			{
				foreach (Transform t in record.Object.GetComponentsInChildren<Transform>(true))
				{
					PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
					foreach (Component component in t.GetComponents<Component>())
					{
						if (component != null)
						{
							PrefabUtility.RecordPrefabInstancePropertyModifications(component);
						}
					}
				}
				KeepLevelOverridesOnly(record.Object);
				VerifyTemplateValues(record, report);
			}
			Object.DestroyImmediate(m_holder);
			return root;
		}

		// The serialized properties every component has that are not a
		// script's fields: an override of one is not a value the level data
		// sets on a MonoBehaviour (m_Enabled is an engine value).
		private static readonly HashSet<string> s_builtInMonoBehaviourProperties = new HashSet<string>(StringComparer.Ordinal)
		{
			"m_Enabled", "m_Script", "m_Name", "m_EditorHideFlags", "m_EditorClassIdentifier", "m_ObjectHideFlags", "m_GameObject",
		};

		// Whether an override of a nested instance is one a baked level keeps:
		// a value the level data sets on a MonoBehaviour, or the root's name
		// and place, which Unity overrides on every nested instance.
		internal static bool IsLevelOverride(PropertyModification modification)
		{
			if (PrefabUtility.IsDefaultOverride(modification))
			{
				return true;
			}
			string property = modification.propertyPath.Split('.')[0];
			return modification.target is MonoBehaviour && !s_builtInMonoBehaviourProperties.Contains(property);
		}

		// Drops every override of the instance that is not a level override:
		// restoring the engine values to the template's records them as
		// overrides with the template's values, which would keep them when the
		// template changes. Without them the instance follows the template, as
		// the binary loader's copies do, and BakedLevelLoader sets the level's
		// engine values after the copy wakes.
		private static void KeepLevelOverridesOnly(GameObject instance)
		{
			PropertyModification[] modifications = PrefabUtility.GetPropertyModifications(instance);
			if (modifications == null)
			{
				return;
			}
			PropertyModification[] kept = modifications.Where(IsLevelOverride).ToArray();
			if (kept.Length != modifications.Length)
			{
				PrefabUtility.SetPropertyModifications(instance, kept);
			}
		}

		public void BuildTable(LevelBakeReport report, out List<BakedLevel.Record> records, out List<BakedLevel.Override> overrides)
		{
			records = new List<BakedLevel.Record>();
			overrides = new List<BakedLevel.Override>();
			for (int i = 0; i < Records.Count; i++)
			{
				RecordInfo record = Records[i];
				if (record.Index != i)
				{
					report.Fail($"The reader skipped record {i}.");
				}
				foreach (string unreplayable in record.Unreplayable)
				{
					report.Fail($"Record {record.Index} ({record.Name}): the level data sets the engine value {unreplayable}, which BakedLevelLoader cannot set again.");
				}
				foreach (Component added in record.AddedComponents.Where(c => c != null && !AddedComponentsThatMayWakeWithTheRecord.Contains(c.GetType())))
				{
					report.Fail($"Record {record.Index} ({record.Name}): the level data adds a {added.GetType().Name}, which the binary loader creates after it placed the record and BakedLevelLoader would wake with the template's place and name.");
				}
				if (record.HasOverrides)
				{
					overrides.Add(new BakedLevel.Override
					{
						Record = record.Index,
						Object = record.Object,
						LevelValues = new List<BakedLevel.EngineValue>(record.LevelValues),
					});
				}
				else if (record.LevelValues.Count > 0)
				{
					report.Fail($"Record {record.Index} ({record.Name}) has engine values but no prefab overrides.");
				}
				records.Add(new BakedLevel.Record
				{
					Name = record.Name,
					ChildCount = record.ChildCount,
					Template = record.Template,
					Data = record.DataType,
					Position = record.Position,
					Euler = record.Euler,
					Scale = record.Scale,
				});
			}
		}

		// Gives the saved instance back the template's place and the values
		// the data's engine values replace, so they are not prefab overrides
		// and BakedLevelLoader's copy wakes with them as the binary loader's
		// copy of the template did. They are copied as serialized, bit for bit:
		// the Transform setter would normalize a rotation, and some templates
		// have rotations it changes in the last bit (WindArea's WindEffect
		// children). Reverting the overrides instead would also move an
		// instance root back under the object it was instantiated in.
		private static void RestoreTemplateValues(RecordInfo record)
		{
			CopyFromTemplate(record.Object.transform, "m_LocalPosition", "m_LocalRotation", "m_LocalEulerAnglesHint", "m_LocalScale");
			foreach (BakedLevel.EngineValue value in record.TemplateValues)
			{
				Component component = value.Target;
				if (PrefabUtility.IsAddedComponentOverride(component))
				{
					BakedLevelLoader.Write(component, value.Member, value.Value);
				}
				else if (value.Member == BakedLevel.EngineMember.LocalRotation)
				{
					CopyFromTemplate(component, PropertyPath(value.Member), "m_LocalEulerAnglesHint");
				}
				else
				{
					CopyFromTemplate(component, PropertyPath(value.Member));
				}
			}
		}

		// The instance, as saved, has its template's place and the values the
		// data's engine values replace, bit for bit.
		private static void VerifyTemplateValues(RecordInfo record, LevelBakeReport report)
		{
			Transform root = record.Object.transform;
			Transform template = record.Template.transform;
			if (!SameBits(root.localPosition, template.localPosition) || !SameBits(root.localRotation, template.localRotation) || !SameBits(root.localScale, template.localScale))
			{
				report.Fail($"Record {record.Index} ({record.Name}): the saved instance did not get back its template's place.");
			}
			foreach (BakedLevel.EngineValue value in record.TemplateValues)
			{
				Component component = value.Target;
				if (!SameBits(BakedLevelLoader.Read(component, value.Member), value.Value))
				{
					report.Fail($"Record {record.Index} ({record.Name}): {component.GetType().Name}.{value.Member} on `{RelativePath(root, component.transform)}` did not get back the value it had before the level data set it.");
				}
			}
		}

		private static void CopyFromTemplate(Component component, params string[] paths)
		{
			var template = new SerializedObject(PrefabUtility.GetCorrespondingObjectFromSource(component));
			var instance = new SerializedObject(component);
			foreach (string path in paths)
			{
				SerializedProperty property = template.FindProperty(path);
				if (property != null)
				{
					instance.CopyFromSerializedProperty(property);
				}
			}
			instance.ApplyModifiedPropertiesWithoutUndo();
		}

		// The serialized property ObjectDeserializer's engine value is.
		private static string PropertyPath(BakedLevel.EngineMember member)
		{
			switch (member)
			{
				case BakedLevel.EngineMember.LocalPosition:
					return "m_LocalPosition";
				case BakedLevel.EngineMember.LocalRotation:
					return "m_LocalRotation";
				case BakedLevel.EngineMember.LocalScale:
					return "m_LocalScale";
				case BakedLevel.EngineMember.BoxColliderCenter:
					return "m_Center";
				case BakedLevel.EngineMember.BoxColliderSize:
					return "m_Size";
				case BakedLevel.EngineMember.RigidbodyIsKinematic:
					return "m_IsKinematic";
				case BakedLevel.EngineMember.BehaviourEnabled:
					return "m_Enabled";
				case BakedLevel.EngineMember.CameraBackgroundColor:
					return "m_BackGroundColor";
				case BakedLevel.EngineMember.CameraOrthographicSize:
					return "orthographic size";
				case BakedLevel.EngineMember.ParticleStartLifetime:
					return "InitialModule.startLifetime";
				case BakedLevel.EngineMember.ParticleStartSpeed:
					return "InitialModule.startSpeed";
			}
			throw new ArgumentOutOfRangeException(nameof(member));
		}

		private static bool SameBits(Vector4 a, Vector4 b) =>
			BitConverter.SingleToInt32Bits(a.x) == BitConverter.SingleToInt32Bits(b.x) && BitConverter.SingleToInt32Bits(a.y) == BitConverter.SingleToInt32Bits(b.y) &&
			BitConverter.SingleToInt32Bits(a.z) == BitConverter.SingleToInt32Bits(b.z) && BitConverter.SingleToInt32Bits(a.w) == BitConverter.SingleToInt32Bits(b.w);

		private static bool SameBits(Quaternion a, Quaternion b) => SameBits(new Vector4(a.x, a.y, a.z, a.w), new Vector4(b.x, b.y, b.z, b.w));

		// The objects of the saved prefab whose file IDs the baker chooses, each
		// with what it is in the level: the root and its components, each group
		// and its Transform, each nested instance (the objects in it take IDs
		// from its PrefabInstance) and the components the level data adds to
		// one.
		public void StableKeys(GameObject liveRoot, GameObject savedRoot, out List<(Object, string)> objects, out List<(GameObject, string)> instances, LevelBakeReport report)
		{
			objects = new List<(Object, string)> { (savedRoot, "root") };
			instances = new List<(GameObject, string)>();
			Component[] rootComponents = savedRoot.GetComponents<Component>();
			for (int i = 0; i < rootComponents.Length; i++)
			{
				objects.Add((rootComponents[i], $"root/{rootComponents[i].GetType().Name}/{i}"));
			}
			foreach (RecordInfo record in Records.Where(r => r.Object != null))
			{
				Transform saved = Find(savedRoot.transform, SiblingPath(liveRoot.transform, record.Object.transform));
				if (saved == null)
				{
					report.Fail($"Record {record.Index} ({record.Name}) is missing from the saved prefab.");
					continue;
				}
				string key = $"record/{record.Index}";
				if (record.IsParent)
				{
					objects.Add((saved.gameObject, key));
					objects.Add((saved, key + "/Transform"));
					continue;
				}
				instances.Add((saved.gameObject, key));
				foreach (Transform t in saved.GetComponentsInChildren<Transform>(true))
				{
					if (PrefabUtility.IsAddedGameObjectOverride(t.gameObject))
					{
						report.Fail($"Record {record.Index} ({record.Name}): the saved prefab has an added object {RelativePath(saved, t)}, which the level data cannot add.");
					}
					var seen = new Dictionary<Type, int>();
					foreach (Component component in t.GetComponents<Component>())
					{
						if (component == null || !PrefabUtility.IsAddedComponentOverride(component))
						{
							continue;
						}
						seen.TryGetValue(component.GetType(), out int n);
						seen[component.GetType()] = n + 1;
						objects.Add((component, $"{key}/added/{string.Join(".", SiblingPath(saved, t))}/{component.GetType().Name}/{n}"));
					}
				}
			}
		}

		private static Transform Find(Transform root, int[] path)
		{
			Transform t = root;
			foreach (int index in path)
			{
				if (index >= t.childCount)
				{
					return null;
				}
				t = t.GetChild(index);
			}
			return t;
		}

		internal static int[] SiblingPath(Transform root, Transform target)
		{
			var path = new List<int>();
			for (Transform t = target; t != null && t != root; t = t.parent)
			{
				path.Add(t.GetSiblingIndex());
			}
			path.Reverse();
			return path.ToArray();
		}

		internal static string RelativePath(Transform root, Transform target)
		{
			var names = new List<string>();
			for (Transform t = target; t != null && t != root; t = t.parent)
			{
				names.Add(t.name);
			}
			names.Reverse();
			return names.Count == 0 ? "." : string.Join("/", names);
		}
	}
}
