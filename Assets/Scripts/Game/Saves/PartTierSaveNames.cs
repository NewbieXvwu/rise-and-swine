using RiseAndSwine.Parts;

namespace RiseAndSwine.Saves
{
	/// <summary>
	/// The text Progress.dat uses for each BasePart.PartTier: the parts crafted
	/// per tier (ProgressKeys.CraftCount). Each literal is the member name the
	/// game saved with ToString(), and the text is the save format: never edit
	/// it. tools/namecheck checks and snapshots the table as it does
	/// LootCrateSaveNames; the app config still looks the tiers up by name.
	/// </summary>
	public static class PartTierSaveNames
	{
		public static SaveName Of(BasePart.PartTier tier) => new SaveName(tier switch
		{
			BasePart.PartTier.Regular => "Regular",
			BasePart.PartTier.Common => "Common",
			BasePart.PartTier.Rare => "Rare",
			BasePart.PartTier.Epic => "Epic",
			BasePart.PartTier.Legendary => "Legendary",
			// An undefined value is saved as its number, as Enum.ToString() writes it.
			_ => ((int)tier).ToString(),
		});
	}
}
