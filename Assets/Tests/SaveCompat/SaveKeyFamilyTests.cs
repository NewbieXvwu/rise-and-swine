using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace RiseAndSwine.SaveCompatTests
{
	/// <summary>
	/// Each key family of the save key catalogues (RiseAndSwine.Saves) gives the
	/// text its call sites built before the family existed. The expected side of
	/// every case is the call site's expression, copied verbatim with its
	/// arguments renamed to the family's parameters. The tests cannot reference
	/// Assembly-CSharp, so the families are called by reflection, and a family
	/// without a test here fails EveryKeyFamilyIsCompared.
	/// </summary>
	public sealed class SaveKeyFamilyTests
	{
		private static readonly string[] s_catalogues = { "ProgressKeys", "SettingsKeys", "PrefsKeys", "ProgressTimerIds", "LootCrateSlotValues" };

		// Scene, level, button, sandbox and dessert names as the game has them,
		// plus the empty string and null, which concatenate as empty.
		private static readonly string[] s_names = { "Level_01", "S-F", "R-1", "RaceLevelButton_R-1", "Episode2LevelSelection", "StarBox0", "Cupcake", "daily_challenge_timer", "LootCrateSlot_2", "0042_2026", "a b,c", string.Empty, null };

		private static readonly int[] s_numbers = { 0, 1, 2, 3, 7, 15, 123456, -4, int.MaxValue, int.MinValue };

		private static readonly Type[] s_oneName = { typeof(string) };
		private static readonly Type[] s_twoNames = { typeof(string), typeof(string) };
		private static readonly Type[] s_oneNumber = { typeof(int) };
		private static readonly Type[] s_twoNumbers = { typeof(int), typeof(int) };
		private static readonly Type[] s_nameAndNumber = { typeof(string), typeof(int) };

		// Compared families by signature, so an overload is a family of its own.
		private static readonly HashSet<string> s_compared = new HashSet<string>();

		private static Type CatalogueType(string catalogue) =>
			Type.GetType("RiseAndSwine.Saves." + catalogue + ", Assembly-CSharp", throwOnError: true);

		private static readonly Type s_saveName = CatalogueType("SaveName");
		private static readonly Type[] s_oneSaveName = { s_saveName };
		private static readonly Type[] s_twoSaveNames = { s_saveName, s_saveName };
		private static readonly Type[] s_nameAndSaveName = { typeof(string), s_saveName };
		private static readonly Type[] s_saveNameAndName = { s_saveName, typeof(string) };

		// Values no member of a save name table's enum has.
		private const int Undefined = 99;
		private const int UndefinedNegative = -5;

		// Every value of a save name table's enum, and two undefined ones, which
		// Enum.ToString() writes as numbers.
		private static IEnumerable<object> EnumValues(Type enumType) =>
			Enum.GetValues(enumType).Cast<object>().Concat(new[] { Enum.ToObject(enumType, Undefined), Enum.ToObject(enumType, UndefinedNegative) });

		private static Type TableEnum(string table) =>
			CatalogueType(table).GetMethod("Of", BindingFlags.Public | BindingFlags.Static).GetParameters()[0].ParameterType;

		private static object SaveNameOf(string table, object value) =>
			CatalogueType(table).GetMethod("Of", BindingFlags.Public | BindingFlags.Static).Invoke(null, new[] { value });

		// A family that took an enum's ToString() and now takes the table's
		// SaveName, for every value of the enum.
		private static void CompareEnumNames(string method, string table, Func<string, string> original)
		{
			foreach (object value in EnumValues(TableEnum(table)))
			{
				Assert.That(Family("ProgressKeys", method, s_oneSaveName, SaveNameOf(table, value)), Is.EqualTo(original(value.ToString())), "ProgressKeys." + method + "(" + value + ")");
			}
		}

		private static string Signature(string catalogue, string method, IEnumerable<Type> parameters) =>
			catalogue + "." + method + "(" + string.Join(",", parameters.Select(parameter => parameter.Name)) + ")";

		private static string Family(string catalogue, string method, Type[] signature, params object[] arguments)
		{
			string name = Signature(catalogue, method, signature);
			s_compared.Add(name);
			MethodInfo family = CatalogueType(catalogue).GetMethod(method, BindingFlags.Public | BindingFlags.Static, null, signature, null);
			Assert.That(family, Is.Not.Null, name + " is missing");
			return (string)family.Invoke(null, arguments);
		}

		private static void CompareNames(string catalogue, string method, Func<string, string> original)
		{
			foreach (string name in s_names)
			{
				Assert.That(Family(catalogue, method, s_oneName, name), Is.EqualTo(original(name)), catalogue + "." + method + "(\"" + name + "\")");
			}
		}

		private static void CompareNumbers(string catalogue, string method, Func<int, string> original)
		{
			foreach (int number in s_numbers)
			{
				Assert.That(Family(catalogue, method, s_oneNumber, number), Is.EqualTo(original(number)), catalogue + "." + method + "(" + number + ")");
			}
		}

		[Test]
		public void SingleNameFamiliesMatchTheirCallSites()
		{
			CompareNames("ProgressKeys", "LevelCompleted", levelName => levelName + "_completed");
			CompareNames("ProgressKeys", "LevelStars", levelName => levelName + "_stars");
			CompareNames("ProgressKeys", "BestTime", levelName => levelName + "_time");
			CompareNames("ProgressKeys", "EpisodeThreeStarred", episode => episode + "_3starred");
			CompareNames("ProgressKeys", "CutscenePlayed", cutscene => cutscene + "_played");
			CompareNames("ProgressKeys", "SandboxUnlocked", sandboxIdentifier => "sandbox_unlocked_" + sandboxIdentifier);
			CompareNames("ProgressKeys", "RaceLevelUnlocked", levelIdentifier => "race_level_unlocked_" + levelIdentifier);
			CompareNames("ProgressKeys", "ButtonUnlockState", buttonId => "button_unlock_" + buttonId);
			CompareNames("ProgressKeys", "PartBoxesCollected", levelName => levelName + "_parts");
			CompareNames("ProgressKeys", "Dessert", dessertName => dessertName);
			CompareNames("ProgressKeys", "CustomPartUnlocked", partName => partName);
			// TimeManager passed "date" as GameProgress's timerValue.
			CompareNames("ProgressKeys", "TimerDate", timerId => string.Format("{0}_{1}", timerId, "date"));
			CompareNames("SettingsKeys", "ActivePage", sceneName => sceneName + "_active_page");
			CompareNames("ProgressKeys", "LevelTutorialPromoted", sceneName => string.Format("{0}_{1}", "Tutorial_Promotion_Count", sceneName));
			CompareNames("ProgressKeys", "LevelMechanicPromoted", sceneName => string.Format("{0} {1}", "Mechanic_Promotion_Count", sceneName));
			CompareNames("ProgressKeys", "AutoBuildAvailable", sceneName => sceneName + "_autobuild_available");
			CompareNames("ProgressKeys", "LastLoadedContraptionSlot", sceneName => string.Format("{0}_LastLoadedContraptionSlotIndex", sceneName));
			CompareNames("ProgressKeys", "CakeRaceLastLoadedContraptionSlot", sceneName => string.Format("cr_{0}_LastLoadedContraptionSlotIndex", sceneName));
			CompareNames("ProgressKeys", "CakeRaceSeasonWins", seasonId => string.Format("Season_{0}_wins", seasonId));
			CompareNames("ProgressKeys", "CakeRaceSeasonLosses", seasonId => string.Format("Season_{0}_losses", seasonId));
			// CustomizationManager's new and used marks, by the skin's prefab name.
			CompareNames("ProgressKeys", "CustomPartNew", partName => string.Format("{0}_isNew", partName));
			CompareNames("ProgressKeys", "CustomPartUsed", partName => string.Format("{0}_isUsed", partName));
			// The campaign and menu keys of H3e-4's UI batch.
			CompareNames("ProgressKeys", "DessertPlacement", sceneName => sceneName + "_dessert_placement");
			CompareNames("ProgressKeys", "SecretPlaceDiscovered", sceneName => "SECRET_DISCOVERED_" + sceneName);
			CompareNames("ProgressKeys", "SecretStatueDiscovered", sceneName => "SECRET_DISCOVERED_" + sceneName + "_statue");
			CompareNames("ProgressKeys", "RotationTutorialCompleted", sceneName => sceneName + "_Rotation_Tutorial_Completed");
			CompareNames("ProgressKeys", "CutscenePlayed", sceneName => sceneName + "_played");
			CompareNames("ProgressKeys", "UnlockShown", name => string.Format("UnlockShown_{0}", name));
			CompareNames("ProgressKeys", "PartSecretFound", key => key);
			CompareNames("ProgressKeys", "OneTimeCutsceneShown", saveId => saveId);
		}

		[Test]
		public void NumberedFamiliesMatchTheirCallSites()
		{
			CompareNumbers("ProgressKeys", "MinimumLockedLevel", episode => "MinimumLockedLevel" + episode);
			CompareNumbers("ProgressKeys", "LootCrateSlot", index => string.Format("LootCrateSlot_{0}", index));
			CompareNumbers("ProgressKeys", "CakeRacePersonalBestReplay", trackIndex => string.Format("cake_race_track_{0}_pb_replay", trackIndex));
			// DailyChallenge's save, load and delete of the challenge at an index.
			CompareNumbers("ProgressKeys", "DailyChallengeLevelName", index => string.Format("DailyChallenge_{0}_LevelName", index));
			CompareNumbers("ProgressKeys", "DailyChallengeEpisodeIndex", index => string.Format("DailyChallenge_{0}_EpisodeIndex", index));
			CompareNumbers("ProgressKeys", "DailyChallengeLevelIndex", index => string.Format("DailyChallenge_{0}_LevelIndex", index));
			CompareNumbers("ProgressKeys", "DailyChallengePositionIndex", index => string.Format("DailyChallenge_{0}_PositionIndex", index));
			CompareNumbers("ProgressKeys", "DailyChallengeCollected", index => string.Format("DailyChallenge_{0}_Collected", index));
			CompareNumbers("ProgressKeys", "DailyChallengeRevealed", index => string.Format("DailyChallenge_{0}_Revealed", index));
			CompareNumbers("ProgressKeys", "DailyChallengeAdRevealed", index => string.Format("DailyChallenge_{0}_AdRevealed", index));
			// The data format 1 upgrade passes the sandbox number as i.ToString().
			foreach (int i in s_numbers)
			{
				Assert.That(Family("ProgressKeys", "SandboxUnlocked", s_oneName, i.ToString()), Is.EqualTo("sandbox_unlocked_" + i.ToString()));
				Assert.That(Family("ProgressKeys", "NumberedSandboxUnlocked", s_oneName, i.ToString()), Is.EqualTo("sandbox_unlocked_S-" + i.ToString()));
				Assert.That(Family("ProgressKeys", "LegacySandboxButtonUnlockState", s_oneName, i.ToString()), Is.EqualTo("button_unlock_SandboxLevelButton_" + i.ToString()));
			}
		}

		[Test]
		public void TwoPartFamiliesMatchTheirCallSites()
		{
			foreach (string levelName in s_names)
			{
				foreach (string second in s_names)
				{
					Assert.That(Family("ProgressKeys", "SandboxStar", s_twoNames, levelName, second), Is.EqualTo(levelName + "_star_" + second));
					Assert.That(Family("ProgressKeys", "PartBoxCollected", s_twoNames, levelName, second), Is.EqualTo(levelName + "_part_" + second));
					// PartBox.OnDataLoaded built the same two keys with string.Format.
					Assert.That(Family("ProgressKeys", "SandboxStar", s_twoNames, levelName, second), Is.EqualTo(string.Format("{0}_star_{1}", levelName, second)));
					Assert.That(Family("ProgressKeys", "PartBoxCollected", s_twoNames, levelName, second), Is.EqualTo(string.Format("{0}_part_{1}", levelName, second)));
				}
				foreach (int challengeNumber in s_numbers)
				{
					Assert.That(Family("ProgressKeys", "Challenge", s_nameAndNumber, levelName, challengeNumber), Is.EqualTo(levelName + "_challenge_" + challengeNumber));
				}
				// The data format 4 upgrade wrote the challenge numbers as constants.
				Assert.That(Family("ProgressKeys", "Challenge", s_nameAndNumber, levelName, 1), Is.EqualTo(levelName + "_challenge_" + 1));
				Assert.That(Family("ProgressKeys", "Challenge", s_nameAndNumber, levelName, 2), Is.EqualTo(levelName + "_challenge_" + 2));
			}
			foreach (int episodeIndex in s_numbers)
			{
				foreach (int row in s_numbers)
				{
					Assert.That(Family("ProgressKeys", "RowUnlockStarEffect", s_twoNumbers, episodeIndex, row), Is.EqualTo(string.Concat(new object[]
					{
						"star_effect_ep_",
						episodeIndex,
						"_row_",
						row
					})));
				}
			}
			// CakeRaceMode.GetCurrentSeasonID.
			foreach (int week in s_numbers)
			{
				foreach (int year in s_numbers)
				{
					Assert.That(Family("ProgressKeys", "CakeRaceSeasonId", s_twoNumbers, week, year), Is.EqualTo(string.Format("{0:0000}_{1:0000}", week, year)));
				}
			}
		}

		// The families of H3e-3, each with the expression of its call sites, in
		// which the table's text stands for the enum's ToString().
		[Test]
		public void EnumNameFamiliesMatchTheirCallSites()
		{
			CompareEnumNames("CrateAmount", "LootCrateSaveNames", crateType => string.Format("Crate_amount_{0}", crateType));
			CompareEnumNames("CratesCollected", "LootCrateSaveNames", lootCrateType => lootCrateType + "_crates_collected");
			CompareEnumNames("CraftCount", "PartTierSaveNames", partTier => "CraftCount" + partTier);
			foreach (object crateType in EnumValues(TableEnum("LootCrateSaveNames")))
			{
				foreach (string crateId in s_names)
				{
					Assert.That(Family("ProgressKeys", "FreeCrateCollected", s_nameAndSaveName, crateId, SaveNameOf("LootCrateSaveNames", crateType)),
						Is.EqualTo(crateId + crateType.ToString()));
				}
			}
			foreach (object experienceType in EnumValues(TableEnum("ExperienceSaveNames")))
			{
				foreach (string identifier in s_names)
				{
					Assert.That(Family("ProgressKeys", "ExperienceGiven", s_saveNameAndName, SaveNameOf("ExperienceSaveNames", experienceType), identifier),
						Is.EqualTo(string.Format("exp_{0}{1}", experienceType.ToString(), identifier)));
				}
			}
		}

		private static readonly Type s_legacyPartIds = Type.GetType("RiseAndSwine.Parts.LegacyPartIds, Assembly-CSharp", throwOnError: true);
		// The part enum, from the type of the table row's LegacyType: its own
		// name changed at I2-6 (BasePart.PartType became LegacyPartType).
		private static readonly Type s_partType = Type.GetType("RiseAndSwine.Parts.LegacyPartIds+Row, Assembly-CSharp", throwOnError: true)
			.GetProperty("LegacyType")?.PropertyType is { IsEnum: true } partType
			? partType
			: throw new InvalidOperationException("LegacyPartIds.Row.LegacyType is missing or not the part enum; update SaveKeyFamilyTests");

		// Every value of LegacyPartType, MAX included, and two undefined
		// ones, each with a save name from LegacyPartIds: the enum overload's,
		// and for a value with an ID (Unknown is None) also the ID overload's.
		// The call sites built the part keys from the enum value's ToString().
		private static IEnumerable<(object Value, object SaveName)> PartSaveNames()
		{
			MethodInfo toId = s_legacyPartIds.GetMethod("ToId", new[] { typeof(int) });
			Assert.That(toId, Is.Not.Null, "LegacyPartIds.ToId(int) is missing");
			MethodInfo byEnum = s_legacyPartIds.GetMethod("SaveName", new[] { s_partType });
			MethodInfo byId = s_legacyPartIds.GetMethod("SaveName", new[] { toId.ReturnType });
			Assert.That(byEnum, Is.Not.Null, "LegacyPartIds.SaveName(LegacyPartType) is missing");
			Assert.That(byId, Is.Not.Null, "LegacyPartIds.SaveName(ResourceId) is missing");
			foreach (object value in EnumValues(s_partType))
			{
				yield return (value, byEnum.Invoke(null, new[] { value }));
				// MAX and the undefined values have no ID; ToId would log an error.
				if (Enum.IsDefined(s_partType, value) && value.ToString() != "MAX")
				{
					yield return (value, byId.Invoke(null, new[] { toId.Invoke(null, new object[] { Convert.ToInt32(value) }) }));
				}
			}
		}

		// The part key families of I2-5d (the resource IDs note), each with the
		// expression of its call sites, in which the part's save name stands
		// for the enum's ToString().
		[Test]
		public void PartFamiliesMatchTheirCallSites()
		{
			foreach ((object value, object saveName) in PartSaveNames())
			{
				string part = value.ToString();
				Assert.That(Family("ProgressKeys", "SandboxParts", s_oneSaveName, saveName), Is.EqualTo("part_" + part), "SandboxParts " + part);
				Assert.That(Family("ProgressKeys", "SandboxPartsUnlocked", s_oneSaveName, saveName), Is.EqualTo("part_unlocked_" + part), "SandboxPartsUnlocked " + part);
				Assert.That(Family("ProgressKeys", "PredefinedRewardGiven", s_oneSaveName, saveName), Is.EqualTo("Pre_RewardGiven_" + part), "PredefinedRewardGiven " + part);
				Assert.That(Family("ProgressKeys", "PartTutorialShown", s_oneSaveName, saveName), Is.EqualTo("IsPartTutorialShown_" + part), "PartTutorialShown " + part);
				Assert.That(Family("SettingsKeys", "LastUsedCustomPart", s_oneSaveName, saveName), Is.EqualTo("LastUsed_" + part), "LastUsedCustomPart " + part);
				foreach (string name in s_names)
				{
					Assert.That(Family("ProgressKeys", "LevelSandboxParts", s_nameAndSaveName, name, saveName), Is.EqualTo(name + "_part_" + part));
					Assert.That(Family("ProgressKeys", "LevelSandboxPartsUnlocked", s_nameAndSaveName, name, saveName), Is.EqualTo(name + "_part_unlocked_" + part));
					Assert.That(Family("ProgressKeys", "RaceLevelPartUnlocked", s_nameAndSaveName, name, saveName), Is.EqualTo("race_level_part_unlocked_" + name + "_" + part));
				}
			}
		}

		// The loot crate slot values: the two the slots wrote with the enums'
		// ToString(), and the restored value written back from the parts read.
		[Test]
		public void SlotValuesMatchTheirCallSites()
		{
			foreach (object state in EnumValues(TableEnum("LootCrateSlotStateSaveNames")))
			{
				foreach (object crateType in EnumValues(TableEnum("LootCrateSaveNames")))
				{
					object stateName = SaveNameOf("LootCrateSlotStateSaveNames", state);
					object crateName = SaveNameOf("LootCrateSaveNames", crateType);
					Assert.That(Family("LootCrateSlotValues", "Slot", s_twoSaveNames, stateName, crateName),
						Is.EqualTo(string.Format("{0},{1}", state.ToString(), crateType.ToString())));
					Assert.That(Family("LootCrateSlotValues", "NewSlot", s_twoSaveNames, stateName, crateName),
						Is.EqualTo(string.Format("{0},{1},{2}", state.ToString(), crateType.ToString(), "new")));
				}
			}
			foreach (string state in s_names)
			{
				foreach (string crateType in s_names)
				{
					Assert.That(Family("LootCrateSlotValues", "Restored", s_twoNames, state, crateType), Is.EqualTo(string.Format("{0},{1}", state, crateType)));
				}
			}
		}

		[Test]
		public void EveryKeyFamilyIsCompared()
		{
			SingleNameFamiliesMatchTheirCallSites();
			NumberedFamiliesMatchTheirCallSites();
			TwoPartFamiliesMatchTheirCallSites();
			EnumNameFamiliesMatchTheirCallSites();
			PartFamiliesMatchTheirCallSites();
			SlotValuesMatchTheirCallSites();
			List<string> families = s_catalogues
				.SelectMany(catalogue => CatalogueType(catalogue).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
					.Select(method => Signature(catalogue, method.Name, method.GetParameters().Select(parameter => parameter.ParameterType))))
				.ToList();
			Assert.That(families.Where(family => !s_compared.Contains(family)), Is.Empty, "a key family without a comparison");
		}
	}
}
