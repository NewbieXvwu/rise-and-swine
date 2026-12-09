using System;
using System.Collections.Generic;
using RiseAndSwine.ModLoader;
using UnityEngine;

namespace RiseAndSwine.Localization
{
	/// <summary>
	/// The mod localization tables published for this session (stage 2 of the mod loader,
	/// before the first scene). <see cref="Localizer" /> lays them over the vanilla texts.
	/// Outside a mod profile session nothing is ever published and <see cref="Published" />
	/// stays null, so the vanilla texts are built exactly as before.
	/// </summary>
	internal static class ModLocalization
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_published = null;
		}

		private static ModLocalizationOverlay s_published = null;

		/// <summary>The published overlay, or null when no mod has localization tables.</summary>
		internal static ModLocalizationOverlay Published => s_published;

		/// <summary>
		/// Publishes <paramref name="table" /> after every table published before it and
		/// returns a warning for each vanilla text an earlier mod already overrides.
		/// </summary>
		internal static IReadOnlyList<string> Publish(ModLocalizationTable table)
		{
			if (table.IsEmpty)
			{
				return Array.Empty<string>();
			}
			if (s_published == null)
			{
				s_published = new ModLocalizationOverlay(Localizer.FallbackLocale);
			}
			return s_published.Add(table);
		}
	}
}
