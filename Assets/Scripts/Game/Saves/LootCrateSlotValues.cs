namespace RiseAndSwine.Saves
{
	/// <summary>
	/// The value of a loot crate slot's key (LootCrateSlot_{index}): the slot's
	/// state and its crate type, by their LootCrateSlotStateSaveNames and
	/// LootCrateSaveNames text, joined with commas, and a third part "new"
	/// until the slot has shown the crate's appear animation. LootCrateSlot
	/// and MenuLootCrateSlotIndicator split it on commas. The text is the save
	/// format: never edit it. tools/namecheck holds this class to the rules of
	/// the key catalogues (ProgressKeys) and snapshots its shapes.
	/// </summary>
	public static class LootCrateSlotValues
	{
		// The third part of a slot a crate was just put in.
		public const string NewMarker = "new";

		public static string Slot(SaveName state, SaveName crateType) => string.Format("{0},{1}", state, crateType);

		public static string NewSlot(SaveName state, SaveName crateType) => string.Format("{0},{1},{2}", state, crateType, NewMarker);

		// A restored new slot drops the marker and keeps the first two parts as
		// it read them: "Inactive,wood,new" is written back as "Inactive,wood",
		// not as the table's "Inactive,Wood".
		public static string Restored(string state, string crateType) => string.Format("{0},{1}", state, crateType);
	}
}
