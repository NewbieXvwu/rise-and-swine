using RiseAndSwine.Rewards;

namespace RiseAndSwine.Saves
{
	/// <summary>
	/// The text the value of a loot crate slot (LootCrateSlotValues) uses for
	/// the slot's LootCrateSlot.State. Each literal is the member name the game
	/// saved with ToString(), and the text is the save format: never edit it.
	/// tools/namecheck checks and snapshots the table as it does
	/// LootCrateSaveNames.
	/// </summary>
	public static class LootCrateSlotStateSaveNames
	{
		public static SaveName Of(LootCrateSlot.State state) => new SaveName(state switch
		{
			LootCrateSlot.State.Empty => "Empty",
			LootCrateSlot.State.Inactive => "Inactive",
			LootCrateSlot.State.Locked => "Locked",
			LootCrateSlot.State.Unlocked => "Unlocked",
			// An undefined value is saved as its number, as Enum.ToString() writes it.
			_ => ((int)state).ToString(),
		});

		/// <summary>
		/// The state of a slot's value, read the way the slot restores it, with
		/// Enum.Parse(type, text, ignoreCase: true): see SaveName.Parse.
		/// </summary>
		public static LootCrateSlot.State Parse(string text) => SaveName.Parse<LootCrateSlot.State>(text, Of);

		/// <summary>
		/// Whether a slot's saved state is exactly the state's text. The main
		/// menu compares it this way, not through Parse, when it decides to show
		/// that a crate can be opened: "unlocked" or "3" shows no hint.
		/// </summary>
		public static bool IsExactly(string savedState, LootCrateSlot.State state) => savedState == Of(state).ToString();
	}
}
