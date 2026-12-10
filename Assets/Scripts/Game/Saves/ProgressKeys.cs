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
		// The cake races won; the first ones are the tutorial (CakeRaceMenu.IsTutorial).
		public const string CakeRaceTotalWins = "cake_race_total_wins";
		public const string UnlockAllLevels = "UnlockAllLevels";
		public const string UnlockAllFreeLevels = "UnlockAllFreeLevels";
		// Found the secret pumpkin: the pumpkin's skins show (GameData,
		// PartListing).
		public const string SecretPumpkin = "SecretPumpkin";
		public const string TimeOffset = "TimeOffset";
		// The ids of TimeManager's timers, comma separated.
		public const string TimerIds = "TimerIds";
		public const string TutorialPromotionCount = "Tutorial_Promotion_Count";
		public const string MechanicPromotionCount = "Mechanic_Promotion_Count";
		public const string LastMechanicPromotionTime = "Last_Mechanic_Promotion_Time_Binary";
		// The scene whose lights a replay restores (GameManager).
		public const string ReplayLevel = "REPLAY_LEVEL";
		public const string CakeRaceUnlockShown = "CakeRaceUnlockShown";
		public const string CakeRaceStartTutorialShown = "CakeRaceStartTutorialShown";
		public const string LootCrateTutorialShown = "LootCrateTutorialShown";
		// Misspelt in the original game.
		public const string BeginOpeningTutorialShown = "BeginOpeninTutorialShown";
		public const string LeaderboardOpened = "leaderboard_opened";
		public const string CakeRaceTotalLosses = "cake_race_total_losses";
		public const string CakeRaceCurrentWeek = "cake_race_current_week";
		public const string CakeRaceCurrentCup = "cake_race_current_cup";
		public const string CakeRaceShowCupAnimation = "cake_race_show_cup_animation";
		// The week the personal bests belong to.
		public const string CakeRacePersonalBestWeek = "cake_race_pb_week";
		public const string CakeRaceWeekWinsWeek = "cake_race_week_wins_week";
		public const string CakeRaceWeekWins = "cake_race_week_wins";
		public const string CakeRaceRewardedWeek = "cake_race_rewarded_week";
		public const string CakeRaceRewardCup = "cake_race_reward_cup";
		public const string CakeRaceCoinsWon = "cake_race_coins_won";
		public const string CakeRaceGoldTrophiesWon = "cake_race_gold_trophies_won";
		public const string CakeRaceSilverTrophiesWon = "cake_race_silver_trophies_won";
		public const string CakeRaceBronzeTrophiesWon = "cake_race_bronze_trophies_won";
		public const string CakeRaceHighestRank = "cake_race_highest_rank";
		public const string CakeRaceFirstDay = "cake_race_first_day";
		public const string CakeRaceLastPlayed = "cake_race_last_played";
		public const string CakeRaceDaysPlayed = "cake_race_days_played";
		// The workshop: the crafting machine's scrap, its tutorial step and
		// the alien machine's first showing.
		public const string MachineScrapAmount = "Machine_scrap_amount";
		public const string WorkshopTutorial = "Workshop_Tutorial";
		public const string WorkshopVisited = "Workshop_Visited";
		public const string CollectedFirstLootCrate = "CollectedFirstLootCrate";
		public const string AnyLootCrateCollected = "AnyLootCrateCollected";
		public const string AlienCraftingMachineShown = "AlienCraftingMachineShown";
		public const string PowerupTutorialShown = "PowerupTutorialShown";
		public const string LastShopPage = "LastShopPage";
		// The gold crate given once with the special sandbox (ShopManager).
		public const string SpecialSandboxGoldenCrate = "S-F_GoldenCrate";
		// How many custom parts (skins) are marked new.
		public const string NewParts = "NewParts";
		// The player's level and experience (PlayerProgress).
		public const string PlayerLevel = "player_level";
		public const string PlayerExperience = "player_experience";
		public const string PlayerPendingExperience = "player_pending_experience";
		// Loot crates: the slot whose crate is opening (its slot key), the
		// running totals, and the shop's free wood crate, which FreeLootCrate
		// records as FreeCrateCollected of the crate id FreeShopCrate (set in
		// Shop.prefab).
		public const string LootCrateSlotOpening = "LootCrateSlotOpening";
		public const string LootCratesAddedToSlots = "loot_crates_added_to_slots";
		public const string LootCratesUnlockedFromSlots = "loot_crates_unlocked_from_slots";
		public const string TotalPartsScrapped = "Total_parts_scrapped";
		public const string TotalPartsReceived = "Total_parts_received";
		public const string FreeShopCrateWood = "FreeShopCrateWood";
		// The daily challenges' first collection and their button's first showing.
		public const string FirstChallengeCollected = "FirstChallengeCollected";
		public const string DailyChallengeShown = "DailyChallengeShown";
		public const string DailyChallengeCutscene = "DailyChallengeCutscene";
		// The predefined part rewards given so far (PredefinedRewards).
		public const string PredefinedFirstRewardGiven = "Pre_FirstRewardGiven";
		public const string PredefinedRewardsGiven = "Pre_RewardsGiven";
		// A pig rescue reward waiting to be claimed: its RewardPigRescuePopup.RewardType
		// as a number, and its count.
		public const string PigRescueRewardType = "PigRescueRewardType";
		public const string PigRescueRewardCount = "PigRescueRewardCount";
		// The Amazon daily reward's state (RewardSystem).
		public const string AmazonTimerMode = "AmazonTimerMode";
		public const string AmazonRewardLevel = "AmazonRewardLevel";
		public const string AmazonRewardTime = "AmazonRewardTime";
		public const string AmazonResetTime = "AmazonResetTime";
		public const string AmazonRandomRewardSeed = "AmazonRandomRewardSeed";
		public const string AmazonPendingRewardLevel = "AmazonPendingRewardLevel";
		// The China build's content limit: set when the next level is limited,
		// shown and cleared by the level and episode selectors.
		public const string ShowContentLimitPopup = "show_content_limit_popup";
		// The prefab name of the main menu's background (LevelManager, GameManager).
		public const string MenuBackground = "MenuBackground";
		// The branded reward's gifts: when the first was given and how many since.
		public const string BrandedRewardGiftTime = "branded_reward_gift_time";
		public const string BrandedRewardGiftsToday = "branded_reward_gifts_today";
		// The king pig's feeding (DessertSelector, KingPigFeedButton).
		public const string KingPigFeedScale = "KingPigFeedScale";
		public const string LastDessertCount = "LastDessertCount";
		public const string KingPigVisited = "Kingpig_Visited";
		public const string CakeRaceIntroShown = "CakeRaceIntroShown";
		// Read by Pig but never written by this version of the game.
		public const string TraveledDistance = "traveledDistance";
		public const string RolledDistance = "rolledDistance";
		// LevelStars of the scene scenario_31, which ComicPlayer reads by name.
		public const string Scenario31Stars = "scenario_31_stars";
		// UnlockShown of the main menu's cake race button (the GameObject
		// CakeRaceButton), which the debug menu resets by name.
		public const string CakeRaceButtonUnlockShown = "UnlockShown_CakeRaceButton";

		public static string LevelCompleted(string levelName) => levelName + "_completed";

		// Set once the level has offered the tutorial book, or the mechanic.
		// The mechanic's key has a space where the tutorial's has an underscore.
		public static string LevelTutorialPromoted(string levelName) => string.Format("{0}_{1}", "Tutorial_Promotion_Count", levelName);

		public static string LevelMechanicPromoted(string levelName) => string.Format("{0} {1}", "Mechanic_Promotion_Count", levelName);

		public static string AutoBuildAvailable(string levelName) => levelName + "_autobuild_available";

		// The contraption slot a level last loaded (SchematicButton), kept apart
		// for cake races.
		public static string LastLoadedContraptionSlot(string levelName) => string.Format("{0}_LastLoadedContraptionSlotIndex", levelName);

		public static string CakeRaceLastLoadedContraptionSlot(string levelName) => string.Format("cr_{0}_LastLoadedContraptionSlotIndex", levelName);

		// Not a key by itself: the season part of CakeRaceSeasonWins and
		// CakeRaceSeasonLosses (CakeRaceMode.GetCurrentSeasonID).
		public static string CakeRaceSeasonId(int week, int year) => string.Format("{0:0000}_{1:0000}", week, year);

		// A cake race season's wins and losses, by CakeRaceSeasonId.
		public static string CakeRaceSeasonWins(string seasonId) => string.Format("Season_{0}_wins", seasonId);

		public static string CakeRaceSeasonLosses(string seasonId) => string.Format("Season_{0}_losses", seasonId);

		// The replay of a weekly track's personal best.
		public static string CakeRacePersonalBestReplay(int trackIndex) => string.Format("cake_race_track_{0}_pb_replay", trackIndex);

		// The stars of a level, and the star boxes collected in a sandbox.
		public static string LevelStars(string levelName) => levelName + "_stars";

		public static string BestTime(string levelName) => levelName + "_time";

		public static string Challenge(string levelName, int challengeNumber) => levelName + "_challenge_" + challengeNumber;

		public static string RowUnlockStarEffect(int episodeIndex, int row) => string.Concat(new object[] { "star_effect_ep_", episodeIndex, "_row_", row });

		public static string EpisodeThreeStarred(string episode) => episode + "_3starred";

		// A comic or cutscene the player has watched, by its scene name.
		public static string CutscenePlayed(string cutscene) => cutscene + "_played";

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

		// Where a sandbox's desserts were placed (BaseGameMode, LevelManager).
		public static string DessertPlacement(string levelName) => levelName + "_dessert_placement";

		public static string SecretPlaceDiscovered(string levelName) => "SECRET_DISCOVERED_" + levelName;

		public static string SecretStatueDiscovered(string levelName) => "SECRET_DISCOVERED_" + levelName + "_statue";

		public static string RotationTutorialCompleted(string levelName) => levelName + "_Rotation_Tutorial_Completed";

		// A cutscene scene played to its end.

		// An episode bundle's new content not yet seen (EpisodeButton).
		public static string EpisodeNewContent(string bundleName) => bundleName + "_new_content";

		// An AnimatedButton's unlock animation played, by the button's GameObject name.
		public static string UnlockShown(string buttonName) => string.Format("UnlockShown_{0}", buttonName);

		// A PartSecret found, under the key set on it in its prefab or scene:
		// SecretWilfred, SecretPineapple, and SecretPumpkin in the main menu.
		public static string PartSecretFound(string secretKey) => secretKey;

		// A level selector's one-time cutscene shown, under the saveId set in its
		// scene (Episode2LevelSelection's is ChiefPigExploded).
		public static string OneTimeCutsceneShown(string saveId) => saveId;

		// A dessert's count is stored under the dessert's own name.
		public static string Dessert(string dessertName) => dessertName;

		// A custom part (skin) is unlocked under its prefab's name
		// (CustomizationManager.UnlockPart).
		public static string CustomPartUnlocked(string partName) => partName;

		public static string CustomPartNew(string partName) => string.Format("{0}_isNew", partName);

		public static string CustomPartUsed(string partName) => string.Format("{0}_isUsed", partName);

		public static string TimerDate(string timerId) => string.Format("{0}_{1}", timerId, "date");

		// A loot crate slot's state and crate (LootCrateSlotValues), also the id
		// of the slot's timer.
		public static string LootCrateSlot(int index) => string.Format("LootCrateSlot_{0}", index);

		// The daily challenge at an index (0 to 2): its level and whether it was
		// collected and revealed (DailyChallenge).
		public static string DailyChallengeLevelName(int index) => string.Format("DailyChallenge_{0}_LevelName", index);

		public static string DailyChallengeEpisodeIndex(int index) => string.Format("DailyChallenge_{0}_EpisodeIndex", index);

		public static string DailyChallengeLevelIndex(int index) => string.Format("DailyChallenge_{0}_LevelIndex", index);

		public static string DailyChallengePositionIndex(int index) => string.Format("DailyChallenge_{0}_PositionIndex", index);

		public static string DailyChallengeCollected(int index) => string.Format("DailyChallenge_{0}_Collected", index);

		public static string DailyChallengeRevealed(int index) => string.Format("DailyChallenge_{0}_Revealed", index);

		public static string DailyChallengeAdRevealed(int index) => string.Format("DailyChallenge_{0}_AdRevealed", index);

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
