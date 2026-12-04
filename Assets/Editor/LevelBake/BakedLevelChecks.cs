using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Checks of baked levels that LevelBakeTests runs (an asmdef test cannot
// reference the predefined assemblies, so it calls these by reflection). Each
// returns what went wrong, or null.
public static class BakedLevelChecks
{
	// The level with groups, records with prefab overrides and engine values.
	private const string Level = "Assets/LevelBaked/episode_6/episode_6_level_24.prefab";

	// BakedLevelLoader.Validate accepts the committed table and rejects each
	// way a stale or broken one can differ from it, before anything is made.
	public static string CheckBrokenTablesAreRejected()
	{
		BakedLevel level = AssetDatabase.LoadAssetAtPath<GameObject>(Level)?.GetComponent<BakedLevel>();
		if (level == null)
		{
			return Level + " is not a baked level.";
		}
		var problems = new List<string>();
		byte[] terrain = level.Terrain != null ? level.Terrain.bytes : Array.Empty<byte>();
		string valid = BakedLevelLoader.Validate(level.Records, level.Overrides, level.TopLevelCount, level.TerrainSections, terrain);
		if (valid != null)
		{
			problems.Add("The committed table is rejected: " + valid);
		}
		int group = IndexOf(level.Records, r => r.ChildCount > 1);
		int plain = IndexOf(level.Records, r => r.ChildCount == 0 && r.Data == LevelLoader.DataType.None);
		int engine = IndexOf(level.Overrides, o => o.LevelValues.Any(v => !(v.Target is Transform)));
		var cases = new List<(string Name, Func<List<BakedLevel.Record>, List<BakedLevel.Override>, int> Break)>
		{
			("a terrain record turned into a plain one", (records, overrides) =>
			{
				records[IndexOf(records, r => r.Data == LevelLoader.DataType.Terrain)].Data = LevelLoader.DataType.None;
				return level.TopLevelCount;
			}),
			("a group that lost a child", (records, overrides) => { records[group].ChildCount--; return level.TopLevelCount; }),
			("a group with more children than the table", (records, overrides) => { records[group].ChildCount = records.Count; return level.TopLevelCount; }),
			("a different number of top-level records", (records, overrides) => level.TopLevelCount + 1),
			("a record without its template", (records, overrides) => { records[plain].Template = null; return level.TopLevelCount; }),
			("a baked object for another record", (records, overrides) => { overrides[0].Record++; return level.TopLevelCount; }),
			("a missing baked object", (records, overrides) => { overrides.RemoveAt(overrides.Count - 1); return level.TopLevelCount; }),
			("a record whose template is another prefab", (records, overrides) =>
			{
				records[overrides[0].Record].Template = records[plain].Template;
				return level.TopLevelCount;
			}),
			("an engine value on a component of the wrong type", (records, overrides) =>
			{
				BakedLevel.EngineValue value = overrides[engine].LevelValues.First(v => !(v.Target is Transform));
				value.Target = value.Target.transform;
				return level.TopLevelCount;
			}),
			("an engine value on another record's object", (records, overrides) =>
			{
				overrides[engine].LevelValues[0].Target = overrides[(engine + 1) % overrides.Count].Object.transform;
				return level.TopLevelCount;
			}),
		};
		foreach (var test in cases)
		{
			List<BakedLevel.Record> records = level.Records.Select(Copy).ToList();
			List<BakedLevel.Override> overrides = level.Overrides.Select(Copy).ToList();
			int topLevel = test.Break(records, overrides);
			if (BakedLevelLoader.Validate(records, overrides, topLevel, level.TerrainSections, terrain) == null)
			{
				problems.Add("Validate accepts " + test.Name + ".");
			}
		}
		var sectionCases = new List<(string Name, Action<List<BakedLevel.TerrainSection>> Break)>
		{
			("a terrain section that starts a byte late", sections => sections[1].Start++),
			("a missing terrain section", sections => sections.RemoveAt(sections.Count - 1)),
			("a terrain section for another record", sections => sections[0].Record++),
			("a terrain section whose bytes changed", sections => sections[2].Hash++),
		};
		foreach (var test in sectionCases)
		{
			List<BakedLevel.TerrainSection> sections = level.TerrainSections.Select(t => new BakedLevel.TerrainSection { Record = t.Record, Start = t.Start, End = t.End, Hash = t.Hash }).ToList();
			test.Break(sections);
			if (BakedLevelLoader.Validate(level.Records, level.Overrides, level.TopLevelCount, sections, terrain) == null)
			{
				problems.Add("Validate accepts " + test.Name + ".");
			}
		}
		return problems.Count == 0 ? null : string.Join("\n", problems);
	}

	// A loader prefab saved with m_dataSource: 1 selects its baked level: the
	// value goes through Unity's own serialization (a copy of a pilot loader
	// is written with it and imported again from disk), with no Editor
	// override, and its reference loads a baked level that validates. The
	// committed loaders all keep 0 (Bytes) until the switch.
	public static string CheckSerializedSwitchSelectsBaked()
	{
		const string Loader = "Assets/Resources/levels/episode_6/episode_6_level_24_loader.prefab";
		const string Copy = "Assets/Editor/LevelBake/SerializedSwitchCheck_loader.prefab";
		LevelLoader.DataSource? overridden = LevelLoader.EditorDataSourceOverride;
		LevelLoader.EditorDataSourceOverride = null;
		try
		{
			if (!AssetDatabase.CopyAsset(Loader, Copy))
			{
				return "Could not copy " + Loader + ".";
			}
			var serialized = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(Copy).GetComponent<LevelLoader>());
			SerializedProperty source = serialized.FindProperty("m_dataSource");
			if (source == null || source.intValue != (int)LevelLoader.DataSource.Bytes)
			{
				return Loader + " is not serialized with m_dataSource Bytes.";
			}
			source.intValue = (int)LevelLoader.DataSource.Baked;
			serialized.ApplyModifiedPropertiesWithoutUndo();
			AssetDatabase.SaveAssets();
			AssetDatabase.ImportAsset(Copy, ImportAssetOptions.ForceUpdate);
			LevelLoader loader = AssetDatabase.LoadAssetAtPath<GameObject>(Copy).GetComponent<LevelLoader>();
			if (loader.ActiveDataSource != LevelLoader.DataSource.Baked)
			{
				return "A loader saved with m_dataSource: 1 loads from " + loader.ActiveDataSource + ".";
			}
			BakedLevel level = BakedLevelLoader.LoadAsset(loader.BakedLevel);
			if (level == null)
			{
				return "The baked level " + loader.BakedLevel.AssetName + " of a switched loader does not load.";
			}
			return BakedLevelLoader.Validate(level.Records, level.Overrides, level.TopLevelCount, level.TerrainSections, level.Terrain != null ? level.Terrain.bytes : Array.Empty<byte>());
		}
		finally
		{
			AssetDatabase.DeleteAsset(Copy);
			LevelLoader.EditorDataSourceOverride = overridden;
		}
	}

	private static int IndexOf<T>(IReadOnlyList<T> list, Func<T, bool> match)
	{
		for (int i = 0; i < list.Count; i++)
		{
			if (match(list[i]))
			{
				return i;
			}
		}
		throw new InvalidOperationException("BakedLevelChecks: " + Level + " has no record to break this way.");
	}

	private static BakedLevel.Record Copy(BakedLevel.Record record) => new BakedLevel.Record
	{
		Name = record.Name,
		ChildCount = record.ChildCount,
		Template = record.Template,
		Data = record.Data,
		Position = record.Position,
		Euler = record.Euler,
		Scale = record.Scale,
	};

	private static BakedLevel.Override Copy(BakedLevel.Override data) => new BakedLevel.Override
	{
		Record = data.Record,
		Object = data.Object,
		LevelValues = data.LevelValues.Select(v => new BakedLevel.EngineValue { Target = v.Target, Member = v.Member, Value = v.Value }).ToList(),
		FinalPosition = data.FinalPosition,
		FinalRotation = data.FinalRotation,
		FinalScale = data.FinalScale,
	};
}
