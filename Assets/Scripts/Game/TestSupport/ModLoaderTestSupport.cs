#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.ModLoader;
using RiseAndSwine.Online;
using RiseAndSwine.Saves;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Reflection bridge allowing Editor <c>EnterPlayMode</c> tests to inspect resolved
	/// save directories, <see cref="InstallId" />, and main-menu arrival inside
	/// <c>Assembly-CSharp</c> without referencing <c>UnityEngine.PlayerPrefs</c> directly.
	/// </summary>
	public static class ModLoaderTestSupport
	{
		/// <summary>Reads <see cref="WPFPrefs.PersistentDataPath" /> in the active domain.</summary>
		public static string PersistentDataPath => WPFPrefs.PersistentDataPath;

		/// <summary>Reads the active profile/vanilla/ephemeral install ID via <see cref="InstallId" />.</summary>
		public static string GetOrCreateInstallId() => InstallId.GetOrCreate();

		/// <summary>Reads the current vanilla <c>PlayerPrefs</c> install ID without writing it.</summary>
		public static string GetExistingVanillaInstallId() => InstallId.TryGetExistingVanillaInstallId();

		/// <summary>Whether <see cref="InstallId.CanClearPlayerPrefs" /> allows clearing <c>PlayerPrefs</c>.</summary>
		public static bool CanClearPlayerPrefs => InstallId.CanClearPlayerPrefs;

		/// <summary>Simulates reaching the main menu, clearing the active profile's <c>loading.marker</c>.</summary>
		public static void NotifyMainMenuReached()
		{
			ModLoaderBootstrap.NotifyMainMenuReached();
		}

		/// <summary>
		/// Verifies <see cref="InstallId" /> vanilla round-trip behavior using an in-memory
		/// backing dictionary so real <c>PlayerPrefs</c> is never touched by tests.
		/// </summary>
		public static string VerifyMockedVanillaInstallId(out bool canClearInCurrentSession)
		{
			var mockStore = new Dictionary<string, string>(StringComparer.Ordinal);
			using (InstallId.OverrideVanillaPrefsForTests(mockStore))
			{
				canClearInCurrentSession = InstallId.CanClearPlayerPrefs;
				string first = InstallId.GetOrCreate();
				string second = InstallId.GetOrCreate();
				return first == second && mockStore.TryGetValue(InstallId.Key, out string stored) && stored == first
					? first
					: null;
			}
		}

		/// <summary>Resets ephemeral in-memory install ID state between test cases.</summary>
		public static void ResetEphemeralInstallId()
		{
			InstallId.ResetEphemeralForTests();
			InstallId.SetAutomationOverride(null);
		}
	}
}
#endif
