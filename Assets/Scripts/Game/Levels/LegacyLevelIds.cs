using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>
	/// The frozen table between the game's own levels and their resource IDs
	/// (the level and episode definitions note, I3). Save keys are built from
	/// a level's scene name (<c>Level_05_stars</c>), sandbox and race keys from
	/// their identifiers (<c>sandbox_unlocked_S-1</c>), and daily challenges
	/// and cake race tracks store a level's index in its episode, so every old
	/// value enters and leaves through this table only.
	/// </summary>
	/// <remarks>
	/// The rows are literals, episode by episode in the order the episodes
	/// are registered (<see cref="LegacyEpisodeIds" />) and each episode's
	/// levels in their order, and match
	/// tools/namecheck/expected/legacy-level-ids.txt: namecheck checks that
	/// a row is never removed or changed, so an ID is never reused. The
	/// identifier is empty for a main episode's level. Building the table only
	/// parses its IDs: it calls no Unity API and no <c>UnityEngine.Random</c>.
	/// </remarks>
	public static class LegacyLevelIds
	{
		private static readonly Row[] s_rows =
		{
			new Row("rs:episode_1/level_21", "Level_21", "", 0),
			new Row("rs:episode_1/level_05", "Level_05", "", 1),
			new Row("rs:episode_1/test28", "test28", "", 2),
			new Row("rs:episode_1/level_20", "Level_20", "", 3),
			new Row("rs:episode_1/level_23", "Level_23", "", 4),
			new Row("rs:episode_1/level_49", "Level_49", "", 5),
			new Row("rs:episode_1/test02", "test02", "", 6),
			new Row("rs:episode_1/level_22", "Level_22", "", 7),
			new Row("rs:episode_1/test05", "test05", "", 8),
			new Row("rs:episode_1/test29", "test29", "", 9),
			new Row("rs:episode_1/test51", "test51", "", 10),
			new Row("rs:episode_1/test31", "test31", "", 11),
			new Row("rs:episode_1/level_17", "Level_17", "", 12),
			new Row("rs:episode_1/test11", "test11", "", 13),
			new Row("rs:episode_1/test33", "test33", "", 14),
			new Row("rs:episode_1/level_24", "Level_24", "", 15),
			new Row("rs:episode_1/level_25", "Level_25", "", 16),
			new Row("rs:episode_1/level_14", "Level_14", "", 17),
			new Row("rs:episode_1/test13", "test13", "", 18),
			new Row("rs:episode_1/level_27", "Level_27", "", 19),
			new Row("rs:episode_1/level_26", "Level_26", "", 20),
			new Row("rs:episode_1/level_15", "Level_15", "", 21),
			new Row("rs:episode_1/test21", "test21", "", 22),
			new Row("rs:episode_1/level_18", "Level_18", "", 23),
			new Row("rs:episode_1/test34", "test34", "", 24),
			new Row("rs:episode_1/test35", "test35", "", 25),
			new Row("rs:episode_1/test39", "test39", "", 26),
			new Row("rs:episode_1/test40", "test40", "", 27),
			new Row("rs:episode_1/test36", "test36", "", 28),
			new Row("rs:episode_1/test37", "test37", "", 29),
			new Row("rs:episode_1/test22", "test22", "", 30),
			new Row("rs:episode_1/test25", "test25", "", 31),
			new Row("rs:episode_1/test26", "test26", "", 32),
			new Row("rs:episode_1/test23", "test23", "", 33),
			new Row("rs:episode_1/level_29", "Level_29", "", 34),
			new Row("rs:episode_1/test41", "test41", "", 35),
			new Row("rs:episode_1/test43", "test43", "", 36),
			new Row("rs:episode_1/test44", "test44", "", 37),
			new Row("rs:episode_1/test45", "test45", "", 38),
			new Row("rs:episode_1/test42", "test42", "", 39),
			new Row("rs:episode_1/level_30", "Level_30", "", 40),
			new Row("rs:episode_1/test47", "test47", "", 41),
			new Row("rs:episode_1/level_31", "Level_31", "", 42),
			new Row("rs:episode_1/level_32", "Level_32", "", 43),
			new Row("rs:episode_1/level_33", "Level_33", "", 44),
			new Row("rs:episode_3/level_01", "Level_01", "", 0),
			new Row("rs:episode_3/level_16", "Level_16", "", 1),
			new Row("rs:episode_3/level_02", "Level_02", "", 2),
			new Row("rs:episode_3/level_03", "Level_03", "", 3),
			new Row("rs:episode_3/level_35", "Level_35", "", 4),
			new Row("rs:episode_3/level_04", "Level_04", "", 5),
			new Row("rs:episode_3/test03", "test03", "", 6),
			new Row("rs:episode_3/level_07", "Level_07", "", 7),
			new Row("rs:episode_3/level_12", "Level_12", "", 8),
			new Row("rs:episode_3/level_34", "Level_34", "", 9),
			new Row("rs:episode_3/test49", "test49", "", 10),
			new Row("rs:episode_3/test01", "test01", "", 11),
			new Row("rs:episode_3/test48", "test48", "", 12),
			new Row("rs:episode_3/level_11", "Level_11", "", 13),
			new Row("rs:episode_3/level_36", "Level_36", "", 14),
			new Row("rs:episode_3/test14", "test14", "", 15),
			new Row("rs:episode_3/test17", "test17", "", 16),
			new Row("rs:episode_3/level_37", "Level_37", "", 17),
			new Row("rs:episode_3/test06", "test06", "", 18),
			new Row("rs:episode_3/test18", "test18", "", 19),
			new Row("rs:episode_3/level_38", "Level_38", "", 20),
			new Row("rs:episode_3/level_39", "Level_39", "", 21),
			new Row("rs:episode_3/level_40", "Level_40", "", 22),
			new Row("rs:episode_3/level_41", "Level_41", "", 23),
			new Row("rs:episode_3/test50", "test50", "", 24),
			new Row("rs:episode_3/level_09", "Level_09", "", 25),
			new Row("rs:episode_3/level_19", "Level_19", "", 26),
			new Row("rs:episode_3/test04", "test04", "", 27),
			new Row("rs:episode_3/level_42", "Level_42", "", 28),
			new Row("rs:episode_3/level_48", "Level_48", "", 29),
			new Row("rs:episode_3/level_44", "Level_44", "", 30),
			new Row("rs:episode_3/level_46", "Level_46", "", 31),
			new Row("rs:episode_3/level_45", "Level_45", "", 32),
			new Row("rs:episode_3/level_47", "Level_47", "", 33),
			new Row("rs:episode_3/test12", "test12", "", 34),
			new Row("rs:episode_3/level_06", "Level_06", "", 35),
			new Row("rs:episode_3/test07", "test07", "", 36),
			new Row("rs:episode_3/level_08", "Level_08", "", 37),
			new Row("rs:episode_3/test10", "test10", "", 38),
			new Row("rs:episode_3/test09", "test09", "", 39),
			new Row("rs:episode_3/test08", "test08", "", 40),
			new Row("rs:episode_3/level_13", "Level_13", "", 41),
			new Row("rs:episode_3/test27", "test27", "", 42),
			new Row("rs:episode_3/level_10", "Level_10", "", 43),
			new Row("rs:episode_3/test16", "test16", "", 44),
			new Row("rs:episode_4/level_43", "Level_43", "", 0),
			new Row("rs:episode_4/level_51", "Level_51", "", 1),
			new Row("rs:episode_4/scenario_11", "scenario_11", "", 2),
			new Row("rs:episode_4/test20", "test20", "", 3),
			new Row("rs:episode_4/test15", "test15", "", 4),
			new Row("rs:episode_4/scenario_18", "scenario_18", "", 5),
			new Row("rs:episode_4/level_53", "Level_53", "", 6),
			new Row("rs:episode_4/level_52", "Level_52", "", 7),
			new Row("rs:episode_4/level_54", "Level_54", "", 8),
			new Row("rs:episode_4/test59", "test59", "", 9),
			new Row("rs:episode_4/scenario_03", "scenario_03", "", 10),
			new Row("rs:episode_4/test52", "test52", "", 11),
			new Row("rs:episode_4/scenario_20", "scenario_20", "", 12),
			new Row("rs:episode_4/test54", "test54", "", 13),
			new Row("rs:episode_4/test53", "test53", "", 14),
			new Row("rs:episode_4/scenario_22", "scenario_22", "", 15),
			new Row("rs:episode_4/scenario_16", "scenario_16", "", 16),
			new Row("rs:episode_4/scenario_12", "scenario_12", "", 17),
			new Row("rs:episode_4/scenario_14", "scenario_14", "", 18),
			new Row("rs:episode_4/scenario_15", "scenario_15", "", 19),
			new Row("rs:episode_4/scenario_32", "scenario_32", "", 20),
			new Row("rs:episode_4/scenario_33", "scenario_33", "", 21),
			new Row("rs:episode_4/scenario_40", "scenario_40", "", 22),
			new Row("rs:episode_4/track_07", "track_07", "", 23),
			new Row("rs:episode_4/track_05", "track_05", "", 24),
			new Row("rs:episode_4/scenario_54", "scenario_54", "", 25),
			new Row("rs:episode_4/scenario_53", "scenario_53", "", 26),
			new Row("rs:episode_4/scenario_52", "scenario_52", "", 27),
			new Row("rs:episode_4/scenario_51", "scenario_51", "", 28),
			new Row("rs:episode_4/scenario_49", "scenario_49", "", 29),
			new Row("rs:episode_4/scenario_35", "scenario_35", "", 30),
			new Row("rs:episode_4/scenario_36", "scenario_36", "", 31),
			new Row("rs:episode_4/scenario_39", "scenario_39", "", 32),
			new Row("rs:episode_4/scenario_56", "scenario_56", "", 33),
			new Row("rs:episode_4/track_03", "track_03", "", 34),
			new Row("rs:episode_4/scenario_29", "scenario_29", "", 35),
			new Row("rs:episode_4/scenario_27", "scenario_27", "", 36),
			new Row("rs:episode_4/scenario_28", "scenario_28", "", 37),
			new Row("rs:episode_4/scenario_25", "scenario_25", "", 38),
			new Row("rs:episode_4/scenario_30", "scenario_30", "", 39),
			new Row("rs:episode_4/scenario_38", "scenario_38", "", 40),
			new Row("rs:episode_4/scenario_41", "scenario_41", "", 41),
			new Row("rs:episode_4/scenario_42", "scenario_42", "", 42),
			new Row("rs:episode_4/scenario_50", "scenario_50", "", 43),
			new Row("rs:episode_4/track_06", "track_06", "", 44),
			new Row("rs:episode_2/scenario_69", "scenario_69", "", 0),
			new Row("rs:episode_2/scenario_70", "scenario_70", "", 1),
			new Row("rs:episode_2/scenario_73", "scenario_73", "", 2),
			new Row("rs:episode_2/scenario_71", "scenario_71", "", 3),
			new Row("rs:episode_2/track_18", "track_18", "", 4),
			new Row("rs:episode_2/scenario_59", "scenario_59", "", 5),
			new Row("rs:episode_2/scenario_60", "scenario_60", "", 6),
			new Row("rs:episode_2/scenario_61", "scenario_61", "", 7),
			new Row("rs:episode_2/scenario_63", "scenario_63", "", 8),
			new Row("rs:episode_2/scenario_62", "scenario_62", "", 9),
			new Row("rs:episode_2/course_02", "course_02", "", 10),
			new Row("rs:episode_2/scenario_75", "scenario_75", "", 11),
			new Row("rs:episode_2/scenario_72", "scenario_72", "", 12),
			new Row("rs:episode_2/track_21", "track_21", "", 13),
			new Row("rs:episode_2/track_22", "track_22", "", 14),
			new Row("rs:episode_2/scenario_85", "scenario_85", "", 15),
			new Row("rs:episode_2/scenario_88", "scenario_88", "", 16),
			new Row("rs:episode_2/scenario_91", "scenario_91", "", 17),
			new Row("rs:episode_2/scenario_94", "scenario_94", "", 18),
			new Row("rs:episode_2/scenario_93", "scenario_93", "", 19),
			new Row("rs:episode_2/scenario_86", "scenario_86", "", 20),
			new Row("rs:episode_2/scenario_87", "scenario_87", "", 21),
			new Row("rs:episode_2/scenario_92", "scenario_92", "", 22),
			new Row("rs:episode_2/scenario_90", "scenario_90", "", 23),
			new Row("rs:episode_2/scenario_89", "scenario_89", "", 24),
			new Row("rs:episode_2/scenario_58", "scenario_58", "", 25),
			new Row("rs:episode_2/track_14", "track_14", "", 26),
			new Row("rs:episode_2/track_25", "track_25", "", 27),
			new Row("rs:episode_2/course_04", "course_04", "", 28),
			new Row("rs:episode_2/scenario_76", "scenario_76", "", 29),
			new Row("rs:episode_2/track_20", "track_20", "", 30),
			new Row("rs:episode_2/scenario_74", "scenario_74", "", 31),
			new Row("rs:episode_2/scenario_82", "scenario_82", "", 32),
			new Row("rs:episode_2/track_31", "track_31", "", 33),
			new Row("rs:episode_2/scenario_84", "scenario_84", "", 34),
			new Row("rs:episode_2/track_29", "track_29", "", 35),
			new Row("rs:episode_2/scenario_67", "scenario_67", "", 36),
			new Row("rs:episode_2/scenario_80", "scenario_80", "", 37),
			new Row("rs:episode_2/track_27", "track_27", "", 38),
			new Row("rs:episode_2/scenario_77", "scenario_77", "", 39),
			new Row("rs:episode_2/track_28", "track_28", "", 40),
			new Row("rs:episode_2/scenario_81", "scenario_81", "", 41),
			new Row("rs:episode_2/track_12", "track_12", "", 42),
			new Row("rs:episode_2/scenario_79", "scenario_79", "", 43),
			new Row("rs:episode_2/scenario_65", "scenario_65", "", 44),
			new Row("rs:episode_5/scenario_55", "scenario_55", "", 0),
			new Row("rs:episode_5/scenario_45", "scenario_45", "", 1),
			new Row("rs:episode_5/scenario_26", "scenario_26", "", 2),
			new Row("rs:episode_5/scenario_44", "scenario_44", "", 3),
			new Row("rs:episode_5/scenario_46", "scenario_46", "", 4),
			new Row("rs:episode_5/scenario_24", "scenario_24", "", 5),
			new Row("rs:episode_5/track_04", "track_04", "", 6),
			new Row("rs:episode_5/scenario_37", "scenario_37", "", 7),
			new Row("rs:episode_5/scenario_21", "scenario_21", "", 8),
			new Row("rs:episode_5/scenario_97", "scenario_97", "", 9),
			new Row("rs:episode_5/scenario_02", "scenario_02", "", 10),
			new Row("rs:episode_5/test55", "test55", "", 11),
			new Row("rs:episode_5/test57", "test57", "", 12),
			new Row("rs:episode_5/scenario_31", "scenario_31", "", 13),
			new Row("rs:episode_5/scenario_10", "scenario_10", "", 14),
			new Row("rs:episode_5/test30", "test30", "", 15),
			new Row("rs:episode_5/track_13", "track_13", "", 16),
			new Row("rs:episode_5/scenario_83", "scenario_83", "", 17),
			new Row("rs:episode_5/scenario_05", "scenario_05", "", 18),
			new Row("rs:episode_5/scenario_08", "scenario_08", "", 19),
			new Row("rs:episode_5/scenario_100", "scenario_100", "", 20),
			new Row("rs:episode_5/scenario_09", "scenario_09", "", 21),
			new Row("rs:episode_5/scenario_78", "scenario_78", "", 22),
			new Row("rs:episode_5/scenario_13", "scenario_13", "", 23),
			new Row("rs:episode_5/scenario_06", "scenario_06", "", 24),
			new Row("rs:episode_5/scenario_95", "scenario_95", "", 25),
			new Row("rs:episode_5/scenario_96", "scenario_96", "", 26),
			new Row("rs:episode_5/scenario_98", "scenario_98", "", 27),
			new Row("rs:episode_5/track_30", "track_30", "", 28),
			new Row("rs:episode_5/scenario_99", "scenario_99", "", 29),
			new Row("rs:episode_6/episode_6_level_1", "episode_6_level_1", "", 0),
			new Row("rs:episode_6/episode_6_level_2", "episode_6_level_2", "", 1),
			new Row("rs:episode_6/episode_6_level_3", "episode_6_level_3", "", 2),
			new Row("rs:episode_6/episode_6_level_4", "episode_6_level_4", "", 3),
			new Row("rs:episode_6/episode_6_level_i", "episode_6_level_I", "", 4),
			new Row("rs:episode_6/episode_6_level_5", "episode_6_level_5", "", 5),
			new Row("rs:episode_6/episode_6_level_6", "episode_6_level_6", "", 6),
			new Row("rs:episode_6/episode_6_level_7", "episode_6_level_7", "", 7),
			new Row("rs:episode_6/episode_6_level_8", "episode_6_level_8", "", 8),
			new Row("rs:episode_6/episode_6_level_ii", "episode_6_level_II", "", 9),
			new Row("rs:episode_6/episode_6_level_9", "episode_6_level_9", "", 10),
			new Row("rs:episode_6/episode_6_level_10", "episode_6_level_10", "", 11),
			new Row("rs:episode_6/episode_6_level_11", "episode_6_level_11", "", 12),
			new Row("rs:episode_6/episode_6_level_12", "episode_6_level_12", "", 13),
			new Row("rs:episode_6/episode_6_level_iii", "episode_6_level_III", "", 14),
			new Row("rs:episode_6/episode_6_level_13", "episode_6_level_13", "", 15),
			new Row("rs:episode_6/episode_6_level_14", "episode_6_level_14", "", 16),
			new Row("rs:episode_6/episode_6_level_15", "episode_6_level_15", "", 17),
			new Row("rs:episode_6/episode_6_level_16", "episode_6_level_16", "", 18),
			new Row("rs:episode_6/episode_6_level_iv", "episode_6_level_IV", "", 19),
			new Row("rs:episode_6/episode_6_level_17", "episode_6_level_17", "", 20),
			new Row("rs:episode_6/episode_6_level_18", "episode_6_level_18", "", 21),
			new Row("rs:episode_6/episode_6_level_19", "episode_6_level_19", "", 22),
			new Row("rs:episode_6/episode_6_level_20", "episode_6_level_20", "", 23),
			new Row("rs:episode_6/episode_6_level_v", "episode_6_level_V", "", 24),
			new Row("rs:episode_6/episode_6_level_21", "episode_6_level_21", "", 25),
			new Row("rs:episode_6/episode_6_level_22", "episode_6_level_22", "", 26),
			new Row("rs:episode_6/episode_6_level_23", "episode_6_level_23", "", 27),
			new Row("rs:episode_6/episode_6_level_24", "episode_6_level_24", "", 28),
			new Row("rs:episode_6/episode_6_level_vi", "episode_6_level_VI", "", 29),
			new Row("rs:episode_6/episode_6_level_25", "episode_6_level_25", "", 30),
			new Row("rs:episode_6/episode_6_level_26", "episode_6_level_26", "", 31),
			new Row("rs:episode_6/episode_6_level_27", "episode_6_level_27", "", 32),
			new Row("rs:episode_6/episode_6_level_28", "episode_6_level_28", "", 33),
			new Row("rs:episode_6/episode_6_level_vii", "episode_6_level_VII", "", 34),
			new Row("rs:episode_6/episode_6_level_29", "episode_6_level_29", "", 35),
			new Row("rs:episode_6/episode_6_level_30", "episode_6_level_30", "", 36),
			new Row("rs:episode_6/episode_6_level_31", "episode_6_level_31", "", 37),
			new Row("rs:episode_6/episode_6_level_32", "episode_6_level_32", "", 38),
			new Row("rs:episode_6/episode_6_level_viii", "episode_6_level_VIII", "", 39),
			new Row("rs:episode_6/episode_6_level_33", "episode_6_level_33", "", 40),
			new Row("rs:episode_6/episode_6_level_34", "episode_6_level_34", "", 41),
			new Row("rs:episode_6/episode_6_level_35", "episode_6_level_35", "", 42),
			new Row("rs:episode_6/episode_6_level_36", "episode_6_level_36", "", 43),
			new Row("rs:episode_6/episode_6_level_ix", "episode_6_level_IX", "", 44),
			new Row("rs:race/level_race_04", "Level_Race_04", "R-1", 0),
			new Row("rs:race/level_race_05", "Level_Race_05", "R-2", 1),
			new Row("rs:race/level_race_06", "Level_Race_06", "R-3", 2),
			new Row("rs:race/level_race_01", "Level_Race_01", "R-4", 3),
			new Row("rs:race/level_race_02", "Level_Race_02", "R-5", 4),
			new Row("rs:race/level_race_03", "Level_Race_03", "R-6", 5),
			new Row("rs:race/level_race_07", "Level_Race_07", "R-7", 6),
			new Row("rs:race/level_race_08", "Level_Race_08", "R-8", 7),
			new Row("rs:sandbox/level_sandbox_04", "Level_Sandbox_04", "S-1", 0),
			new Row("rs:sandbox/level_sandbox_02", "Level_Sandbox_02", "S-2", 1),
			new Row("rs:sandbox/level_sandbox_03", "Level_Sandbox_03", "S-3", 2),
			new Row("rs:sandbox/level_sandbox_05", "Level_Sandbox_05", "S-4", 3),
			new Row("rs:sandbox/level_sandbox_07", "Level_Sandbox_07", "S-5", 4),
			new Row("rs:sandbox/level_sandbox_08", "Level_Sandbox_08", "S-6", 5),
			new Row("rs:sandbox/level_sandbox_01", "Level_Sandbox_01", "S-S", 6),
			new Row("rs:sandbox/level_sandbox_06", "Level_Sandbox_06", "S-F", 7),
			new Row("rs:sandbox/level_sandbox_09", "Level_Sandbox_09", "S-7", 8),
			new Row("rs:sandbox/level_sandbox_10", "Level_Sandbox_10", "S-8", 9),
			new Row("rs:sandbox/mmsandbox", "MMSandbox", "S-M", 10),
			new Row("rs:sandbox/episode_6_tower_sandbox", "Episode_6_Tower Sandbox", "S-9", 11),
			new Row("rs:sandbox/episode_6_dark_sandbox", "Episode_6_Dark Sandbox", "S-D", 12),
			new Row("rs:sandbox/episode_6_ice_sandbox", "Episode_6_Ice Sandbox", "S-10", 13),
		};

		private static readonly ReadOnlyCollection<Row> s_inTableOrder = new ReadOnlyCollection<Row>(s_rows);
		private static readonly Dictionary<string, Row> s_bySceneName = new Dictionary<string, Row>(StringComparer.Ordinal);
		private static readonly Dictionary<ResourceId, Row> s_byId = new Dictionary<ResourceId, Row>();

		static LegacyLevelIds()
		{
			// Lookups only: nothing enumerates these dictionaries, so no order
			// depends on a hash.
			foreach (Row row in s_rows)
			{
				s_bySceneName.Add(row.SceneName, row);
				s_byId.Add(row.Id, row);
			}
		}

		/// <summary>The rows, in table order.</summary>
		public static IReadOnlyList<Row> InTableOrder => s_inTableOrder;

		/// <summary>
		/// The ID of the level whose scene is <paramref name="sceneName" />,
		/// compared ordinally, or false and <see cref="ResourceId.None" />
		/// without logging; the caller decides what a missing level means.
		/// </summary>
		public static bool TryFromSceneName(string sceneName, out ResourceId id)
		{
			if (sceneName != null && s_bySceneName.TryGetValue(sceneName, out Row row))
			{
				id = row.Id;
				return true;
			}
			id = ResourceId.None;
			return false;
		}

		/// <summary>
		/// The ID of the level whose scene is <paramref name="sceneName" />.
		/// A scene name without a row logs an error and returns
		/// <see cref="ResourceId.None" />.
		/// </summary>
		public static ResourceId FromSceneName(string sceneName)
		{
			if (TryFromSceneName(sceneName, out ResourceId id))
			{
				return id;
			}
			Debug.LogError($"{nameof(LegacyLevelIds)}: '{sceneName}' is not one of the game's own levels.");
			return ResourceId.None;
		}

		/// <summary>
		/// The row of <paramref name="id" />. An ID without a row, such as a
		/// mod's level, returns false without logging.
		/// </summary>
		public static bool TryGetRow(ResourceId id, out Row row)
		{
			return s_byId.TryGetValue(id, out row);
		}

		/// <summary>
		/// The scene name of <paramref name="level" />, which its save keys
		/// are built from. A level without a row, such as a mod's, logs an
		/// error and returns null.
		/// </summary>
		public static string SceneName(this LevelDefinition level)
		{
			return GetRow(level).SceneName;
		}

		/// <summary>
		/// The identifier of a sandbox or race level (<c>S-1</c>,
		/// <c>R-1</c>), or the empty string for a main episode's level. A
		/// level without a row logs an error and returns null.
		/// </summary>
		public static string Identifier(this LevelDefinition level)
		{
			return GetRow(level).Identifier;
		}

		private static Row GetRow(LevelDefinition level)
		{
			if (level != null && s_byId.TryGetValue(level.Id, out Row row))
			{
				return row;
			}
			Debug.LogError($"{nameof(LegacyLevelIds)}: '{(level != null ? level.Id.ToString() : "null")}' is not one of the game's own levels.");
			return default;
		}

		/// <summary>One row of the table.</summary>
		public readonly struct Row
		{
			internal Row(string id, string sceneName, string identifier, int index)
			{
				Id = ResourceId.Parse(id);
				SceneName = sceneName;
				Identifier = identifier;
				Index = index;
			}

			/// <summary>The level's resource ID.</summary>
			public ResourceId Id { get; }

			/// <summary>The level's scene name, which save keys are built from.</summary>
			public string SceneName { get; }

			/// <summary>A sandbox's or race level's identifier (<c>S-1</c>, <c>R-1</c>); empty for a main episode's level.</summary>
			public string Identifier { get; }

			/// <summary>The level's index in its episode's list.</summary>
			public int Index { get; }
		}
	}
}
