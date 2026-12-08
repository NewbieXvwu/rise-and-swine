namespace RiseAndSwine.Saves
{
	/// <summary>
	/// Every key of Progress.dat (GameProgress) that has moved here; the rest
	/// still sit at their call sites and are counted in the save-key-source
	/// baseline of tools/namecheck. The text is the save format: never edit it.
	/// tools/namecheck allows only string literals in the constants and only
	/// literals, parameters, concatenation, string.Format and string.Concat in
	/// the key families. A family keeps the exact expression its call sites
	/// used (string.Concat over boxed ints, string.Format), so the text is
	/// built the same way it always was.
	/// </summary>
	public static class ProgressKeys
	{
		public const string GameProgressInitialized = "GameProgress_initialized";
		public const string InstallVersion = "InstallVersion";
		public const string LastKnownVersion = "LastKnownVersion";
		public const string DataFormatVersion = "DataFormatVersion";
		public const string FullVersionUnlocked = "FullVersionUnlocked";
		public const string StarterPack = "StarterPack";
		public const string DoubleRewardStartTime = "double_reward_start_time";
		public const string DoubleRewardCooldownUntil = "double_reward_cooldown_until";
		public const string ExtraCoinsCooldownUntil = "extra_coins_cooldown_until";
		public const string FreeCrateCooldownUntil = "free_crate_cooldown_until";
		public const string TutorialBookOpenCount = "TutorialBookOpenCount";
		public const string TutorialBookLastOpenedPage = "TutorialBookLastOpenedPage";
		public const string TutorialBookFirstOpenedPage = "TutorialBookFirstOpenedPage";
		public const string SkullsCollected = "SkullsCollected";
		public const string StatuesFound = "StatuesFound";
		public const string BlueprintsAvailable = "Blueprints_Available";
		public const string NightVisionsAvailable = "NightVisions_Available";
		public const string PermanentBlueprint = "PermanentBlueprint";
		public const string SuperGlueAvailable = "SuperGlue_Available";
		public const string SuperMagnetAvailable = "SuperMagnet_Available";
		public const string TurboChargeAvailable = "TurboCharge_Available";
		public const string SnoutCoins = "SnoutCoins";
		public const string Scrap = "Scrap";
		public const string AncientPigsRevealed = "Ancient_Pigs_Revealed";
		public const string ChiefPigExploded = "ChiefPigExploded";
		public const string TotalDessertCount = "TotalDessertCount";
		public const string EatenDessertsCount = "EatenDessertsCount";
		public const string RaceLevelUnlockedStars = "race_level_unlocked_stars";
		public const string UnlockAllLevels = "UnlockAllLevels";
		public const string UnlockAllFreeLevels = "UnlockAllFreeLevels";
		// Found the secret pumpkin: the pumpkin's skins show (GameData,
		// PartListing).
		public const string SecretPumpkin = "SecretPumpkin";
		public const string TimeOffset = "TimeOffset";
		// The ids of TimeManager's timers, comma separated.
		public const string TimerIds = "TimerIds";

		public static string LevelCompleted(string levelName) => levelName + "_completed";

		// The stars of a level, and the star boxes collected in a sandbox.
		public static string LevelStars(string levelName) => levelName + "_stars";

		public static string BestTime(string levelName) => levelName + "_time";

		public static string Challenge(string levelName, int challengeNumber) => levelName + "_challenge_" + challengeNumber;

		public static string RowUnlockStarEffect(int episodeIndex, int row) => string.Concat(new object[] { "star_effect_ep_", episodeIndex, "_row_", row });

		public static string EpisodeThreeStarred(string episode) => episode + "_3starred";

		public static string MinimumLockedLevel(int episode) => "MinimumLockedLevel" + episode;

		public static string SandboxUnlocked(string sandboxIdentifier) => "sandbox_unlocked_" + sandboxIdentifier;

		// Data format 2 keys the first four sandboxes by level identifier (S-1 to
		// S-4) where format 1 keyed them by number (SandboxUnlocked of the number).
		public static string NumberedSandboxUnlocked(string sandboxNumber) => "sandbox_unlocked_S-" + sandboxNumber;

		public static string RaceLevelUnlocked(string levelIdentifier) => "race_level_unlocked_" + levelIdentifier;

		public static string ButtonUnlockState(string buttonId) => "button_unlock_" + buttonId;

		// The format 1 button of a numbered sandbox, deleted by the format 2 upgrade.
		public static string LegacySandboxButtonUnlockState(string sandboxNumber) => "button_unlock_SandboxLevelButton_" + sandboxNumber;

		public static string SandboxStar(string levelName, string starName) => levelName + "_star_" + starName;

		// A part box collected in a sandbox, by the box's name (PartBox.GetNameKey),
		// not a part type.
		public static string PartBoxCollected(string levelName, string partBoxName) => levelName + "_part_" + partBoxName;

		public static string PartBoxesCollected(string levelName) => levelName + "_parts";

		// A dessert's count is stored under the dessert's own name.
		public static string Dessert(string dessertName) => dessertName;

		// A custom part (skin) is unlocked under its prefab's name
		// (CustomizationManager.UnlockPart).
		public static string CustomPartUnlocked(string partName) => partName;

		public static string TimerDate(string timerId) => string.Format("{0}_{1}", timerId, "date");

		// A loot crate slot's state and crate (LootCrateSlotValues), also the id
		// of the slot's timer.
		public static string LootCrateSlot(int index) => string.Format("LootCrateSlot_{0}", index);

		// The part families take a part's save name (LegacyPartIds.SaveName),
		// the member name of BasePart.PartType the keys were built from: the
		// sandbox parts a player has and has not yet seen unlocked, globally
		// and per sandbox level.
		public static string SandboxParts(SaveName part) => "part_" + part;

		public static string SandboxPartsUnlocked(SaveName part) => "part_unlocked_" + part;

		public static string LevelSandboxParts(string levelName, SaveName part) => levelName + "_part_" + part;

		public static string LevelSandboxPartsUnlocked(string levelName, SaveName part) => levelName + "_part_unlocked_" + part;

		// A part a race level unlocked (PartSelector).
		public static string RaceLevelPartUnlocked(string levelIdentifier, SaveName part) => "race_level_part_unlocked_" + levelIdentifier + "_" + part;

		// A predefined loot crate reward given (PredefinedRewards).
		public static string PredefinedRewardGiven(SaveName part) => "Pre_RewardGiven_" + part;

		// A part box's tutorial page shown (PartBox).
		public static string PartTutorialShown(SaveName part) => "IsPartTutorialShown_" + part;

		// The enum families take a name table's text (LootCrateSaveNames and the
		// others), never an enum's ToString().
		public static string CrateAmount(SaveName crateType) => string.Format("Crate_amount_{0}", crateType);

		public static string CratesCollected(SaveName crateType) => crateType + "_crates_collected";

		// A free crate of the workshop (FreeLootCrate), by the crate's id and type.
		public static string FreeCrateCollected(string crateId, SaveName crateType) => crateId + crateType;

		public static string CraftCount(SaveName partTier) => "CraftCount" + partTier;

		// Experience given once per source and identifier (a level's name, or
		// empty).
		public static string ExperienceGiven(SaveName experienceType, string identifier) => string.Format("exp_{0}{1}", experienceType, identifier);
	}
}
