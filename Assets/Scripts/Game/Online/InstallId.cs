using System;
using System.Collections.Generic;
using RiseAndSwine.ModLoader;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Online
{
	/// <summary>
	/// Supplies the guest/support install ID according to the active <see cref="ModSessionKind" />:
	/// Vanilla persists in <c>PlayerPrefs</c>; Profile persists in <c>profile.json</c>; Automation
	/// and Blocked use an in-memory ephemeral ID (or capture offline override) without touching
	/// <c>PlayerPrefs</c>.
	/// </summary>
	internal static class InstallId
	{
		private const int DisplayNamePrefixLength = 6;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_automationOverride = null;
			s_ephemeralInstallId = null;
			s_vanillaPrefsOverride = null;
		}

		private static string s_automationOverride;
		private static string s_ephemeralInstallId;
		private static IDictionary<string, string> s_vanillaPrefsOverride;

		internal static bool CanClearPlayerPrefs
		{
			get
			{
#if UNITY_EDITOR
				if (!Application.isPlaying)
				{
					return false;
				}
#endif
				return ModLoaderRuntime.Session.IsVanilla;
			}
		}

		internal static void SetAutomationOverride(string installId)
		{
			s_automationOverride = string.IsNullOrEmpty(installId) ? null : installId;
		}

		internal static IDisposable OverrideVanillaPrefsForTests(IDictionary<string, string> backingStore)
		{
			IDictionary<string, string> previous = s_vanillaPrefsOverride;
			s_vanillaPrefsOverride = backingStore;
			return new VanillaPrefsOverrideScope(previous);
		}

		internal static void ResetEphemeralForTests()
		{
			s_ephemeralInstallId = null;
		}

		internal static string TryGetExistingVanillaInstallId()
		{
			if (s_vanillaPrefsOverride != null)
			{
				// The test override may hold no install ID yet, as PlayerPrefs may not.
				return s_vanillaPrefsOverride.TryGetValue(PrefsKeys.HatchInstallId, out string mocked) && !string.IsNullOrEmpty(mocked)
					? mocked
					: null;
			}
			string existing = PlayerPrefs.GetString(PrefsKeys.HatchInstallId, string.Empty);
			return string.IsNullOrEmpty(existing) ? null : existing;
		}

		internal static string GetOrCreate()
		{
			ModSessionInfo session = ModLoaderRuntime.Session;
			switch (session.Kind)
			{
				case ModSessionKind.Vanilla:
					return GetOrCreateVanilla();
				case ModSessionKind.Profile:
					return GetOrCreateProfile(session);
				case ModSessionKind.Automation:
					if (!string.IsNullOrEmpty(s_automationOverride))
					{
						return s_automationOverride;
					}
					return GetOrCreateEphemeral();
				case ModSessionKind.Blocked:
				default:
					return GetOrCreateEphemeral();
			}
		}

		internal static string FormatGuestDisplayName(string installId)
		{
			string prefix = installId.Length >= DisplayNamePrefixLength
				? installId.Substring(0, DisplayNamePrefixLength)
				: installId;
			return "guest-" + prefix;
		}

		private static string GetOrCreateVanilla()
		{
			if (s_vanillaPrefsOverride != null)
			{
				if (!s_vanillaPrefsOverride.TryGetValue(PrefsKeys.HatchInstallId, out string mocked) || string.IsNullOrEmpty(mocked))
				{
					mocked = Guid.NewGuid().ToString("N");
					s_vanillaPrefsOverride[PrefsKeys.HatchInstallId] = mocked;
				}
				return mocked;
			}
			string installId = PlayerPrefs.GetString(PrefsKeys.HatchInstallId, string.Empty);
			if (string.IsNullOrEmpty(installId))
			{
				installId = Guid.NewGuid().ToString("N");
				PlayerPrefs.SetString(PrefsKeys.HatchInstallId, installId);
				PlayerPrefs.Save();
			}
			return installId;
		}

		private static string GetOrCreateProfile(ModSessionInfo session)
		{
			if (!string.IsNullOrEmpty(session.InstallId))
			{
				return session.InstallId;
			}
			string generated = Guid.NewGuid().ToString("N");
			if (ModProfileStore.TryEnsureInstallId(
				session.SaveRoot,
				session.ProfileName,
				generated,
				out string persisted,
				out string error))
			{
				return persisted;
			}
			Debug.LogError("[ModLoader] Failed to persist profile install ID: " + error);
			return GetOrCreateEphemeral();
		}

		private static string GetOrCreateEphemeral()
		{
			if (string.IsNullOrEmpty(s_ephemeralInstallId))
			{
				s_ephemeralInstallId = Guid.NewGuid().ToString("N");
			}
			return s_ephemeralInstallId;
		}

		private sealed class VanillaPrefsOverrideScope : IDisposable
		{
			private readonly IDictionary<string, string> m_previous;
			private bool m_disposed;

			public VanillaPrefsOverrideScope(IDictionary<string, string> previous)
			{
				m_previous = previous;
			}

			public void Dispose()
			{
				if (m_disposed)
				{
					return;
				}
				m_disposed = true;
				s_vanillaPrefsOverride = m_previous;
			}
		}
	}
}
