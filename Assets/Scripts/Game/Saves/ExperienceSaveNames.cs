namespace RiseAndSwine.Saves
{
	/// <summary>
	/// The text Progress.dat uses for each PlayerProgress.ExperienceType: the
	/// experience already given for a source (ProgressKeys.ExperienceGiven).
	/// Each literal is the member name the game saved with ToString(), and the
	/// text is the save format: never edit it. tools/namecheck checks and
	/// snapshots the table as it does LootCrateSaveNames; the app config still
	/// looks the types up by name.
	/// </summary>
	public static class ExperienceSaveNames
	{
		public static SaveName Of(PlayerProgress.ExperienceType experienceType) => new SaveName(experienceType switch
		{
			PlayerProgress.ExperienceType.UnknownSource => "UnknownSource",
			PlayerProgress.ExperienceType.LevelComplete1Star => "LevelComplete1Star",
			PlayerProgress.ExperienceType.LevelComplete2Star => "LevelComplete2Star",
			PlayerProgress.ExperienceType.LevelComplete3Star => "LevelComplete3Star",
			PlayerProgress.ExperienceType.JokerLevelComplete1Star => "JokerLevelComplete1Star",
			PlayerProgress.ExperienceType.JokerLevelComplete2Star => "JokerLevelComplete2Star",
			PlayerProgress.ExperienceType.JokerLevelComplete3Star => "JokerLevelComplete3Star",
			PlayerProgress.ExperienceType.StarBoxCollectedSandbox => "StarBoxCollectedSandbox",
			PlayerProgress.ExperienceType.PartBoxCollectedSandbox => "PartBoxCollectedSandbox",
			PlayerProgress.ExperienceType.KingBurp => "KingBurp",
			PlayerProgress.ExperienceType.HiddenSkullFound => "HiddenSkullFound",
			PlayerProgress.ExperienceType.AllHiddenSkullsFound => "AllHiddenSkullsFound",
			PlayerProgress.ExperienceType.HiddenStatueFound => "HiddenStatueFound",
			PlayerProgress.ExperienceType.AllHiddenStatuesFound => "AllHiddenStatuesFound",
			PlayerProgress.ExperienceType.CommonPartCrafted => "CommonPartCrafted",
			PlayerProgress.ExperienceType.RarePartCrafted => "RarePartCrafted",
			PlayerProgress.ExperienceType.EpicPartCrafted => "EpicPartCrafted",
			PlayerProgress.ExperienceType.NewCommonPartViewed => "NewCommonPartViewed",
			PlayerProgress.ExperienceType.NewRarePartViewed => "NewRarePartViewed",
			PlayerProgress.ExperienceType.NewEpicPartViewed => "NewEpicPartViewed",
			PlayerProgress.ExperienceType.EveryplayVideoShared => "EveryplayVideoShared",
			PlayerProgress.ExperienceType.WinCakeRace => "WinCakeRace",
			PlayerProgress.ExperienceType.LoseCakeRace => "LoseCakeRace",
			PlayerProgress.ExperienceType.DailyLootCrateCollected1st => "DailyLootCrateCollected1st",
			PlayerProgress.ExperienceType.DailyLootCrateCollected2nd => "DailyLootCrateCollected2nd",
			PlayerProgress.ExperienceType.DailyLootCrateCollected3rd => "DailyLootCrateCollected3rd",
			PlayerProgress.ExperienceType.LegendaryPartCrafted => "LegendaryPartCrafted",
			PlayerProgress.ExperienceType.NewLegendaryPartViewed => "NewLegendaryPartViewed",
			// An undefined value is saved as its number. ExperienceType is
			// [Flags], so Enum.ToString() wrote an undefined value that is an OR
			// of members as their names ("LevelComplete2Star, KingBurp"); the game
			// only passes members, so no saved key has that form.
			_ => ((int)experienceType).ToString(),
		});
	}
}
