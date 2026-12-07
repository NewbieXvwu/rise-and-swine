using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RiseAndSwine.Levels;
using UnityEditor;
using UnityEngine;

// Checks of baked levels that LevelBakeTests runs (an asmdef test cannot
// reference the predefined assemblies, so it calls these by reflection). Each
// returns what went wrong, or null.
public static class BakedLevelChecks
{
	// The level with groups, records with prefab overrides and engine values,
	// and its loader.
	private const string Level = "Assets/LevelBaked/episode_6/episode_6_level_24.prefab";
	private const string Loader = "Assets/Resources/levels/episode_6/episode_6_level_24_loader.prefab";

	// Another level's baked prefab, valid for its own loader.
	private const string OtherLevel = "Assets/LevelBaked/episode_6/episode_6_level_23.prefab";

	// BakedLevelLoader.Validate accepts the committed table and rejects each
	// way a stale or broken one can differ from it, before anything is made;
	// where another check would also reject the break, for the check's own
	// reason.
	public static string CheckBrokenTablesAreRejected()
	{
		BakedLevel level = PrefabComponent<BakedLevel>(Level);
		BakedLevel other = PrefabComponent<BakedLevel>(OtherLevel);
		LevelLoader loader = PrefabComponent<LevelLoader>(Loader);
		if (level == null || other == null || loader == null)
		{
			return Level + ", " + OtherLevel + " or " + Loader + " is missing.";
		}
		var problems = new List<string>();
		string valid = BakedLevelLoader.Validate(BakedLevelLoader.Table.Of(level), loader.SceneName);
		if (valid != null)
		{
			problems.Add("The committed table is rejected: " + valid);
		}
		int group = IndexOf(level.Records, r => r.ChildCount > 1);
		int plain = IndexOf(level.Records, r => r.ChildCount == 0 && r.Data == LevelLoader.DataType.None);
		int terrain = IndexOf(level.Records, r => r.ChildCount == 0 && r.Data == LevelLoader.DataType.Terrain);
		int engine = IndexOf(level.Overrides, o => o.LevelValues.Any(v => !(v.Target is Transform)));
		// The terrain template's copies below are made asleep, below an
		// inactive object, and destroyed with it.
		var holder = new GameObject("BakedLevelChecksInactiveRoot");
		holder.SetActive(false);
		try
		{
			var cases = new List<(string Name, string Reason, Func<BakedLevelLoader.Table, BakedLevelLoader.Table> Break)>
			{
				("the baked level of another level", "is the baked level of", table => BakedLevelLoader.Table.Of(other)),
				("an empty table", "is empty", table => new BakedLevelLoader.Table
				{
					SceneName = table.SceneName,
					Records = new List<BakedLevel.Record>(),
					Overrides = new List<BakedLevel.Override>(),
					TerrainSections = new List<BakedLevel.TerrainSection>(),
					Terrain = Array.Empty<byte>(),
					References = table.References,
				}),
				("a terrain record turned into a plain one", null, table => Records(table, records => records[terrain].Data = LevelLoader.DataType.None)),
				("a group that lost a child", null, table => Records(table, records => records[group].ChildCount--)),
				("a group with more children than the table", null, table => Records(table, records => records[group].ChildCount = records.Count)),
				("a different number of top-level records", null, table => { table.TopLevelCount++; return table; }),
				("a record without its template", null, table => Records(table, records => records[plain].Template = null)),
				("a baked object for another record", null, table => Overrides(table, overrides => overrides[0].Record++)),
				("a missing baked object", null, table => Overrides(table, overrides => overrides.RemoveAt(overrides.Count - 1))),
				("a record whose template is another prefab", null, table => Records(table, records => records[level.Overrides[0].Record].Template = records[plain].Template)),
				("an engine value on a component of the wrong type", null, table => Overrides(table, overrides =>
				{
					BakedLevel.EngineValue value = overrides[engine].LevelValues.First(v => !(v.Target is Transform));
					value.Target = value.Target.transform;
				})),
				("an engine value on another record's object", null, table => Overrides(table, overrides =>
					overrides[engine].LevelValues[0].Target = overrides[(engine + 1) % overrides.Count].Object.transform)),
				("a terrain section that starts a byte late", null, table => Sections(table, sections => sections[1].Start++)),
				("a missing terrain section", null, table => Sections(table, sections => sections.RemoveAt(sections.Count - 1))),
				("a terrain section for another record", null, table => Sections(table, sections => sections[0].Record++)),
				("a terrain section whose bytes changed", null, table => Sections(table, sections => sections[2].Hash++)),
				("a terrain section that ends where it starts", "has no section where", table => Sections(table, sections =>
				{
					sections[0].End = sections[0].Start;
					sections[0].Hash = BakedLevel.TerrainSection.HashOf(table.Terrain, sections[0].Start, sections[0].Start);
				})),
				("a terrain record whose template is not a terrain", "is not a terrain", table => Records(table, records => records[terrain].Template = records[plain].Template)),
				("a terrain template without _fill", "is not a terrain", table => Records(table, records => records[terrain].Template = Without(records[terrain].Template, "_fill", holder))),
				("a terrain template without _curve", "is not a terrain", table => Records(table, records => records[terrain].Template = Without(records[terrain].Template, "_curve", holder))),
				("a level without references", "has no references", table => { table.References = new List<UnityEngine.Object>(); return table; }),
				("a terrain section that refers to a texture the level does not have", "refers to texture", table =>
				{
					table.References = table.References.Take(HighestReference(table)).ToList();
					return table;
				}),
				("a fill texture reference that is no Texture2D", "which is not a Texture2D", table =>
				{
					var references = table.References.ToList();
					references[Scans(table).First().Scan.FillTextures[0]] = level.Records[terrain].Template;
					table.References = references;
					return table;
				}),
				("a terrain section with an empty control texture", "cannot read", table =>
				{
					var (index, scan) = Scans(table).First(s => s.Scan.ControlTextureCountAt >= 0);
					BakedLevel.TerrainSection section = table.TerrainSections[index];
					byte[] bytes = (byte[])table.Terrain.Clone();
					BitConverter.GetBytes(0).CopyTo(bytes, section.Start + (int)scan.ControlTextureCountAt);
					table.Terrain = bytes;
					// The hash matches, so only the scan can reject it.
					return Sections(table, sections => sections[index].Hash = BakedLevel.TerrainSection.HashOf(bytes, section.Start, section.End));
				}),
			};
			foreach (var test in cases)
			{
				string problem = BakedLevelLoader.Validate(test.Break(BakedLevelLoader.Table.Of(level)), loader.SceneName);
				if (problem == null)
				{
					problems.Add("Validate accepts " + test.Name + ".");
				}
				else if (test.Reason != null && !problem.Contains(test.Reason))
				{
					problems.Add("Validate rejects " + test.Name + " for another reason: " + problem);
				}
			}
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(holder);
		}
		return problems.Count == 0 ? null : string.Join("\n", problems);
	}

	private static BakedLevelLoader.Table Records(BakedLevelLoader.Table table, Action<List<BakedLevel.Record>> change)
	{
		List<BakedLevel.Record> records = table.Records.Select(Copy).ToList();
		change(records);
		table.Records = records;
		return table;
	}

	private static BakedLevelLoader.Table Overrides(BakedLevelLoader.Table table, Action<List<BakedLevel.Override>> change)
	{
		List<BakedLevel.Override> overrides = table.Overrides.Select(Copy).ToList();
		change(overrides);
		table.Overrides = overrides;
		return table;
	}

	private static BakedLevelLoader.Table Sections(BakedLevelLoader.Table table, Action<List<BakedLevel.TerrainSection>> change)
	{
		List<BakedLevel.TerrainSection> sections = table.TerrainSections.Select(t => new BakedLevel.TerrainSection { Record = t.Record, Start = t.Start, End = t.End, Hash = t.Hash }).ToList();
		change(sections);
		table.TerrainSections = sections;
		return table;
	}

	// A copy of a template without one of its children, asleep below holder.
	private static GameObject Without(GameObject template, string child, GameObject holder)
	{
		GameObject copy = UnityEngine.Object.Instantiate(template, holder.transform);
		UnityEngine.Object.DestroyImmediate(copy.transform.Find(child).gameObject);
		return copy;
	}

	// The highest reference index the table's terrain sections use.
	private static int HighestReference(BakedLevelLoader.Table table) =>
		Scans(table).SelectMany(s => s.Scan.FillTextures.Concat(s.Scan.CurveTextures)).Max();

	// Each terrain section's scan, by section index.
	private static IEnumerable<(int Index, LevelLoader.TerrainScan Scan)> Scans(BakedLevelLoader.Table table)
	{
		for (int i = 0; i < table.TerrainSections.Count; i++)
		{
			BakedLevel.TerrainSection section = table.TerrainSections[i];
			using (var stream = new MemoryStream(table.Terrain, section.Start, section.End - section.Start, false))
			{
				yield return (i, LevelLoader.ScanTerrain(new BinaryReader(stream)));
			}
		}
	}

	// A loader prefab saved with m_dataSource: 1 selects its baked level: the
	// value goes through Unity's own serialization (a copy of a pilot loader
	// is written with 0, then with 1, and imported again from disk), with no
	// Editor override, and its reference is a baked level that validates. The
	// copy starts from Bytes itself, so the check does not depend on what the
	// committed loader selects (an episode switch changes that).
	public static string CheckSerializedSwitchSelectsBaked()
	{
		const string Copy = "Assets/Editor/LevelBake/SerializedSwitchCheck_loader.prefab";
		LevelLoader.DataSource? overridden = LevelLoader.EditorDataSourceOverride;
		LevelLoader.EditorDataSourceOverride = null;
		try
		{
			if (!AssetDatabase.CopyAsset(Loader, Copy))
			{
				return "Could not copy " + Loader + ".";
			}
			foreach (LevelLoader.DataSource value in new[] { LevelLoader.DataSource.Bytes, LevelLoader.DataSource.Baked })
			{
				var serialized = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(Copy).GetComponent<LevelLoader>());
				SerializedProperty source = serialized.FindProperty("m_dataSource");
				if (source == null)
				{
					return Loader + " has no serialized m_dataSource.";
				}
				source.intValue = (int)value;
				serialized.ApplyModifiedPropertiesWithoutUndo();
				// Only the copy: SaveAssets would also save any other asset the
				// Editor has unsaved changes to.
				AssetDatabase.SaveAssetIfDirty(serialized.targetObject);
				AssetDatabase.ImportAsset(Copy, ImportAssetOptions.ForceUpdate);
				LevelLoader saved = AssetDatabase.LoadAssetAtPath<GameObject>(Copy).GetComponent<LevelLoader>();
				if (saved.ActiveDataSource != value)
				{
					return "A loader saved with m_dataSource: " + (int)value + " loads from " + saved.ActiveDataSource + ".";
				}
			}
			LevelLoader loader = AssetDatabase.LoadAssetAtPath<GameObject>(Copy).GetComponent<LevelLoader>();
			if (loader.BakedLevel == null)
			{
				return "A switched copy of " + Loader + " refers to no baked level.";
			}
			return BakedLevelLoader.Validate(BakedLevelLoader.Table.Of(loader.BakedLevel), loader.SceneName);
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

	private static T PrefabComponent<T>(string path) where T : Component
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
		return prefab != null ? prefab.GetComponent<T>() : null;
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
