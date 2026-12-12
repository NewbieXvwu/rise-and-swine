#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// The samples the resource IDs note (I2-1b) records from the enum-based code
	/// before any I2-5 batch moves that code to ResourceId: every later batch must
	/// reproduce them byte for byte. Each sample is plain text, so a difference
	/// reads as a diff. The EditMode tests cannot reference Assembly-CSharp; they
	/// call this editor-only class through reflection.
	///
	/// Begin binds the game's static state to a sandbox: the GameData asset, the
	/// progress and settings of a test profile folder, the app config, and the
	/// singletons the samples call (created on a hidden object, without Awake,
	/// which would call DontDestroyOnLoad). End restores every one of them, so
	/// the Editor is left as it was.
	/// </summary>
	public static class PartSampleTestSupport
	{
		private const string GameDataPath = "Assets/ScriptableObject/GameData.asset";
		private const string ProgressKey = "56SA%FG42Dv5#4aG67f2";
		private const string ContraptionKey = "3b91A049Ca7HvSjhxT35";
		private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
		private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

		// A level name only labels the save keys and the contraption file it saves.
		private const string SampleLevel = "Level_22";

		// A race level identifier only labels the race level part keys.
		private const string SampleRaceLevel = "R-1";

		// A part number no member of the enum has.
		private const int UndefinedPart = 99;

		// Which parts the progress sample marks: unlocked globally and in the
		// level, shown with the unlock animation when added to the level, and
		// given as a predefined reward. Each key family is then written for
		// some parts and not for others.
		private const int UnlockedEvery = 4;
		private const int LevelUnlockedEvery = 5;
		private const int LevelAnimatedEvery = 3;
		private const int GivenEvery = 3;

		// The blueprint the save operations store as a contraption: all part
		// kinds of the sandbox menu contraption.
		private const string SampleBlueprint = "Assets/Resources/menucontraptions/c1.bytes";

		// Progress.dat starts with the SHA1 of the ciphertext.
		private const int ProgressHashLength = 20;

		// Every third skin is unlocked before the draws, and three rounds of draws
		// use up the predefined rewards.
		private const int UnlockEvery = 3;
		private const int DrawRounds = 3;

		private const int SaveTraceSeed = 20181205;
		private const int SandboxPartsAdded = 3;
		private const int RopesUnlocked = 4;
		private const int LevelRopesUnlocked = 5;
		private const int SavedSkinCycle = 3;
		private const int StandInFrequency = 44100;

		// The loot crate slot prefab and the slot the slot trace uses.
		private const string SlotPrefab = "Assets/Prefab/Slot.prefab";
		private const int TraceSlot = 0;

		// The icon data SpriteIconData.Instance loads.
		private const string SpriteIconDataResource = "Utility/SpriteIconData";

		// Saved slot values a slot restores: new slots, whose two parts are
		// written back as read; names in other cases, with spaces and as
		// numbers; and values that read as an empty slot and are deleted.
		// None needs a state the trace cannot show (Locked localizes its label)
		// or a crate type without a crate prefab.
		private static readonly string[] s_restoredSlotValues =
		{
			"Inactive,wood,new", "Inactive,Wood,new", "inactive, Wood ,new", "Inactive,WOOD", "Unlocked,gold", "unlocked,Wood", "3,Wood", "Inactive,+2",
			"Empty,Wood,new", "Inactive,None,new", "Bogus,Wood,new", "Inactive,Bogus", "Inactive,-1", "Inactive", string.Empty,
		};

		// Saved slot values the main menu's crate hint reads.
		private static readonly string[] s_hintSlotValues =
		{
			"Unlocked,Wood", "Unlocked,gold", "Unlocked, Gold ", "Unlocked,+3", "Unlocked,Bogus", "Unlocked", "unlocked,Wood", "3,Wood", " Unlocked,Wood", "Inactive,Wood,new",
		};

		// PlayFab seeds of the king's favourite: small ones, and the extremes.
		private static readonly int[] s_favoriteSeeds = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 42, 1234567, 20181205, int.MaxValue, -1, int.MinValue };

		// The samples are keyed by the part type's legacy integer and reach the
		// part type API by reflection: tools/namecheck's known-part-type-uses.txt
		// is a fixed boundary, so no file outside it names the enum. An I2 step that changes
		// one of these signatures changes its lookup here, and the samples stay.
		// Since I2-7a a part stores its ID (BasePart.m_partId); a sample sets
		// the ID of the value, as a prefab of that type stores it.
		private static readonly Type s_partType = typeof(LegacyPartIds.Row).GetProperty(nameof(LegacyPartIds.Row.LegacyType))?.PropertyType is { IsEnum: true } partType
			? partType
			: throw new InvalidOperationException("LegacyPartIds.Row.LegacyType is missing or not the part enum; update PartSampleTestSupport");
		private static readonly FieldInfo s_partIdField = Found(typeof(BasePart).GetField("m_partId", BindingFlags.Instance | BindingFlags.NonPublic), "BasePart.m_partId");
		private static readonly FieldInfo s_partBoxType = typeof(PartBox).GetField(nameof(PartBox.partType));
		private static readonly MethodInfo s_saveNameOfValue = typeof(LegacyPartIds).GetMethod(nameof(LegacyPartIds.SaveName), new[] { s_partType });

		// The part key methods of progress and rewards (I2-5d) take a
		// ResourceId; AddSandboxParts and GetSandboxPartCount keep an overload
		// that takes the enum, for MAX (the cheat menu's part_MAX), which has
		// no ID. Each is called through PartMethod.Call: the ID overload for a
		// value with an ID (Unknown is None), otherwise the overload that takes
		// the enum or, for the race level keys, the member name. Before I2-5d
		// only the second exists, so the samples call the same keys before and
		// after. GetLastUsedPartIndex, the level GetSandboxPartCount and both
		// GetUnlockedSandboxPartCount have lost their enum overloads (I2-6b);
		// the values without an ID read their keys through LastUsedPartIndex,
		// UnlockedSandboxPartCount, LevelSandboxPartCount and
		// LevelUnlockedSandboxPartCount.
		private static readonly PartMethod s_addSandboxParts = new PartMethod("GameProgress.AddSandboxParts(part, int, bool)", 0,
			part => typeof(GameProgress).GetMethod(nameof(GameProgress.AddSandboxParts), new[] { part, typeof(int), typeof(bool) }));
		private static readonly PartMethod s_addLevelSandboxParts = new PartMethod("GameProgress.AddSandboxParts(string, part, int, bool)", 1,
			part => typeof(GameProgress).GetMethod(nameof(GameProgress.AddSandboxParts), new[] { typeof(string), part, typeof(int), typeof(bool) }));
		private static readonly PartMethod s_setUnlockedSandboxParts = new PartMethod("GameProgress.SetUnlockedSandboxPartCount(part, int)", 0,
			part => typeof(GameProgress).GetMethod(nameof(GameProgress.SetUnlockedSandboxPartCount), new[] { part, typeof(int) }));
		private static readonly PartMethod s_setLevelUnlockedSandboxParts = new PartMethod("GameProgress.SetUnlockedSandboxPartCount(string, part, int)", 1,
			part => typeof(GameProgress).GetMethod(nameof(GameProgress.SetUnlockedSandboxPartCount), new[] { typeof(string), part, typeof(int) }));
		private static readonly PartMethod s_sandboxParts = new PartMethod("GameProgress.GetSandboxPartCount(part)", 0,
			part => typeof(GameProgress).GetMethod(nameof(GameProgress.GetSandboxPartCount), new[] { part }));
		private static readonly PartMethod s_levelSandboxParts = new PartMethod("GameProgress.GetSandboxPartCount(string, part)", 1,
			part => typeof(GameProgress).GetMethod(nameof(GameProgress.GetSandboxPartCount), new[] { typeof(string), part }));
		private static readonly PartMethod s_unlockedSandboxParts = new PartMethod("GameProgress.GetUnlockedSandboxPartCount(part)", 0,
			part => typeof(GameProgress).GetMethod(nameof(GameProgress.GetUnlockedSandboxPartCount), new[] { part }));
		private static readonly PartMethod s_levelUnlockedSandboxParts = new PartMethod("GameProgress.GetUnlockedSandboxPartCount(string, part)", 1,
			part => typeof(GameProgress).GetMethod(nameof(GameProgress.GetUnlockedSandboxPartCount), new[] { typeof(string), part }));
		private static readonly PartMethod s_setRaceLevelPart = new PartMethod("GameProgress.SetRaceLevelPartUnlocked", 1,
			part => typeof(GameProgress).GetMethod(nameof(GameProgress.SetRaceLevelPartUnlocked), new[] { typeof(string), part, typeof(bool) }));
		private static readonly PartMethod s_raceLevelPart = new PartMethod("GameProgress.GetRaceLevelPartUnlocked", 1,
			part => typeof(GameProgress).GetMethod(nameof(GameProgress.GetRaceLevelPartUnlocked), new[] { typeof(string), part }));
		private static readonly PartMethod s_setLastUsed = new PartMethod("CustomizationManager.SetLastUsedPartIndex", 0,
			part => typeof(CustomizationManager).GetMethod(nameof(CustomizationManager.SetLastUsedPartIndex), new[] { part, typeof(int) }));
		private static readonly PartMethod s_getLastUsed = new PartMethod("CustomizationManager.GetLastUsedPartIndex", 0,
			part => typeof(CustomizationManager).GetMethod(nameof(CustomizationManager.GetLastUsedPartIndex), new[] { part }));
		private static readonly PartMethod s_customPartsOfTier = new PartMethod("CustomizationManager.GetCustomParts(part, tier, bool)", 0,
			part => typeof(CustomizationManager).GetMethod(nameof(CustomizationManager.GetCustomParts), new[] { part, typeof(BasePart.PartTier), typeof(bool) }));
		private static readonly PartMethod s_customParts = new PartMethod("CustomizationManager.GetCustomParts(part, bool)", 0,
			part => typeof(CustomizationManager).GetMethod(nameof(CustomizationManager.GetCustomParts), new[] { part, typeof(bool) }));
		private static readonly PartMethod s_rewardGiven = new PartMethod("PredefinedRewards.GetRewardGiven", 0,
			part => typeof(PredefinedRewards).GetMethod("GetRewardGiven", Private, null, new[] { part }, null));
		private static readonly PartMethod s_setRewardGiven = new PartMethod("PredefinedRewards.SetRewardGiven", 0,
			part => typeof(PredefinedRewards).GetMethod("SetRewardGiven", Private, null, new[] { part, typeof(bool) }, null));

		private static Sandbox s_sandbox;

		// Fails with the names of the part type API lookups above that found
		// nothing, before a sample calls one of them.
		private static void RequirePartApi()
		{
			var lookups = new (bool Found, string Name)[]
			{
				(s_partBoxType != null, "PartBox.partType"),
				(s_saveNameOfValue != null, "LegacyPartIds.SaveName(part type)"),
			};
			string[] missing = lookups.Where(lookup => !lookup.Found).Select(lookup => lookup.Name)
				.Concat(new[]
				{
					s_addSandboxParts, s_addLevelSandboxParts, s_setUnlockedSandboxParts, s_setLevelUnlockedSandboxParts, s_sandboxParts, s_levelSandboxParts,
					s_unlockedSandboxParts, s_levelUnlockedSandboxParts, s_setRaceLevelPart, s_raceLevelPart, s_setLastUsed, s_getLastUsed, s_customPartsOfTier,
					s_customParts, s_rewardGiven, s_setRewardGiven,
				}.Where(method => !method.Exists).Select(method => method.Name))
				.ToArray();
			Require(missing.Length == 0, "Not found: " + string.Join(", ", missing) + "; update the lookups in PartSampleTestSupport");
		}

		// A member the samples reach by reflection, or an error naming it.
		private static T Found<T>(T member, string name) where T : MemberInfo
		{
			Require(member != null, name + " was not found; the part samples use it");
			return member;
		}

		public static void Begin(string profileDirectory)
		{
			if (s_sandbox != null)
			{
				End();
			}
			s_sandbox = new Sandbox(Path.GetFullPath(profileDirectory));
		}

		public static void End()
		{
			Sandbox sandbox = s_sandbox;
			s_sandbox = null;
			sandbox?.Dispose();
		}

		// One line per part type value, 0 to MAX: the five if-chains of the
		// resource IDs note and LevelManager.SetAutoBuildOrder, each given that
		// value. The three part chains select a sound; the column names the
		// CommonAudio field they selected.
		public static string PerValueSamples()
		{
			Sandbox sandbox = RequireSandbox();
			RequirePartApi();
			var text = new StringBuilder();
			text.Append("# value name | BaseType | gadget button order type | Engine sound (plain, Alien tag) | fan sound (Regular, Legendary tier) | cart wheel sound | SetAutoBuildOrder x order of [WoodenFrame, v, WoodenFrame, v, WoodenFrame]\n");
			foreach (int value in PartValues())
			{
				text.Append(value).Append(' ').Append(PartName(value))
					.Append(" | ").Append(ById(value, BasePart.BaseType))
					.Append(" | ").Append(ById(value, InGameFlightMenu.CombinedTypeForGadgetButtonOrdering))
					.Append(" | ").Append(EngineSound(sandbox, value, false)).Append(", ").Append(EngineSound(sandbox, value, true))
					.Append(" | ").Append(FanSound(sandbox, value, BasePart.PartTier.Regular)).Append(", ").Append(FanSound(sandbox, value, BasePart.PartTier.Legendary))
					.Append(" | ").Append(CartWheelSound(sandbox, value))
					.Append(" | ").Append(AutoBuildOrder(sandbox, value))
					.Append('\n');
			}
			return text.ToString();
		}

		// Every shipped blueprint (each .bytes under Assets whose root is
		// ContraptionDataset, test fixtures left out) after SetAutoBuildOrder, the
		// order the pig mechanic builds it in. The strict physics replay builds
		// blueprints in file order and never runs this.
		public static string BlueprintAutoBuildOrder()
		{
			Sandbox sandbox = RequireSandbox();
			var text = new StringBuilder();
			text.Append("# blueprint | partType,x,y of each unit after LevelManager.SetAutoBuildOrder\n");
			foreach (string path in BlueprintPaths())
			{
				TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
				Require(asset != null, "Could not load the blueprint " + path);
				ContraptionDataset data = WPFPrefs.LoadContraptionDataset(asset);
				sandbox.LevelManager.SetAutoBuildOrder(data);
				text.Append(path).Append(" |");
				foreach (ContraptionDataset.ContraptionDatasetUnit unit in data.ContraptionDatasetList)
				{
					text.Append(' ').Append(unit.partType.ToString(CultureInfo.InvariantCulture))
						.Append(',').Append(unit.x.ToString(CultureInfo.InvariantCulture))
						.Append(',').Append(unit.y.ToString(CultureInfo.InvariantCulture));
				}
				text.Append('\n');
			}
			return text.ToString();
		}

		// The reward draws: from a seeded global Random, three rounds of the three
		// CustomizationManager draws for every tier, with and without onlyLocked,
		// and PredefinedRewards.GetReward for every tier, each with the part drawn
		// and the Random state after it; then the king's favourite for a list of
		// PlayFab seeds; then the progress the draws wrote. A third of the skins
		// is unlocked first, so onlyLocked and the Locked flag filter something.
		public static string LootDraws(int seed)
		{
			Sandbox sandbox = RequireSandbox();
			var text = new StringBuilder();
			int index = 0;
			int unlocked = 0;
			foreach (CustomPartInfo info in WPFMonoBehaviour.gameData.m_customParts)
			{
				if (info == null || info.PartList == null)
				{
					continue;
				}
				foreach (BasePart part in info.PartList)
				{
					if (index++ % UnlockEvery == 0)
					{
						GameProgress.SetBool(ProgressKeys.CustomPartUnlocked(part.name), true, GameProgress.Location.Local);
						unlocked++;
					}
				}
			}
			text.Append("unlocked ").Append(unlocked).Append(" of ").Append(index).Append(" skins\n");
			UnityEngine.Random.InitState(seed);
			text.Append("seed ").Append(seed).Append(' ').Append(RandomState()).Append('\n');
			for (int round = 0; round < DrawRounds; round++)
			{
				foreach (BasePart.PartTier tier in Tiers())
				{
					foreach (bool onlyLocked in new[] { false, true })
					{
						string suffix = " " + tier + (onlyLocked ? " locked" : " any");
						Draw(text, round, "loot-crate" + suffix, () => CustomizationManager.GetRandomLootCrateRewardPartFromTier(tier, onlyLocked));
						Draw(text, round, "craftable" + suffix, () => CustomizationManager.GetRandomCraftablePartFromTier(tier, onlyLocked));
						Draw(text, round, "random" + suffix, () => CustomizationManager.GetRandomPartFromTier(tier, onlyLocked));
					}
				}
				foreach (BasePart.PartTier tier in Tiers())
				{
					Draw(text, round, "predefined " + tier, () => Singleton<PredefinedRewards>.Instance.GetReward(tier, out BasePart part) ? part : null);
				}
			}
			MethodInfo updateRandomPart = Found(typeof(CakeRaceKingsFavorite).GetMethod("UpdateRandomPart", Private), "CakeRaceKingsFavorite.UpdateRandomPart");
			foreach (int favoriteSeed in s_favoriteSeeds)
			{
				updateRandomPart.Invoke(sandbox.KingsFavorite, new object[] { favoriteSeed });
				text.Append("kings-favorite ").Append(favoriteSeed).Append(" -> ").Append(Describe(sandbox.KingsFavorite.CurrentFavorite))
					.Append(" | ").Append(RandomState()).Append('\n');
			}
			Require(GameProgressData().Save(), "Could not save the sample progress");
			text.Append("== Progress.dat\n").Append(ProgressText(Path.Combine(sandbox.Profile, "Progress.dat")));
			return text.ToString();
		}

		// The save operation trace (the resource IDs note's "save operation
		// comparison", also the H3e-0 operation trace of the save DTOs note): a
		// fixed sequence of the operations that read or write part keys, run on
		// the profile Begin bound, then every file of the profile, decrypted.
		// Settings files and contraptions are written with CRLF line ends; the
		// text normalizes them, and each file's SHA-256 pins its exact bytes.
		public static string SaveOperationTrace()
		{
			Sandbox sandbox = RequireSandbox();
			RequirePartApi();
			var text = new StringBuilder();

			text.Append("== part keys in the input\n");
			foreach (string line in PartKeys(sandbox.Profile))
			{
				text.Append(line).Append('\n');
			}

			text.Append("== sandbox parts\n");
			foreach (string type in new[] { "Balloon", "WoodenFrame", "Pig", "TimeBomb", "MAX" })
			{
				text.Append("AddSandboxParts ").Append(type).Append(' ').Append(SandboxPartsAdded).Append(" -> ").Append(s_addSandboxParts.Call(null, PartValue(type), SandboxPartsAdded, true)).Append('\n');
				text.Append("AddSandboxParts ").Append(SampleLevel).Append(' ').Append(type).Append(" 2 -> ")
					.Append(s_addLevelSandboxParts.Call(null, PartValue(type), SampleLevel, 2, false)).Append('\n');
			}
			s_setUnlockedSandboxParts.Call(null, PartValue("Rope"), RopesUnlocked);
			s_setLevelUnlockedSandboxParts.Call(null, PartValue("Rope"), SampleLevel, LevelRopesUnlocked);

			text.Append("== cheat: unlimited sandbox parts\n");
			RunCheat("Unlimited sandbox parts");

			text.Append("== skins\n");
			string[] skinned = { "WoodenFrame", "Balloon", "Engine", "Pig" };
			for (int i = 0; i < skinned.Length; i++)
			{
				s_setLastUsed.Call(null, PartValue(skinned[i]), i);
			}

			text.Append("== part tutorials\n");
			foreach (string type in new[] { "Balloon", "Rope", "TimeBomb" })
			{
				var host = new GameObject("Part box sample") { hideFlags = HideFlags.HideAndDontSave };
				try
				{
					PartBox box = host.AddComponent<PartBox>();
					s_partBoxType.SetValue(box, Part(type));
					text.Append(box.TutorialShownKey).Append(" before ").Append(GameProgress.GetBool(box.TutorialShownKey, false, GameProgress.Location.Local, null)).Append('\n');
					GameProgress.SetBool(box.TutorialShownKey, true, GameProgress.Location.Local);
				}
				finally
				{
					UnityEngine.Object.DestroyImmediate(host);
				}
			}

			text.Append("== predefined rewards\n");
			UnityEngine.Random.InitState(SaveTraceSeed);
			for (int round = 0; round < 2; round++)
			{
				foreach (BasePart.PartTier tier in Tiers())
				{
					Draw(text, round, "predefined " + tier, () => Singleton<PredefinedRewards>.Instance.GetReward(tier, out BasePart part) ? part : null);
				}
			}

			text.Append("== contraptions read with the part enum\n");
			string contraptions = Path.Combine(sandbox.Profile, "contraptions");
			if (Directory.Exists(contraptions))
			{
				foreach (string file in Directory.GetFiles(contraptions, "*.contraption").OrderBy(path => path, StringComparer.Ordinal))
				{
					ContraptionDataset data = ReadContraption(file);
					text.Append(Path.GetFileName(file)).Append(':');
					foreach (ContraptionDataset.ContraptionDatasetUnit unit in data.ContraptionDatasetList)
					{
						text.Append(' ').Append(PartName(unit.partType)).Append('/').Append(unit.customPartIndex.ToString(CultureInfo.InvariantCulture));
					}
					text.Append('\n');
				}
			}

			text.Append("== save a contraption\n");
			TextAsset blueprint = AssetDatabase.LoadAssetAtPath<TextAsset>(SampleBlueprint);
			Require(blueprint != null, "Could not load " + SampleBlueprint);
			ContraptionDataset saved = WPFPrefs.LoadContraptionDataset(blueprint);
			for (int i = 0; i < saved.ContraptionDatasetList.Count; i++)
			{
				// Skin positions in the file, as a player's own contraption has them.
				saved.ContraptionDatasetList[i].customPartIndex = i % SavedSkinCycle;
			}
			WPFPrefs.SaveContraptionDataset(SampleLevel, saved);
			text.Append(WPFPrefs.ContraptionFileName(SampleLevel)).Append('\n');

			text.Append("== values read after the operations\n");
			foreach (int type in PartValues())
			{
				text.Append(type).Append(' ').Append(PartName(type))
					.Append(" part ").Append(s_sandboxParts.Call(null, type))
					.Append(" unlocked ").Append(UnlockedSandboxPartCount(type))
					.Append(" level ").Append(LevelSandboxPartCount(type, SampleLevel))
					.Append(" level-unlocked ").Append(LevelUnlockedSandboxPartCount(type, SampleLevel))
					.Append(" last-used ").Append(LastUsedPartIndex(type))
					.Append('\n');
			}

			Require(GameProgressData().Save(), "Could not save the trace progress");
			UserSettings.Save();
			text.Append(ProfileFiles(sandbox.Profile));
			return text.ToString();
		}

		// The part keys and part lookups of progress and rewards (the resource
		// IDs note, I2-5d), from a new save. For Unknown and every table row (0
		// to 48): each part key method of GameProgress and CustomizationManager,
		// the part box tutorial key and the predefined reward keys, each written
		// with values that differ by part, and what reading them gives; the
		// skins CustomizationManager.GetCustomParts finds for every tier, with
		// and without onlyLocked; and the overloads that still take the enum,
		// with MAX and a number no member has. Then what PredefinedRewards
		// reads from a set of app configurations, and the files of the profile,
		// decrypted, which hold every key in the order it was first written.
		public static string ProgressRewardSamples()
		{
			Sandbox sandbox = RequireSandbox();
			RequirePartApi();
			var text = new StringBuilder();
			PredefinedRewards rewards = Singleton<PredefinedRewards>.Instance;

			text.Append("== part keys\n");
			text.Append("# value name | add, level add | set unlocked, level set unlocked | part, unlocked, level part, level unlocked | race before > after | last used before > after | tutorial key | reward given before > after\n");
			foreach (int value in IdValues())
			{
				text.Append(value).Append(' ').Append(PartName(value))
					.Append(" | ").Append(s_addSandboxParts.Call(null, value, value + 1, value % 2 == 0))
					.Append(", ").Append(s_addLevelSandboxParts.Call(null, value, SampleLevel, value + 2, value % LevelAnimatedEvery == 0));
				text.Append(" | ");
				if (value % UnlockedEvery == 0)
				{
					s_setUnlockedSandboxParts.Call(null, value, value * 2);
					text.Append("set");
				}
				text.Append(", ");
				if (value % LevelUnlockedEvery == 0)
				{
					s_setLevelUnlockedSandboxParts.Call(null, value, SampleLevel, value * 2 + 1);
					text.Append("set");
				}
				text.Append(" | ").Append(s_sandboxParts.Call(null, value))
					.Append(", ").Append(UnlockedSandboxPartCount(value))
					.Append(", ").Append(LevelSandboxPartCount(value, SampleLevel))
					.Append(", ").Append(LevelUnlockedSandboxPartCount(value, SampleLevel));
				text.Append(" | ").Append(s_raceLevelPart.Call(null, value, SampleRaceLevel));
				s_setRaceLevelPart.Call(null, value, SampleRaceLevel, value % 2 == 1);
				text.Append(" > ").Append(s_raceLevelPart.Call(null, value, SampleRaceLevel));
				text.Append(" | ").Append(s_getLastUsed.Call(null, value));
				s_setLastUsed.Call(null, value, value % SavedSkinCycle);
				text.Append(" > ").Append(s_getLastUsed.Call(null, value));
				var host = new GameObject("Part box sample") { hideFlags = HideFlags.HideAndDontSave };
				try
				{
					PartBox box = host.AddComponent<PartBox>();
					s_partBoxType.SetValue(box, Part(value));
					text.Append(" | ").Append(box.TutorialShownKey);
				}
				finally
				{
					UnityEngine.Object.DestroyImmediate(host);
				}
				text.Append(" | ").Append(s_rewardGiven.Call(rewards, value));
				s_setRewardGiven.Call(rewards, value, value % GivenEvery == 0);
				text.Append(" > ").Append(s_rewardGiven.Call(rewards, value)).Append('\n');
			}
			text.Append("predefined rewards: given ").Append(Found(typeof(PredefinedRewards).GetProperty("RewardsGiven", Private), "PredefinedRewards.RewardsGiven").GetValue(rewards))
				.Append(", left ").Append(PartLabels((IEnumerable)Found(typeof(PredefinedRewards).GetField("rewards", Private), "PredefinedRewards.rewards").GetValue(rewards))).Append('\n');

			// MAX, the cheat menu's part_MAX, and an undefined number go only
			// through the overloads that take the enum. Level data could hold
			// either in a part box or in a level's parts to unlock, which write
			// their keys through these overloads and the part box's tutorial key.
			// The last used skin key, the level sandbox count and both unlocked
			// counts have no enum overload since I2-6b; their columns read the
			// keys the removed overloads read (LastUsedPartIndex and the
			// *SandboxPartCount helpers).
			text.Append("== part keys of the enum overloads\n");
			foreach (int value in new[] { PartValues().Max(), UndefinedPart })
			{
				text.Append(value).Append(' ').Append(PartName(value))
					.Append(" | ").Append(s_addSandboxParts.Call(null, value, value, true))
					.Append(", ").Append(s_addLevelSandboxParts.Call(null, value, SampleLevel, value + 1, true))
					.Append(" | ").Append(s_sandboxParts.Call(null, value))
					.Append(", ").Append(UnlockedSandboxPartCount(value))
					.Append(", ").Append(LevelSandboxPartCount(value, SampleLevel))
					.Append(", ").Append(LevelUnlockedSandboxPartCount(value, SampleLevel))
					.Append(" | ").Append(LastUsedPartIndex(value));
				var host = new GameObject("Part box sample") { hideFlags = HideFlags.HideAndDontSave };
				try
				{
					PartBox box = host.AddComponent<PartBox>();
					s_partBoxType.SetValue(box, Part(value));
					text.Append(" | ").Append(box.TutorialShownKey).Append('\n');
				}
				finally
				{
					UnityEngine.Object.DestroyImmediate(host);
				}
			}

			text.Append("== custom parts\n");
			text.Append("# value name onlyLocked | the skins of each tier, then of every tier\n");
			int index = 0;
			foreach (CustomPartInfo info in WPFMonoBehaviour.gameData.m_customParts)
			{
				foreach (BasePart part in info?.PartList ?? new List<BasePart>())
				{
					if (index++ % UnlockEvery == 0)
					{
						GameProgress.SetBool(ProgressKeys.CustomPartUnlocked(part.name), true, GameProgress.Location.Local);
					}
				}
			}
			foreach (int value in IdValues())
			{
				foreach (bool onlyLocked in new[] { false, true })
				{
					text.Append(value).Append(' ').Append(PartName(value)).Append(' ').Append(onlyLocked ? "locked" : "any");
					foreach (BasePart.PartTier tier in Tiers())
					{
						text.Append(" | ").Append(tier).Append(':').Append(PartNames((IEnumerable)s_customPartsOfTier.Call(null, value, tier, onlyLocked)));
					}
					text.Append(" | all:").Append(PartNames((IEnumerable)s_customParts.Call(null, value, onlyLocked))).Append('\n');
				}
			}

			text.Append("== predefined reward configurations\n");
			text.Append(PredefinedRewardConfigurations(sandbox));

			Require(GameProgressData().Save(), "Could not save the sample progress");
			UserSettings.Save();
			text.Append(ProfileFiles(sandbox.Profile));
			return text.ToString();
		}

		// PredefinedRewards.Initialize on app configurations that differ in the
		// two sections it reads: each time a new component, never awake, reads
		// the configuration manager the sandbox holds, which gets the shipped
		// configuration back at the end. Each line is whether it initialized,
		// the first reward, the amount and the rewards it kept. Every reward
		// named here exists; a number no member has, or MAX, is left out: it
		// has no ID, so I2-5d reads its given mark under Unknown and logs an
		// error (the resource IDs note).
		private static string PredefinedRewardConfigurations(Sandbox sandbox)
		{
			GameConfigurationManager configuration = Singleton<GameConfigurationManager>.Instance;
			MethodInfo load = Found(typeof(GameConfigurationManager).GetMethod("OnDataLoaded", Private), "GameConfigurationManager.OnDataLoaded");
			MethodInfo initialize = Found(typeof(PredefinedRewards).GetMethod("Initialize", Private), "PredefinedRewards.Initialize");
			FieldInfo firstReward = Found(typeof(PredefinedRewards).GetField("firstReward", Private), "PredefinedRewards.firstReward");
			FieldInfo rewardList = Found(typeof(PredefinedRewards).GetField("rewards", Private), "PredefinedRewards.rewards");
			FieldInfo amount = Found(typeof(PredefinedRewards).GetField("rewardsAmount", Private), "PredefinedRewards.rewardsAmount");
			var text = new StringBuilder();
			try
			{
				foreach ((string label, string first, string[] list, string listAmount) in s_rewardConfigurations)
				{
					// Both sections are always there: Initialize reads a missing one
					// as null and throws.
					var firstSection = new Dictionary<string, object>();
					if (first != null)
					{
						firstSection["reward"] = first;
					}
					var sections = new Dictionary<string, object> { ["first_predefined_reward"] = firstSection };
					var listSection = new Dictionary<string, object>();
					for (int i = 0; i < list.Length; i++)
					{
						if (list[i] != null)
						{
							listSection["reward_" + i.ToString(CultureInfo.InvariantCulture)] = list[i];
						}
					}
					if (listAmount != null)
					{
						listSection["amount"] = listAmount;
					}
					sections["predefined_rewards"] = listSection;
					load.Invoke(configuration, new object[] { sections });
					var host = new GameObject("Predefined rewards sample") { hideFlags = HideFlags.HideAndDontSave };
					try
					{
						PredefinedRewards rewards = host.AddComponent<PredefinedRewards>();
						initialize.Invoke(rewards, null);
						text.Append(label).Append(" -> initialized ").Append(rewards.Initialized)
							.Append(", first ").Append(PartLabel(firstReward.GetValue(rewards)))
							.Append(", amount ").Append(amount.GetValue(rewards))
							.Append(", rewards ").Append(PartLabels((IEnumerable)rewardList.GetValue(rewards))).Append('\n');
					}
					finally
					{
						UnityEngine.Object.DestroyImmediate(host);
					}
				}
			}
			finally
			{
				string rawConfig = Resources.Load<TextAsset>("rawAppConfig").text;
				Require(AppConfigJson.TryReadSection(rawConfig, "gameconfiguration", out object section), "rawAppConfig has no gameconfiguration section");
				load.Invoke(configuration, new[] { section });
			}
			return text.ToString();
		}

		// The predefined reward configurations: a label, the first reward (null
		// for none), the rewards (null for a missing one) and the amount (null
		// for none).
		private static readonly (string Label, string First, string[] Rewards, string Amount)[] s_rewardConfigurations =
		{
			("shipped", "Pig", new[] { "WoodenFrame", "MetalFrame", "CartWheel", "StickyWheel", "MotorWheel", "EngineSmall", "Engine", "EngineBig", "Balloon", "Egg" }, "10"),
			("numbers and spaces", "10", new[] { " Egg ", "27", "+5", "TimeBomb" }, "4"),
			("a list of names", "Pig, Egg", new[] { "Balloon, Fan", "Rope" }, "2"),
			("given rewards", "Unknown", new[] { "Balloon", "Engine", "Unknown", "Rope", "Pumpkin" }, "5"),
			("lower case", "pig", new[] { "Balloon" }, "1"),
			("unknown name", "Pig", new[] { "Balloon", "Bogus", "Engine" }, "3"),
			("missing reward", "Pig", new[] { "Balloon", null, "Engine" }, "3"),
			("no first reward", null, new[] { "Balloon", "Engine" }, "2"),
			("bad amount", "Pig", new[] { "Balloon" }, "x"),
			("no amount", "Pig", new[] { "Balloon" }, null),
		};

		// The name of a part value: an enum value or (from I2-5d) a ResourceId.
		private static string PartLabel(object value)
		{
			if (value is ResourceId id)
			{
				return PartName(LegacyPartIds.ToInteger(id));
			}
			return PartName(Convert.ToInt32(value, CultureInfo.InvariantCulture));
		}

		private static string PartLabels(IEnumerable values)
		{
			return "[" + string.Join(",", values.Cast<object>().Select(PartLabel)) + "]";
		}

		private static string PartNames(IEnumerable parts)
		{
			return string.Join(",", parts.Cast<BasePart>().Select(part => part.name));
		}

		// The two paths that read a loot crate slot's value back (the save DTOs
		// note, H3e-3), on the profile Begin bound. A slot of the real prefab
		// restores each value: it reads the state and the crate type with a
		// case-insensitive Enum.Parse and writes a new slot back without its
		// "new" marker, keeping the two parts as it read them. The main menu's
		// crate hint then reads each value: it shows only for a state that is
		// exactly "Unlocked". States and crate types are written as numbers, so
		// the trace does not depend on the member names.
		public static string LootCrateSlotTrace()
		{
			RequireSandbox();
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SlotPrefab);
			Require(prefab != null, "Could not load " + SlotPrefab);
			FieldInfo slotState = Found(typeof(LootCrateSlot).GetField("state", Private), "LootCrateSlot.state");
			FieldInfo slotCrateType = Found(typeof(LootCrateSlot).GetField("m_crateType", Private), "LootCrateSlot.m_crateType");
			FieldInfo hintSlotCount = Found(typeof(MenuLootCrateSlotIndicator).GetField("m_slotCount", Private), "MenuLootCrateSlotIndicator.m_slotCount");
			MethodInfo anyCollectible = Found(typeof(MenuLootCrateSlotIndicator).GetMethod("AnyLootCrateCollectible", Private), "MenuLootCrateSlotIndicator.AnyLootCrateCollectible");
			MethodInfo hintCrateType = Found(typeof(MenuLootCrateSlotIndicator).GetMethod("GetLootCrateType", Private), "MenuLootCrateSlotIndicator.GetLootCrateType");
			FieldInfo clockTimers = Found(typeof(TimeManager).GetField("timers", Private), "TimeManager.timers");
			FieldInfo clockInstance = Found(typeof(Singleton<TimeManager>).GetField("instance", PrivateStatic), "Singleton<TimeManager>.instance");
			FieldInfo spritesInstance = Found(typeof(Singleton<RuntimeSpriteDatabase>).GetField("instance", PrivateStatic), "Singleton<RuntimeSpriteDatabase>.instance");
			FieldInfo iconsInstance = Found(typeof(SpriteIconData).GetField("s_instance", PrivateStatic), "SpriteIconData.s_instance");
			GameObject iconsPrefab = Resources.Load<GameObject>(SpriteIconDataResource);
			Require(iconsPrefab != null, "Could not load Resources/" + SpriteIconDataResource);
			string slotKey = ProgressKeys.LootCrateSlot(TraceSlot);
			var text = new StringBuilder();
			var host = new GameObject("Loot crate slot trace") { hideFlags = HideFlags.HideAndDontSave };
			object previousClock = clockInstance.GetValue(null);
			object previousSprites = spritesInstance.GetValue(null);
			object previousIcons = iconsInstance.GetValue(null);
			try
			{
				// A clock without Awake and without timers: no slot has a timer,
				// and a restored slot waits for the clock to initialize.
				TimeManager clock = host.AddComponent<TimeManager>();
				clockTimers.SetValue(clock, Activator.CreateInstance(clockTimers.FieldType));
				clockInstance.SetValue(null, clock);
				// An occupied slot writes its price with the snout coin icon tag,
				// which TextMeshSpriteIcons looks up in the sprite database and the
				// icon data. Play mode creates both; here they are hidden objects
				// without Awake, which would keep them across scenes.
				spritesInstance.SetValue(null, host.AddComponent<RuntimeSpriteDatabase>());
				GameObject icons = UnityEngine.Object.Instantiate(iconsPrefab, host.transform);
				Hide(icons);
				iconsInstance.SetValue(null, icons.GetComponent<SpriteIconData>());

				text.Append("== slot restore\n");
				foreach (string saved in s_restoredSlotValues)
				{
					GameProgress.SetString(slotKey, saved, GameProgress.Location.Local);
					var slots = new GameObject("Loot crate slots") { hideFlags = HideFlags.HideAndDontSave };
					slots.transform.SetParent(host.transform, false);
					try
					{
						GameObject slotObject = UnityEngine.Object.Instantiate(prefab, slots.transform);
						Hide(slotObject);
						// What Awake does in Play mode; AppearAnimation needs the state.
						foreach (SpineCompactPlayback playback in slotObject.GetComponentsInChildren<SpineCompactPlayback>(true))
						{
							playback.Initialize(false);
						}
						LootCrateSlot slot = slotObject.GetComponent<LootCrateSlot>();
						string outcome = "ok";
						try
						{
							slot.Initialize(false, TraceSlot, LootCrateType.None);
						}
						catch (Exception exception)
						{
							outcome = exception.GetType().Name;
						}
						text.Append(Quoted(saved)).Append(" -> ").Append(outcome)
							.Append(" state ").Append(Convert.ToInt32(slotState.GetValue(slot), CultureInfo.InvariantCulture))
							.Append(" crate ").Append(Convert.ToInt32(slotCrateType.GetValue(slot), CultureInfo.InvariantCulture))
							.Append(" saved ").Append(SavedSlotValue(slotKey)).Append('\n');
					}
					finally
					{
						UnityEngine.Object.DestroyImmediate(slots);
						GameProgress.DeleteKey(slotKey, GameProgress.Location.Local);
					}
				}

				text.Append("== main menu crate hint\n");
				var hintObject = new GameObject("Loot crate hint") { hideFlags = HideFlags.HideAndDontSave };
				hintObject.transform.SetParent(host.transform, false);
				MenuLootCrateSlotIndicator hint = hintObject.AddComponent<MenuLootCrateSlotIndicator>();
				hintSlotCount.SetValue(hint, TraceSlot + 1);
				foreach (string saved in s_hintSlotValues)
				{
					GameProgress.SetString(slotKey, saved, GameProgress.Location.Local);
					try
					{
						var arguments = new object[] { -1 };
						text.Append(Quoted(saved)).Append(" -> ");
						if (!(bool)anyCollectible.Invoke(hint, arguments))
						{
							text.Append("no hint\n");
							continue;
						}
						text.Append("hint slot ").Append((int)arguments[0]).Append(" crate ");
						try
						{
							text.Append(Convert.ToInt32(hintCrateType.Invoke(hint, new[] { arguments[0] }), CultureInfo.InvariantCulture));
						}
						catch (TargetInvocationException exception) when (exception.InnerException != null)
						{
							text.Append(exception.InnerException.GetType().Name);
						}
						text.Append('\n');
					}
					finally
					{
						GameProgress.DeleteKey(slotKey, GameProgress.Location.Local);
					}
				}
			}
			finally
			{
				clockInstance.SetValue(null, previousClock);
				spritesInstance.SetValue(null, previousSprites);
				iconsInstance.SetValue(null, previousIcons);
				UnityEngine.Object.DestroyImmediate(host);
			}
			return text.ToString();
		}

		// An instance made from a prefab, hidden and never saved, as the
		// samples' own objects are.
		private static void Hide(GameObject instance)
		{
			foreach (Transform part in instance.GetComponentsInChildren<Transform>(true))
			{
				part.gameObject.hideFlags = HideFlags.HideAndDontSave;
			}
		}

		private static string SavedSlotValue([SaveKey] string slotKey)
		{
			return GameProgress.HasKey(slotKey, GameProgress.Location.Local, null)
				? Quoted(GameProgress.GetString(slotKey, string.Empty, GameProgress.Location.Local, null))
				: "(deleted)";
		}

		private static string Quoted(string value)
		{
			return "\"" + value + "\"";
		}

		// The part keys of a profile's Progress.dat and Settings.xml, each with
		// the part name it ends in and whether the enum has that member: the
		// check, before the I2 table exists, that every part key of a real save
		// is one the table must keep.
		public static string[] PartKeys(string profileDirectory)
		{
			var lines = new List<string>();
			string progress = Path.Combine(profileDirectory, "Progress.dat");
			if (File.Exists(progress))
			{
				lines.AddRange(PartKeysOf("Progress.dat", Keys(Decrypt(ProgressKey, File.ReadAllBytes(progress), ProgressHashLength))));
			}
			string settings = Path.Combine(profileDirectory, "Settings.xml");
			if (File.Exists(settings))
			{
				lines.AddRange(PartKeysOf("Settings.xml", Keys(File.ReadAllBytes(settings))));
			}
			return lines.ToArray();
		}

		private static IEnumerable<string> PartKeysOf(string file, IEnumerable<string> keys)
		{
			string[] names = Enum.GetNames(s_partType);
			foreach (string key in keys)
			{
				string name = PartNameOf(key);
				if (name != null)
				{
					yield return file + " " + key + " -> " + (names.Contains(name) ? name : "UNKNOWN " + name);
				}
			}
		}

		// The part name at the end of a key of a part key family
		// (expected/gameprogress.txt and usersettings.txt of tools/namecheck), or
		// null for another key. Part names have no underscore; level names may,
		// and a key such as S-1_part_box_1 (a star box) is not a part key.
		private static string PartNameOf(string key)
		{
			const string raceLevel = "race_level_part_unlocked_";
			if (key.StartsWith(raceLevel, StringComparison.Ordinal))
			{
				int last = key.LastIndexOf('_');
				return last >= raceLevel.Length ? key.Substring(last + 1) : null;
			}
			foreach (string prefix in new[] { "part_unlocked_", "part_", "Pre_RewardGiven_", "IsPartTutorialShown_", "LastUsed_" })
			{
				if (key.StartsWith(prefix, StringComparison.Ordinal))
				{
					return Single(key.Substring(prefix.Length));
				}
			}
			foreach (string infix in new[] { "_part_unlocked_", "_part_" })
			{
				int at = key.LastIndexOf(infix, StringComparison.Ordinal);
				if (at > 0 && Single(key.Substring(at + infix.Length)) is string name)
				{
					return name;
				}
			}
			return null;
		}

		private static string Single(string segment)
		{
			return segment.Length > 0 && segment.IndexOf('_') < 0 ? segment : null;
		}

		private static IEnumerable<string> Keys(byte[] xml)
		{
			using (var stream = new MemoryStream(xml))
			using (XmlReader reader = XmlReader.Create(stream))
			{
				while (reader.Read())
				{
					if (reader.NodeType == XmlNodeType.Element && reader.Depth == 1 && reader.GetAttribute("key") is string key)
					{
						yield return key;
					}
				}
			}
		}

		private static string ProfileFiles(string profile)
		{
			var text = new StringBuilder();
			string progress = Path.Combine(profile, "Progress.dat");
			text.Append("== Progress.dat ").Append(Sha256(File.ReadAllBytes(progress))).Append('\n');
			text.Append(ProgressText(progress));
			string settings = Path.Combine(profile, "Settings.xml");
			if (File.Exists(settings))
			{
				byte[] bytes = File.ReadAllBytes(settings);
				text.Append("== Settings.xml ").Append(Sha256(bytes)).Append('\n').Append(Text(bytes));
			}
			string contraptions = Path.Combine(profile, "contraptions");
			if (Directory.Exists(contraptions))
			{
				foreach (string file in Directory.GetFiles(contraptions, "*.contraption").OrderBy(path => path, StringComparer.Ordinal))
				{
					byte[] bytes = File.ReadAllBytes(file);
					text.Append("== contraptions/").Append(Path.GetFileName(file)).Append(' ').Append(Sha256(bytes)).Append('\n')
						.Append(Text(Decrypt(ContraptionKey, bytes, 0)));
				}
			}
			return text.ToString();
		}

		private static string ProgressText(string path)
		{
			return Text(Decrypt(ProgressKey, File.ReadAllBytes(path), ProgressHashLength));
		}

		private static byte[] Decrypt(string key, byte[] bytes, int offset)
		{
			return new CryptoUtility(key).Decrypt(bytes, offset);
		}

		private static string Text(byte[] bytes)
		{
			string text = new UTF8Encoding(false).GetString(bytes).TrimStart('\uFEFF').Replace("\r\n", "\n");
			return text.EndsWith("\n", StringComparison.Ordinal) ? text : text + "\n";
		}

		private static string Sha256(byte[] bytes)
		{
			using (SHA256 sha256 = SHA256.Create())
			{
				return BitConverter.ToString(sha256.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
			}
		}

		private static ContraptionDataset ReadContraption(string file)
		{
			using (var stream = new MemoryStream(Decrypt(ContraptionKey, File.ReadAllBytes(file), 0)))
			{
				return (ContraptionDataset)new XmlSerializer(typeof(ContraptionDataset)).Deserialize(stream);
			}
		}

		// Runs a debug menu action as its button would: the menu defines its items
		// on a component that is never started here.
		private static void RunCheat(string label)
		{
			var host = new GameObject("Cheat sample") { hideFlags = HideFlags.HideAndDontSave };
			try
			{
				CheatsUtility cheats = host.AddComponent<CheatsUtility>();
				MethodInfo define = Found(typeof(CheatsUtility).GetMethod("DefineItems", Private), "CheatsUtility.DefineItems");
				FieldInfo itemsField = Found(typeof(CheatsUtility).GetField("m_items", Private), "CheatsUtility.m_items");
				define.Invoke(cheats, null);
				foreach (object item in (IEnumerable)itemsField.GetValue(cheats))
				{
					if ((string)Found(item.GetType().GetField("en"), "CheatsUtility.Item.en").GetValue(item) != label)
					{
						continue;
					}
					object control = ((IList)Found(item.GetType().GetField("controls"), "CheatsUtility.Item.controls").GetValue(item))[0];
					((Action)Found(control.GetType().GetField("action"), "CheatsUtility.Control.action").GetValue(control))();
					return;
				}
				throw new InvalidOperationException("The debug menu has no item \"" + label + "\"");
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(host);
			}
		}

		private static void Draw(StringBuilder text, int round, string label, Func<BasePart> draw)
		{
			text.Append(round).Append(' ').Append(label).Append(" -> ").Append(Describe(draw())).Append(" | ").Append(RandomState()).Append('\n');
		}

		private static string Describe(BasePart part)
		{
			return part == null ? "none" : part.name + " " + LegacyPartIds.SaveName(part.Id) + " " + part.m_partTier;
		}

		private static string RandomState()
		{
			return JsonUtility.ToJson(UnityEngine.Random.state);
		}

		private static IEnumerable<BasePart.PartTier> Tiers()
		{
			return Enum.GetValues(typeof(BasePart.PartTier)).Cast<BasePart.PartTier>().OrderBy(tier => (int)tier);
		}

		private static string EngineSound(Sandbox sandbox, int value, bool alien)
		{
			return sandbox.WithPart<Engine>(value, BasePart.PartTier.Regular, alien, engine =>
			{
				Invoke(Found(typeof(Engine).GetMethod("Start", Private), "Engine.Start"), engine);
				return Found(typeof(Engine).GetField("m_engineSound", Private), "Engine.m_engineSound").GetValue(engine) as AudioSource;
			});
		}

		private static string FanSound(Sandbox sandbox, int value, BasePart.PartTier tier)
		{
			return sandbox.WithPart<FanPropeller>(value, tier, false, fan =>
			{
				fan.PlayPropellerSound();
				return Found(typeof(FanPropeller).GetField("m_loopingSoundPrefab", Private), "FanPropeller.m_loopingSoundPrefab").GetValue(fan) as AudioSource;
			});
		}

		private static string CartWheelSound(Sandbox sandbox, int value)
		{
			return sandbox.WithPart<CartWheel>(value, BasePart.PartTier.Regular, false, wheel =>
			{
				Invoke(Found(typeof(CartWheel).GetMethod("SpawnSound", Private), "CartWheel.SpawnSound"), wheel);
				// The sound is only passed on: read the one the audio manager combined.
				var loops = (IDictionary)Found(typeof(AudioManager).GetField("m_combinedLoops", Private), "AudioManager.m_combinedLoops").GetValue(sandbox.Audio);
				return loops.Keys.Cast<AudioSource>().SingleOrDefault();
			});
		}

		private static string AutoBuildOrder(Sandbox sandbox, int value)
		{
			var data = new ContraptionDataset();
			int frame = Convert.ToInt32(Part("WoodenFrame"), CultureInfo.InvariantCulture);
			int[] types = { frame, value, frame, value, frame };
			for (int x = 0; x < types.Length; x++)
			{
				data.AddPart(x, 0, types[x], 0, BasePart.GridRotation.Deg_0, false);
			}
			sandbox.LevelManager.SetAutoBuildOrder(data);
			return string.Join(",", data.ContraptionDatasetList.Select(unit => unit.x.ToString(CultureInfo.InvariantCulture)));
		}

		private static object Part(int value)
		{
			return Enum.ToObject(s_partType, value);
		}

		private static object Part(string name)
		{
			return Enum.Parse(s_partType, name);
		}

		private static string PartName(int value)
		{
			return Enum.GetName(s_partType, value) ?? value.ToString(CultureInfo.InvariantCulture);
		}

		// Every value of the enum, 0 to MAX, in numeric order.
		private static IEnumerable<int> PartValues()
		{
			return Enum.GetValues(s_partType).Cast<object>().Select(value => Convert.ToInt32(value, CultureInfo.InvariantCulture)).OrderBy(value => value);
		}

		private static int PartValue(string name)
		{
			return Convert.ToInt32(Part(name), CultureInfo.InvariantCulture);
		}

		// Whether a part value has a resource ID: Unknown (None) and every row
		// of LegacyPartIds; not MAX or a number no member has.
		private static bool HasId(int value)
		{
			return value == PartValue("Unknown") || LegacyPartIds.InLegacyOrder.Any(row => row.Integer == value);
		}

		// The values of the enum that have a resource ID, in numeric order.
		private static IEnumerable<int> IdValues()
		{
			return PartValues().Where(HasId);
		}

		// The answer of a part ID method for a part value, as a member name.
		// This is what the enum overloads of BaseType and
		// CombinedTypeForGadgetButtonOrdering did before I2-6b removed them:
		// the value's ID (LegacyPartIds.ToId, which logs MAX's error once),
		// the value itself for Unknown and MAX, which have none, and otherwise
		// the method's answer, whose row has the member name the enum value
		// printed.
		private static string ById(int value, Func<ResourceId, ResourceId> method)
		{
			ResourceId id = LegacyPartIds.ToId(value);
			return id == ResourceId.None ? PartName(value) : PartName(LegacyPartIds.ToInteger(method(id)));
		}

		// CustomizationManager.GetLastUsedPartIndex of a part value. A value
		// with an ID calls the ID overload. MAX and a number no member has
		// read the key of their enum name, as the enum overload I2-6b removed
		// did: no game code reads it any more, so its body is kept here.
		private static object LastUsedPartIndex(int value)
		{
			if (HasId(value))
			{
				return s_getLastUsed.Call(null, value);
			}
			var saveName = (SaveName)s_saveNameOfValue.Invoke(null, new[] { Part(value) });
			return UserSettings.GetInt(SettingsKeys.LastUsedCustomPart(saveName), 0);
		}

		// GameProgress.GetUnlockedSandboxPartCount and the level
		// GetSandboxPartCount and GetUnlockedSandboxPartCount of a part value.
		// A value with an ID calls the ID overload. MAX and a number no member
		// has read the key of their enum name with the same default, as the
		// enum overloads I2-6b removed did: no game code reads them any more,
		// so their bodies are kept here.
		private static object UnlockedSandboxPartCount(int value)
		{
			if (HasId(value))
			{
				return s_unlockedSandboxParts.Call(null, value);
			}
			var saveName = (SaveName)s_saveNameOfValue.Invoke(null, new[] { Part(value) });
			return GameProgressData().GetInt(ProgressKeys.SandboxPartsUnlocked(saveName), 0);
		}

		private static object LevelSandboxPartCount(int value, string levelName)
		{
			if (HasId(value))
			{
				return s_levelSandboxParts.Call(null, value, levelName);
			}
			var saveName = (SaveName)s_saveNameOfValue.Invoke(null, new[] { Part(value) });
			return GameProgressData().GetInt(ProgressKeys.LevelSandboxParts(levelName, saveName), 0);
		}

		private static object LevelUnlockedSandboxPartCount(int value, string levelName)
		{
			if (HasId(value))
			{
				return s_levelUnlockedSandboxParts.Call(null, value, levelName);
			}
			var saveName = (SaveName)s_saveNameOfValue.Invoke(null, new[] { Part(value) });
			return GameProgressData().GetInt(ProgressKeys.LevelSandboxPartsUnlocked(levelName, saveName), 0);
		}

		private static void Invoke(MethodInfo method, object target)
		{
			Require(method != null, "A private method of " + target.GetType().Name + " the samples call was not found");
			try
			{
				method.Invoke(target, null);
			}
			catch (TargetInvocationException exception) when (exception.InnerException != null)
			{
				System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
			}
		}

		private static IEnumerable<string> BlueprintPaths()
		{
			string root = Path.GetDirectoryName(Application.dataPath);
			string tests = Path.Combine(Application.dataPath, "Tests") + Path.DirectorySeparatorChar;
			return Directory.EnumerateFiles(Application.dataPath, "*.bytes", SearchOption.AllDirectories)
				.Where(path => !path.StartsWith(tests, StringComparison.Ordinal) && IsBlueprint(path))
				.Select(path => path.Substring(root.Length + 1).Replace(Path.DirectorySeparatorChar, '/'))
				.OrderBy(path => path, StringComparer.Ordinal)
				.ToList();
		}

		private static bool IsBlueprint(string path)
		{
			try
			{
				using (XmlReader reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
				{
					return reader.MoveToContent() == XmlNodeType.Element && reader.LocalName == "ContraptionDataset";
				}
			}
			catch (XmlException)
			{
				return false;
			}
		}

		private static SettingsData GameProgressData()
		{
			return (SettingsData)Found(typeof(GameProgress).GetField("m_data", PrivateStatic), "GameProgress.m_data").GetValue(null);
		}

		private static Sandbox RequireSandbox()
		{
			Require(s_sandbox != null, "PartSampleTestSupport.Begin was not called");
			return s_sandbox;
		}

		private static void Require(bool condition, string message)
		{
			if (!condition)
			{
				throw new InvalidOperationException(message);
			}
		}

		// A part method of the game, found with each part parameter type: the
		// overload that takes a ResourceId and the one that takes the enum or,
		// as the race level keys did before I2-5d, the member name. Call passes
		// a part value to the ID overload when the value has an ID and the
		// method that overload, and otherwise to the other one, so MAX keeps
		// its enum overloads.
		private sealed class PartMethod
		{
			public readonly string Name;

			private readonly MethodInfo m_byId;

			private readonly MethodInfo m_byLegacy;

			private readonly int m_partIndex;

			public PartMethod(string name, int partIndex, Func<Type, MethodInfo> find)
			{
				Name = name;
				m_partIndex = partIndex;
				m_byId = find(typeof(ResourceId));
				m_byLegacy = find(s_partType) ?? find(typeof(string));
			}

			public bool Exists => m_byId != null || m_byLegacy != null;

			// Calls the method on target (null for a static one) with the part
			// value and the other arguments in their order.
			public object Call(object target, int value, params object[] others)
			{
				MethodInfo method = HasId(value) && m_byId != null ? m_byId : m_byLegacy;
				Require(method != null, Name + " has no overload for " + PartName(value) + "; update its lookup in PartSampleTestSupport");
				Type part = method.GetParameters()[m_partIndex].ParameterType;
				var arguments = new List<object>(others);
				arguments.Insert(m_partIndex, part == typeof(ResourceId) ? LegacyPartIds.ToId(value) : part == typeof(string) ? PartName(value) : Part(value));
				try
				{
					return method.Invoke(target, arguments.ToArray());
				}
				catch (TargetInvocationException exception) when (exception.InnerException != null)
				{
					System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
					throw;
				}
			}
		}

		private sealed class Sandbox : IDisposable
		{
			public readonly string Profile;

			public readonly LevelManager LevelManager;

			public readonly CakeRaceKingsFavorite KingsFavorite;

			public AudioManager Audio { get; private set; }

			private readonly List<Action> m_restore = new List<Action>();

			private readonly GameObject m_host;

			private readonly Dictionary<AudioSource, string> m_soundNames = new Dictionary<AudioSource, string>();

			private readonly List<AudioClip> m_clips = new List<AudioClip>();

			private GameData m_gameData;

			private GameData m_soundGameData;

			private CommonAudio m_sounds;

			public Sandbox(string profile)
			{
				Profile = profile;
				try
				{
					UnityEngine.Random.State random = UnityEngine.Random.state;
					m_restore.Add(() => UnityEngine.Random.state = random);
					bool silent = AudioOutput.SilentMode;
					AudioOutput.SilentMode = true;
					m_restore.Add(() => AudioOutput.SilentMode = silent);
					string previousProfile = WPFPrefs.TestProfilePath;
					WPFPrefs.TestProfilePath = profile;
					m_restore.Add(() => WPFPrefs.TestProfilePath = previousProfile);

					GameData gameData = AssetDatabase.LoadAssetAtPath<GameData>(GameDataPath);
					Require(gameData != null, GameDataPath + " was not found");
					SwapGameData(gameData);
					m_gameData = gameData;
					var progress = new SettingsData(Path.Combine(profile, "Progress.dat"), true, ProgressKey);
					progress.Load();
					Swap(Found(typeof(GameProgress).GetField("m_data", PrivateStatic), "GameProgress.m_data"), progress);
					var settings = new SettingsData(Path.Combine(profile, "Settings.xml"), false, string.Empty);
					settings.Load();
					Swap(Found(typeof(UserSettings).GetField("m_data", PrivateStatic), "UserSettings.m_data"), settings);

					m_host = new GameObject("Part samples") { hideFlags = HideFlags.HideAndDontSave };
					LevelManager = m_host.AddComponent<LevelManager>();
					GameConfigurationManager configuration = AddSingleton<GameConfigurationManager>();
					string rawConfig = Resources.Load<TextAsset>("rawAppConfig").text;
					Require(AppConfigJson.TryReadSection(rawConfig, "gameconfiguration", out object section), "rawAppConfig has no gameconfiguration section");
					Found(typeof(GameConfigurationManager).GetMethod("OnDataLoaded", Private), "GameConfigurationManager.OnDataLoaded").Invoke(configuration, new[] { section });
					// Reads which rewards this profile was already given.
					PredefinedRewards rewards = AddSingleton<PredefinedRewards>();
					Found(typeof(PredefinedRewards).GetMethod("Initialize", Private), "PredefinedRewards.Initialize").Invoke(rewards, null);
					Require(rewards.Initialized, "PredefinedRewards did not initialize from the app config");
					KingsFavorite = AddSingleton<CakeRaceKingsFavorite>();
					SwapSingleton<AudioManager>(null);

					// CommonAudio loads its sounds from the asset bundles at run time
					// (CommonAudio.Initialize), so in the asset they are all missing.
					// The part chains run on a copy of GameData whose collection has a
					// stand-in for each sound they choose from, named after its field.
					m_soundGameData = UnityEngine.Object.Instantiate(gameData);
					m_soundGameData.hideFlags = HideFlags.HideAndDontSave;
					m_sounds = ScriptableObject.CreateInstance<CommonAudio>();
					m_sounds.hideFlags = HideFlags.HideAndDontSave;
					m_soundGameData.commonAudioCollection = m_sounds;
					// The sounds the part chains choose from.
					m_sounds.engine = StandIn(nameof(CommonAudio.engine));
					m_sounds.V8Engine = StandIn(nameof(CommonAudio.V8Engine));
					m_sounds.electricEngine = StandIn(nameof(CommonAudio.electricEngine));
					m_sounds.alienEngineLoop = StandIn(nameof(CommonAudio.alienEngineLoop));
					m_sounds.fan = StandIn(nameof(CommonAudio.fan));
					m_sounds.alienFan = StandIn(nameof(CommonAudio.alienFan));
					m_sounds.propeller = StandIn(nameof(CommonAudio.propeller));
					m_sounds.rotorLoop = StandIn(nameof(CommonAudio.rotorLoop));
					m_sounds.alienRotor = StandIn(nameof(CommonAudio.alienRotor));
					m_sounds.woodenWheelLoop = StandIn(nameof(CommonAudio.woodenWheelLoop));
					m_sounds.smallWheelLoop = StandIn(nameof(CommonAudio.smallWheelLoop));
					m_sounds.normalWheelLoop = StandIn(nameof(CommonAudio.normalWheelLoop));
				}
				catch
				{
					Dispose();
					throw;
				}
			}

			// A part component of the given type, with no Awake run, set to the
			// value, and an audio manager of its own; returns the name of the
			// CommonAudio field the action picked, "none", or the exception.
			public string WithPart<T>(int value, BasePart.PartTier tier, bool alien, Func<T, AudioSource> action) where T : BasePart
			{
				var host = new GameObject("Part sample") { hideFlags = HideFlags.HideAndDontSave };
				FieldInfo audioField = Found(typeof(Singleton<AudioManager>).GetField("instance", PrivateStatic), "Singleton<AudioManager>.instance");
				try
				{
					WPFMonoBehaviour.GameDataForTests = m_soundGameData;
					Audio = host.AddComponent<AudioManager>();
					audioField.SetValue(null, Audio);
					T part = host.AddComponent<T>();
					s_partIdField.SetValue(part, LegacyPartIds.ToId(value));
					part.m_partTier = tier;
					part.tags = alien ? new List<string> { "Alien" } : new List<string>();
					AudioSource sound;
					try
					{
						sound = action(part);
					}
					catch (Exception exception)
					{
						return exception.GetType().Name;
					}
					if (sound == null)
					{
						return "none";
					}
					return m_soundNames.TryGetValue(sound, out string name) ? name : "asset " + sound.name;
				}
				finally
				{
					audioField.SetValue(null, null);
					WPFMonoBehaviour.GameDataForTests = m_gameData;
					Audio = null;
					UnityEngine.Object.DestroyImmediate(host);
				}
			}

			private AudioSource StandIn(string name)
			{
				var soundObject = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
				soundObject.transform.SetParent(m_host.transform, false);
				AudioSource source = soundObject.AddComponent<AudioSource>();
				source.playOnAwake = false;
				source.clip = AudioClip.Create(name, 1, 1, StandInFrequency, false);
				source.clip.hideFlags = HideFlags.HideAndDontSave;
				m_soundNames[source] = name;
				m_clips.Add(source.clip);
				return source;
			}

			// The statics go back even when destroying an object throws, and each
			// restore runs even when an earlier one throws (it is logged, which
			// fails the test).
			public void Dispose()
			{
				try
				{
					if (m_host != null)
					{
						UnityEngine.Object.DestroyImmediate(m_host);
					}
					foreach (UnityEngine.Object created in m_clips.Cast<UnityEngine.Object>().Append(m_sounds).Append(m_soundGameData))
					{
						if (created != null)
						{
							UnityEngine.Object.DestroyImmediate(created);
						}
					}
					m_clips.Clear();
				}
				finally
				{
					for (int i = m_restore.Count - 1; i >= 0; i--)
					{
						try
						{
							m_restore[i]();
						}
						catch (Exception exception)
						{
							Debug.LogException(exception);
						}
					}
					m_restore.Clear();
				}
			}

			private T AddSingleton<T>() where T : MonoBehaviour
			{
				T component = m_host.AddComponent<T>();
				SwapSingleton(component);
				return component;
			}

			private void SwapSingleton<T>(T component) where T : MonoBehaviour
			{
				Swap(Found(typeof(Singleton<T>).GetField("instance", PrivateStatic), "Singleton<" + typeof(T).Name + ">.instance"), component);
			}

			private void Swap(FieldInfo field, object value)
			{
				Require(field != null, "A static field the samples rebind was not found");
				object previous = field.GetValue(null);
				field.SetValue(null, value);
				m_restore.Add(() => field.SetValue(null, previous));
			}

			private void SwapGameData(GameData value)
			{
				GameData previous = WPFMonoBehaviour.GameDataForTests;
				WPFMonoBehaviour.GameDataForTests = value;
				m_restore.Add(() => WPFMonoBehaviour.GameDataForTests = previous);
			}
		}
	}
}
#endif
