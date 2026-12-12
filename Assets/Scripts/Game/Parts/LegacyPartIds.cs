using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using RiseAndSwine.Modding;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>
	/// The frozen table between the game's own part integers and names
	/// (<see cref="LegacyPartType" />) and part resource IDs. Contraption
	/// XML, level data, prefabs and assets store the integer and save keys are
	/// built from the name, so every old value enters and leaves through this
	/// table only (resource IDs note, I2).
	/// </summary>
	/// <remarks>
	/// The rows are literals, in ascending integer order, and match
	/// tools/namecheck/expected/legacy-part-ids.txt: namecheck checks that
	/// every enum member except Unknown and MAX has exactly one row with its
	/// own integer and name, and that a row is never removed or changed, so an
	/// ID is never reused. <c>Unknown</c> is <see cref="ResourceId.None" /> in
	/// both directions; <c>MAX</c> is not a part and has no row. Building the
	/// table only parses its IDs: it calls no Unity API and no
	/// <c>UnityEngine.Random</c>.
	/// </remarks>
	public static class LegacyPartIds
	{
		// Basket and JetEngine have no prefab but stay: the table covers every
		// integer data may hold, not the parts that exist.
		private static readonly Row[] s_rows =
		{
			new Row(1, "Balloon", "rs:balloon"),
			new Row(2, "Balloons2", "rs:balloons_2"),
			new Row(3, "Balloons3", "rs:balloons_3"),
			new Row(4, "Fan", "rs:fan"),
			new Row(5, "WoodenFrame", "rs:wooden_frame"),
			new Row(6, "Bellows", "rs:bellows"),
			new Row(7, "CartWheel", "rs:cart_wheel"),
			new Row(8, "Basket", "rs:basket"),
			new Row(9, "Sandbag", "rs:sandbag"),
			new Row(10, "Pig", "rs:pig"),
			new Row(11, "Sandbag2", "rs:sandbag_2"),
			new Row(12, "Sandbag3", "rs:sandbag_3"),
			new Row(13, "Propeller", "rs:propeller"),
			new Row(14, "Wings", "rs:wings"),
			new Row(15, "Tailplane", "rs:tailplane"),
			new Row(16, "Engine", "rs:engine"),
			new Row(17, "Rocket", "rs:rocket"),
			new Row(18, "MetalFrame", "rs:metal_frame"),
			new Row(19, "SmallWheel", "rs:small_wheel"),
			new Row(20, "MetalWing", "rs:metal_wing"),
			new Row(21, "MetalTail", "rs:metal_tail"),
			new Row(22, "Rotor", "rs:rotor"),
			new Row(23, "MotorWheel", "rs:motor_wheel"),
			new Row(24, "TNT", "rs:tnt"),
			new Row(25, "EngineSmall", "rs:engine_small"),
			new Row(26, "EngineBig", "rs:engine_big"),
			new Row(27, "NormalWheel", "rs:normal_wheel"),
			new Row(28, "Spring", "rs:spring"),
			new Row(29, "Umbrella", "rs:umbrella"),
			new Row(30, "Rope", "rs:rope"),
			new Row(31, "CokeBottle", "rs:coke_bottle"),
			new Row(32, "KingPig", "rs:king_pig"),
			new Row(33, "RedRocket", "rs:red_rocket"),
			new Row(34, "SodaBottle", "rs:soda_bottle"),
			new Row(35, "PoweredUmbrella", "rs:powered_umbrella"),
			new Row(36, "Egg", "rs:egg"),
			new Row(37, "JetEngine", "rs:jet_engine"),
			new Row(38, "ObsoleteWheel", "rs:obsolete_wheel"),
			new Row(39, "SpringBoxingGlove", "rs:spring_boxing_glove"),
			new Row(40, "StickyWheel", "rs:sticky_wheel"),
			new Row(41, "GrapplingHook", "rs:grappling_hook"),
			new Row(42, "Pumpkin", "rs:pumpkin"),
			new Row(43, "Kicker", "rs:kicker"),
			new Row(44, "Gearbox", "rs:gearbox"),
			new Row(45, "GoldenPig", "rs:golden_pig"),
			new Row(46, "PointLight", "rs:point_light"),
			new Row(47, "SpotLight", "rs:spot_light"),
			new Row(48, "TimeBomb", "rs:time_bomb"),
		};

		private static readonly ReadOnlyCollection<Row> s_inLegacyOrder = new ReadOnlyCollection<Row>(s_rows);
		// Indexed by the stored integer, so ToId, which the contraption
		// migration calls per part, is an array read. A slot without a row
		// holds ResourceId.None.
		private static readonly ResourceId[] s_idByInteger = new ResourceId[s_rows[s_rows.Length - 1].Integer + 1];
		private static readonly Dictionary<string, Row> s_bySaveName = new Dictionary<string, Row>(StringComparer.Ordinal);
		private static readonly Dictionary<ResourceId, Row> s_byId = new Dictionary<ResourceId, Row>();

		static LegacyPartIds()
		{
			// Lookups only: nothing enumerates these dictionaries, so no order
			// depends on a hash.
			foreach (Row row in s_rows)
			{
				s_idByInteger[row.Integer] = row.Id;
				s_bySaveName.Add(row.SaveName, row);
				s_byId.Add(row.Id, row);
			}
		}

		/// <summary>The 48 rows, in ascending order of their integers.</summary>
		public static IReadOnlyList<Row> InLegacyOrder => s_inLegacyOrder;

		/// <summary>
		/// The ID of a stored part integer. <c>0</c> (Unknown) is
		/// <see cref="ResourceId.None" />; any other integer without a row
		/// logs an error and returns <see cref="ResourceId.None" />.
		/// </summary>
		public static ResourceId ToId(int integer)
		{
			if (integer == (int)LegacyPartType.Unknown)
			{
				return ResourceId.None;
			}
			// The unsigned compare also rejects negative integers.
			if ((uint)integer < (uint)s_idByInteger.Length && s_idByInteger[integer].IsValid)
			{
				return s_idByInteger[integer];
			}
			Debug.LogError($"{nameof(LegacyPartIds)}: {integer} is not a part integer.");
			return ResourceId.None;
		}

		/// <summary>The ID of a <see cref="LegacyPartType" /> value, as <see cref="ToId(int)" />.</summary>
		public static ResourceId ToId(LegacyPartType type)
		{
			return ToId((int)type);
		}

		/// <summary>
		/// The enum value to store for <paramref name="id" />.
		/// <see cref="ResourceId.None" /> is <c>Unknown</c>. An ID without a
		/// row, such as a mod's part, returns false and <c>Unknown</c>
		/// without logging; the caller decides what to do with it.
		/// </summary>
		public static bool TryToLegacy(ResourceId id, out LegacyPartType type)
		{
			// A mod's part has no row: false tells the caller, which decides.
			if (s_byId.TryGetValue(id, out Row row))
			{
				type = row.LegacyType;
				return true;
			}
			type = LegacyPartType.Unknown;
			return id == ResourceId.None;
		}

		/// <summary>
		/// The integer contraption XML stores for <paramref name="id" />.
		/// <see cref="ResourceId.None" /> is <c>0</c> (Unknown). An ID without
		/// a row, such as a mod's part, logs an error and returns <c>0</c>.
		/// </summary>
		public static int ToInteger(ResourceId id)
		{
			if (s_byId.TryGetValue(id, out Row row))
			{
				return row.Integer;
			}
			if (id != ResourceId.None)
			{
				Debug.LogError($"{nameof(LegacyPartIds)}: '{id}' is not one of the game's own parts and has no part integer.");
			}
			return (int)LegacyPartType.Unknown;
		}

		/// <summary>
		/// The enum member name of <paramref name="id" />, which save keys are
		/// built from (<c>part_Balloon</c>, <c>ProgressKeys.SandboxParts</c>).
		/// <see cref="ResourceId.None" /> is <c>Unknown</c>, as
		/// <c>LegacyPartType.Unknown.ToString()</c> was. An ID without a row
		/// logs an error and gives an empty name.
		/// </summary>
		/// <remarks>
		/// Besides the save name tables (LootCrateSaveNames and the others),
		/// only the two SaveName methods here may make a SaveName
		/// (tools/namecheck, SaveNameTables).
		/// </remarks>
		public static SaveName SaveName(ResourceId id)
		{
			if (s_byId.TryGetValue(id, out Row row))
			{
				return new SaveName(row.SaveName);
			}
			if (id == ResourceId.None)
			{
				return new SaveName(nameof(LegacyPartType.Unknown));
			}
			Debug.LogError($"{nameof(LegacyPartIds)}: '{id}' is not one of the game's own parts and has no save name.");
			return new SaveName(string.Empty);
		}

		/// <summary>
		/// The save name of an enum value, for the keys only the enum can name:
		/// <c>MAX</c>, which the cheat menu's "Unlimited sandbox parts" writes
		/// as <c>part_MAX</c>, has no row and no ID. A row's value is its name;
		/// any other value is its <c>ToString()</c>, the text the keys were
		/// built from (<c>Unknown</c>, <c>MAX</c>, or a number no member has).
		/// </summary>
		public static SaveName SaveName(LegacyPartType type)
		{
			int integer = (int)type;
			// The unsigned compare also rejects negative integers.
			if ((uint)integer < (uint)s_idByInteger.Length && s_idByInteger[integer].IsValid)
			{
				return new SaveName(s_byId[s_idByInteger[integer]].SaveName);
			}
			return new SaveName(type.ToString());
		}

		/// <summary>
		/// The ID of an enum member name, compared ordinally. <c>Unknown</c>
		/// is <see cref="ResourceId.None" />; any other name without a row
		/// (<c>MAX</c>, a number) logs an error and returns
		/// <see cref="ResourceId.None" />. Callers that accept numbers keep
		/// parsing them themselves.
		/// </summary>
		public static ResourceId FromSaveName(string saveName)
		{
			if (saveName != null && s_bySaveName.TryGetValue(saveName, out Row row))
			{
				return row.Id;
			}
			if (saveName == nameof(LegacyPartType.Unknown))
			{
				return ResourceId.None;
			}
			Debug.LogError($"{nameof(LegacyPartIds)}: '{saveName}' is not a part name.");
			return ResourceId.None;
		}

		/// <summary>One row of the table: a stored integer, its enum member name and its ID.</summary>
		public readonly struct Row
		{
			internal Row(int integer, string saveName, string id)
			{
				Integer = integer;
				SaveName = saveName;
				Id = ResourceId.Parse(id);
			}

			/// <summary>The integer contraption XML, level data and assets store.</summary>
			public int Integer { get; }

			/// <summary>The enum value of <see cref="Integer" />.</summary>
			public LegacyPartType LegacyType => (LegacyPartType)Integer;

			/// <summary>The enum member name save keys are built from.</summary>
			public string SaveName { get; }

			/// <summary>The part's resource ID.</summary>
			public ResourceId Id { get; }
		}
	}
}
