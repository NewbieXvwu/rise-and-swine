using System.Collections.Generic;
using RiseAndSwine.Localization;
using RiseAndSwine.ModLoader;

namespace RiseAndSwine.Core
{
	/// <summary>
	/// Checks and publishes the content of data mods for <see cref="ModSessionCoordinator" />.
	/// Stage 1 reads every enabled mod's content without changing anything, so a bad table
	/// blocks the session before a save directory opens; stage 2 publishes what stage 1
	/// read, in load order. Only a mod profile session reaches either stage. Today the only
	/// content is localization tables; parts and levels join with L5 and L6.
	/// </summary>
	internal sealed class ModContentStages : IModSessionStageHandler
	{
		private readonly Dictionary<string, ModLocalizationTable> m_localizationTables = new Dictionary<string, ModLocalizationTable>(System.StringComparer.Ordinal);
		private ModLocalizationRules m_localizationRules;
		private Dictionary<string, Dictionary<string, string>> m_vanillaTexts;

		public bool ValidateStageOne(ModSessionStageContext context, ResolvedMod mod, out string failureReason)
		{
			if (!ModLocalizationLoader.TryLoad(mod.Id, mod.Discovered.DirectoryPath, LocalizationRules(), out ModLocalizationTable table, out string error))
			{
				failureReason = "Mod '" + mod.Id + "' has an invalid localization table: " + error;
				return false;
			}
			m_localizationTables[mod.Id] = table;
			failureReason = null;
			return true;
		}

		public void PublishStageTwo(ModSessionStageContext context, ResolvedMod mod)
		{
			foreach (string warning in ModLocalization.Publish(m_localizationTables[mod.Id]))
			{
				context.Log.LogWarning(mod.Id, warning);
			}
		}

		private ModLocalizationRules LocalizationRules()
		{
			if (m_localizationRules == null)
			{
				m_localizationRules = new ModLocalizationRules(Localizer.SupportedLocaleIds(), Localizer.FallbackLocale, VanillaText);
			}
			return m_localizationRules;
		}

		// Read on the first key that needs it, once per session: only a mod that overrides
		// vanilla text pays for parsing the vanilla localization file here.
		private string VanillaText(string textId, string localeId)
		{
			if (m_vanillaTexts == null)
			{
				m_vanillaTexts = Localizer.ReadVanillaTexts();
			}
			return Localizer.VanillaText(m_vanillaTexts, textId, localeId);
		}
	}
}
