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
		// may only shrink, so no new file names the enum. An I2 step that changes
		// one of these signatures changes its lookup here, and the samples stay.
		private static readonly FieldInfo s_partTypeField = Found(typeof(BasePart).GetField(nameof(BasePart.m_partType)), "BasePart.m_partType");
		private static readonly Type s_partType = s_partTypeField.FieldType;
		private static readonly MethodInfo s_baseType = typeof(BasePart).GetMethod(nameof(BasePart.BaseType), new[] { s_partType });
		private static readonly MethodInfo s_gadgetOrderType = typeof(InGameFlightMenu).GetMethod(nameof(InGameFlightMenu.CombinedTypeForGadgetButtonOrdering), new[] { s_partType });
		private static readonly MethodInfo s_addSandboxParts = typeof(GameProgress).GetMethod(nameof(GameProgress.AddSandboxParts), new[] { s_partType, typeof(int), typeof(bool) });
		private static readonly MethodInfo s_addLevelSandboxParts = typeof(GameProgress).GetMethod(nameof(GameProgress.AddSandboxParts), new[] { typeof(string), s_partType, typeof(int), typeof(bool) });
		private static readonly MethodInfo s_setUnlockedSandboxParts = typeof(GameProgress).GetMethod(nameof(GameProgress.SetUnlockedSandboxPartCount), new[] { s_partType, typeof(int) });
		private static readonly MethodInfo s_setLevelUnlockedSandboxParts = typeof(GameProgress).GetMethod(nameof(GameProgress.SetUnlockedSandboxPartCount), new[] { typeof(string), s_partType, typeof(int) });
		private static readonly MethodInfo s_sandboxParts = typeof(GameProgress).GetMethod(nameof(GameProgress.GetSandboxPartCount), new[] { s_partType });
		private static readonly MethodInfo s_levelSandboxParts = typeof(GameProgress).GetMethod(nameof(GameProgress.GetSandboxPartCount), new[] { typeof(string), s_partType });
		private static readonly MethodInfo s_unlockedSandboxParts = typeof(GameProgress).GetMethod(nameof(GameProgress.GetUnlockedSandboxPartCount), new[] { s_partType });
		private static readonly MethodInfo s_levelUnlockedSandboxParts = typeof(GameProgress).GetMethod(nameof(GameProgress.GetUnlockedSandboxPartCount), new[] { typeof(string), s_partType });
		private static readonly MethodInfo s_setLastUsed = typeof(CustomizationManager).GetMethod(nameof(CustomizationManager.SetLastUsedPartIndex), new[] { s_partType, typeof(int) });
		private static readonly MethodInfo s_getLastUsed = typeof(CustomizationManager).GetMethod(nameof(CustomizationManager.GetLastUsedPartIndex), new[] { s_partType });
		private static readonly FieldInfo s_partBoxType = typeof(PartBox).GetField(nameof(PartBox.partType));

		private static Sandbox s_sandbox;

		// Fails with the names of the part type API lookups above that found
		// nothing, before a sample calls one of them.
		private static void RequirePartApi()
		{
			var lookups = new (MemberInfo Member, string Name)[]
			{
				(s_baseType, "BasePart.BaseType"),
				(s_gadgetOrderType, "InGameFlightMenu.CombinedTypeForGadgetButtonOrdering"),
				(s_addSandboxParts, "GameProgress.AddSandboxParts(part, int, bool)"),
				(s_addLevelSandboxParts, "GameProgress.AddSandboxParts(string, part, int, bool)"),
				(s_setUnlockedSandboxParts, "GameProgress.SetUnlockedSandboxPartCount(part, int)"),
				(s_setLevelUnlockedSandboxParts, "GameProgress.SetUnlockedSandboxPartCount(string, part, int)"),
				(s_sandboxParts, "GameProgress.GetSandboxPartCount(part)"),
				(s_levelSandboxParts, "GameProgress.GetSandboxPartCount(string, part)"),
				(s_unlockedSandboxParts, "GameProgress.GetUnlockedSandboxPartCount(part)"),
				(s_levelUnlockedSandboxParts, "GameProgress.GetUnlockedSandboxPartCount(string, part)"),
				(s_setLastUsed, "CustomizationManager.SetLastUsedPartIndex"),
				(s_getLastUsed, "CustomizationManager.GetLastUsedPartIndex"),
				(s_partBoxType, "PartBox.partType"),
			};
			string[] missing = lookups.Where(lookup => lookup.Member == null).Select(lookup => lookup.Name).ToArray();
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
					.Append(" | ").Append(Call(s_baseType, Part(value)))
					.Append(" | ").Append(Call(s_gadgetOrderType, Part(value)))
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
				text.Append("AddSandboxParts ").Append(type).Append(' ').Append(SandboxPartsAdded).Append(" -> ").Append(Call(s_addSandboxParts, Part(type), SandboxPartsAdded, true)).Append('\n');
				text.Append("AddSandboxParts ").Append(SampleLevel).Append(' ').Append(type).Append(" 2 -> ")
					.Append(Call(s_addLevelSandboxParts, SampleLevel, Part(type), 2, false)).Append('\n');
			}
			Call(s_setUnlockedSandboxParts, Part("Rope"), RopesUnlocked);
			Call(s_setLevelUnlockedSandboxParts, SampleLevel, Part("Rope"), LevelRopesUnlocked);

			text.Append("== cheat: unlimited sandbox parts\n");
			RunCheat("Unlimited sandbox parts");

			text.Append("== skins\n");
			string[] skinned = { "WoodenFrame", "Balloon", "Engine", "Pig" };
			for (int i = 0; i < skinned.Length; i++)
			{
				Call(s_setLastUsed, Part(skinned[i]), i);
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
					.Append(" part ").Append(Call(s_sandboxParts, Part(type)))
					.Append(" unlocked ").Append(Call(s_unlockedSandboxParts, Part(type)))
					.Append(" level ").Append(Call(s_levelSandboxParts, SampleLevel, Part(type)))
					.Append(" level-unlocked ").Append(Call(s_levelUnlockedSandboxParts, SampleLevel, Part(type)))
					.Append(" last-used ").Append(Call(s_getLastUsed, Part(type)))
					.Append('\n');
			}

			Require(GameProgressData().Save(), "Could not save the trace progress");
			UserSettings.Save();
			text.Append(ProfileFiles(sandbox.Profile));
			return text.ToString();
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
			return part == null ? "none" : part.name + " " + part.m_partType + " " + part.m_partTier;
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

		// A static method of the part type API, found by its signature above.
		private static object Call(MethodInfo method, params object[] arguments)
		{
			Require(method != null, "A part type method the samples call was not found; update its lookup in PartSampleTestSupport");
			try
			{
				return method.Invoke(null, arguments);
			}
			catch (TargetInvocationException exception) when (exception.InnerException != null)
			{
				System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
				throw;
			}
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
					Swap(Found(typeof(WPFMonoBehaviour).GetField("s_gameData", PrivateStatic), "WPFMonoBehaviour.s_gameData"), gameData);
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
				FieldInfo gameDataField = Found(typeof(WPFMonoBehaviour).GetField("s_gameData", PrivateStatic), "WPFMonoBehaviour.s_gameData");
				FieldInfo audioField = Found(typeof(Singleton<AudioManager>).GetField("instance", PrivateStatic), "Singleton<AudioManager>.instance");
				try
				{
					gameDataField.SetValue(null, m_soundGameData);
					Audio = host.AddComponent<AudioManager>();
					audioField.SetValue(null, Audio);
					T part = host.AddComponent<T>();
					s_partTypeField.SetValue(part, Part(value));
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
					gameDataField.SetValue(null, m_gameData);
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
		}
	}
}
#endif
