namespace RiseAndSwine.Store
{
	public enum ShopProduct
	{
		Undefined,
		UnlockFullVersion,
		UnlockSpecialSandbox,
		BlueprintSmall,
		BlueprintMedium,
		BlueprintLarge,
		BlueprintHuge,
		BlueprintUltimate,
		SuperGlueSmall,
		SuperGlueMedium,
		SuperGlueLarge,
		SuperGlueHuge,
		SuperGlueUltimate,
		SuperMagnetSmall,
		SuperMagnetMedium,
		SuperMagnetLarge,
		SuperMagnetHuge,
		SuperMagnetUltimate,
		TurboChargeSmall,
		TurboChargeMedium,
		TurboChargeLarge,
		TurboChargeHuge,
		TurboChargeUltimate,
		PermanentBlueprint,
		BundleStarterPack,
		BundleMediumPack,
		BundleBigPack,
		UnlockTenLevels,
		UnlockEpisode,
		AddTenDesserts,
		UnlockNineLevels,
		NightVisionSmall,
		NightVisionMedium,
		NightVisionLarge,
		NightVisionHuge,
		NightVisionUltimate,
		SnoutCoinPackSmall,
		SnoutCoinPackMedium,
		SnoutCoinPackLarge,
		SnoutCoinPackHuge,
		SnoutCoinPackUltimate,
		BundleHugePack,
		StarterPack,
		BlueprintSingle,
		SuperGlueSingle,
		SuperMagnetSingle,
		TurboChargeSingle,
		NightVisionSingle,
		WoodenLootCrate,
		MetalLootCrate,
		GoldenLootCrate,
		WoodenLootCrateSale,
		MetalLootCrateSale,
		GoldenLootCrateSale,
		GoldenLootCratePack,
		SnoutCoinPackSmallSale,
		SnoutCoinPackMediumSale,
		SnoutCoinPackLargeSale,
		SnoutCoinPackHugeSale,
		SnoutCoinPackUltimateSale
	}

	public enum CurrencyType
	{
		RealMoney,
		SnoutCoin,
		Scrap
	}

	public class ShopBundleItem
	{
		public ShopBundleItem(BundleItemType type, int count)
		{
			this.type = type;
			this.count = count;
		}

		public BundleItemType type;

		public int count;

		public enum BundleItemType
		{
			Blueprint,
			SuperGlue,
			SuperMagnet,
			TurboCharge,
			NightVision
		}
	}
}
