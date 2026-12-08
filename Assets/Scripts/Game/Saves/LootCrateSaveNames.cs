using RiseAndSwine.Rewards;

namespace RiseAndSwine.Saves
{
	/// <summary>
	/// The text Progress.dat uses for each LootCrateType: the crate counts
	/// (ProgressKeys.CrateAmount), the crates collected, the free crates and the
	/// crate type in a loot crate slot's value. Each literal is the member name
	/// the game saved with ToString(), and the text is the save format: never
	/// edit it. tools/namecheck requires one arm per member with a distinct
	/// literal and snapshots the table in expected/save-enum-names.txt by
	/// value, so renaming a member does not change the save (the app config
	/// and the crate graphics still look the members up by name, see
	/// expected/frozen-enums.txt).
	/// </summary>
	public static class LootCrateSaveNames
	{
		public static SaveName Of(LootCrateType crateType) => new SaveName(crateType switch
		{
			LootCrateType.None => "None",
			LootCrateType.Wood => "Wood",
			LootCrateType.Metal => "Metal",
			LootCrateType.Gold => "Gold",
			LootCrateType.Cardboard => "Cardboard",
			LootCrateType.Glass => "Glass",
			LootCrateType.Bronze => "Bronze",
			LootCrateType.Marble => "Marble",
			// An undefined value is saved as its number, as Enum.ToString() writes it.
			_ => ((int)crateType).ToString(),
		});

		/// <summary>
		/// The crate type of a loot crate slot's value, read the way the slot
		/// always read it, with Enum.Parse(type, text, ignoreCase: true): see
		/// SaveName.Parse.
		/// </summary>
		public static LootCrateType Parse(string text) => SaveName.Parse<LootCrateType>(text, Of);
	}
}
