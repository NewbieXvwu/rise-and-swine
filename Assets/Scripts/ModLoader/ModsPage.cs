using System;
using System.Collections.Generic;

namespace RiseAndSwine.ModLoader
{
	/// <summary>What the Mods page shows for one installed mod.</summary>
	public enum ModEntryState
	{
		/// <summary>Enabled in the profile and loadable.</summary>
		On = 0,

		/// <summary>Installed and loadable, but not enabled.</summary>
		Off = 1,

		/// <summary>Its manifest, files or dependencies are wrong; <see cref="ModsPageEntry.Reason" /> says how.</summary>
		Broken = 2,

		/// <summary>A code mod, and this player cannot load code (<see cref="ModLoaderCapabilities.CodeMods" />).</summary>
		CodeNotSupported = 3,
	}

	/// <summary>One installed mod as the Mods page lists it.</summary>
	public sealed class ModsPageEntry
	{
		internal ModsPageEntry(string id, string name, string version, bool isCodeMod, bool isEnabled, ModEntryState state, string reason)
		{
			Id = id;
			Name = name;
			Version = version;
			IsCodeMod = isCodeMod;
			IsEnabled = isEnabled;
			State = state;
			Reason = reason;
		}

		/// <summary>The mod ID, or the folder name when the manifest could not be read.</summary>
		public string Id { get; }

		/// <summary>The display name, or the ID when the manifest has none.</summary>
		public string Name { get; }

		/// <summary>The manifest version, or null.</summary>
		public string Version { get; }

		/// <summary>True when the mod declares or ships assemblies.</summary>
		public bool IsCodeMod { get; }

		/// <summary>True when the profile lists the mod, whether or not it can load.</summary>
		public bool IsEnabled { get; }

		public ModEntryState State { get; }

		/// <summary>The loader's first reason for <see cref="ModEntryState.Broken" />, otherwise null.</summary>
		public string Reason { get; }
	}

	/// <summary>
	/// What the Mods page shows: the running session, what the next start will do, and
	/// the installed mods. Read from disk only when the page is built, so a vanilla
	/// session never scans <c>mods/</c> until the player opens the page.
	/// </summary>
	public sealed class ModsPageModel
	{
		internal ModsPageModel(
			ModSessionInfo session,
			string profileName,
			ModProfileConfig profile,
			bool modsOnAtNextStart,
			IReadOnlyList<ModsPageEntry> mods,
			bool restartNeeded)
		{
			Session = session;
			ProfileName = profileName;
			Profile = profile;
			ModsOnAtNextStart = modsOnAtNextStart;
			Mods = mods;
			RestartNeeded = restartNeeded;
		}

		/// <summary>The session this run started with.</summary>
		public ModSessionInfo Session { get; }

		/// <summary>The profile the page edits: the active one, or <see cref="ModsPage.DefaultProfileName" />.</summary>
		public string ProfileName { get; }

		/// <summary>That profile, or null when it does not exist yet.</summary>
		public ModProfileConfig Profile { get; }

		/// <summary>True when <c>profiles/active.json</c> exists, so the next start loads the profile.</summary>
		public bool ModsOnAtNextStart { get; }

		/// <summary>Installed mods, sorted by ID.</summary>
		public IReadOnlyList<ModsPageEntry> Mods { get; }

		/// <summary>True when the next start would load something other than this session did.</summary>
		public bool RestartNeeded { get; }
	}

	/// <summary>
	/// Reads and changes the mod setup for the Mods page. Every change only edits
	/// <c>profiles/</c> and takes effect at the next start: the session's save directory
	/// and published content are fixed before the first scene.
	/// </summary>
	public static class ModsPage
	{
		/// <summary>The profile the page creates; one player needs one profile.</summary>
		public const string DefaultProfileName = "modded";

		/// <summary>
		/// Reads the page for <paramref name="session" />. Returns null in an automation
		/// session, whose save root is not the player's, and when there is no save root.
		/// </summary>
		public static ModsPageModel Read(ModSessionInfo session, bool codeModsSupported, IModLog log = null)
		{
			if (session == null || session.IsAutomation || string.IsNullOrEmpty(session.SaveRoot))
			{
				return null;
			}
			string saveRoot = session.SaveRoot;
			IModLog effectiveLog = log ?? UnityModLog.Default;

			ModActiveProfileReadResult active = ModProfileStore.ReadActiveProfile(saveRoot, effectiveLog);
			bool modsOn = active.Exists;
			string profileName = active.Exists && active.IsSuccess ? active.Record.ProfileName : DefaultProfileName;
			ModProfileReadResult profileRead = ModProfileStore.ReadProfile(saveRoot, profileName, effectiveLog);
			ModProfileConfig profile = profileRead.Profile;
			IReadOnlyList<string> enabled = profile != null ? profile.EnabledMods : Array.Empty<string>();

			ModDiscoveryResult discovery = ModDiscovery.Scan(ModProfileStore.GetModsDirectory(saveRoot), effectiveLog);
			ModResolveOptions defaults = ModResolveOptions.ForCurrentRuntime(enabled, null, effectiveLog);
			ModResolutionResult resolution = ModResolver.Resolve(discovery, new ModResolveOptions(
				defaults.ApiVersion,
				defaults.GameVersion,
				defaults.BundleTarget,
				codeModsSupported,
				enabled,
				effectiveLog));

			var enabledSet = new HashSet<string>(enabled, StringComparer.Ordinal);
			var entries = new List<ModsPageEntry>();
			foreach (ResolvedMod mod in resolution.AllMods)
			{
				entries.Add(Entry(mod, enabledSet.Contains(mod.Id), codeModsSupported));
			}
			entries.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));

			return new ModsPageModel(session, profileName, profile, modsOn, entries, IsRestartNeeded(session, modsOn, enabled));
		}

		/// <summary>
		/// Turns mods on for the next start: creates <see cref="DefaultProfileName" /> when no
		/// profile exists yet (a copy of the vanilla saves, or blank) and makes it active.
		/// Turning mods on is the player's explicit retry, so a crash marker left by an
		/// earlier start is cleared too; otherwise that start would be blocked again.
		/// </summary>
		public static ModProfileOperationResult TurnModsOn(
			string saveRoot,
			string profileName,
			ModProfileCreationMode creationMode,
			string vanillaInstallId)
		{
			ModProfileReadResult existing = ModProfileStore.ReadProfile(saveRoot, profileName);
			if (existing.Profile == null)
			{
				ModProfileOperationResult created = ModProfileStore.CreateProfile(saveRoot, profileName, creationMode, vanillaInstallId);
				if (!created.IsSuccess)
				{
					return created;
				}
			}
			ModProfileOperationResult activated = ModProfileStore.SetActiveProfile(saveRoot, profileName);
			if (activated.IsSuccess && !TryAgain(saveRoot, profileName, out string markerError))
			{
				return ModProfileOperationResult.Failure(markerError);
			}
			return activated;
		}

		/// <summary>Turns mods off for the next start; the profile and its saves stay.</summary>
		public static ModProfileOperationResult TurnModsOff(string saveRoot)
		{
			return ModProfileStore.ClearActiveProfile(saveRoot);
		}

		/// <summary>Enables or disables <paramref name="modId" /> in the profile for the next start.</summary>
		public static ModProfileOperationResult SetModEnabled(string saveRoot, string profileName, string modId, bool enabled)
		{
			ModProfileReadResult read = ModProfileStore.ReadProfile(saveRoot, profileName);
			if (read.Profile == null)
			{
				return ModProfileOperationResult.Failure(read.ErrorMessage ?? ("Profile '" + profileName + "' does not exist."));
			}
			var ids = new List<string>(read.Profile.EnabledMods);
			ids.RemoveAll(id => id == modId);
			if (enabled)
			{
				ids.Add(modId);
			}
			return ModProfileStore.SetEnabledMods(saveRoot, profileName, ids);
		}

		/// <summary>
		/// Clears the crash marker that blocked this start, so the next start tries the
		/// profile again.
		/// </summary>
		public static bool TryAgain(string saveRoot, string profileName, out string error)
		{
			return ModProfileStore.TryClearCrashMarker(ModProfileStore.GetProfileDirectory(saveRoot, profileName), out error);
		}

		private static ModsPageEntry Entry(ResolvedMod mod, bool isEnabled, bool codeModsSupported)
		{
			DiscoveredMod discovered = mod.Discovered;
			string name = string.IsNullOrEmpty(discovered.DisplayName) ? mod.Id : discovered.DisplayName;
			string version = mod.Manifest != null ? mod.Manifest.Version.ToString() : null;
			ModEntryState state;
			string reason = null;
			if (!discovered.IsValid)
			{
				state = ModEntryState.Broken;
				reason = discovered.ErrorMessage;
			}
			else if (discovered.IsCodeMod && !codeModsSupported)
			{
				state = ModEntryState.CodeNotSupported;
			}
			else if (!isEnabled)
			{
				state = ModEntryState.Off;
			}
			else if (mod.IsLoaded)
			{
				state = ModEntryState.On;
			}
			else if (mod.DisableReasonKind == ModDisableReasonKind.CodeModsNotSupported)
			{
				state = ModEntryState.CodeNotSupported;
			}
			else
			{
				state = ModEntryState.Broken;
				reason = mod.DisableReason;
			}
			return new ModsPageEntry(mod.Id, name, version, discovered.IsCodeMod, isEnabled, state, reason);
		}

		private static bool IsRestartNeeded(ModSessionInfo session, bool modsOn, IReadOnlyList<string> enabled)
		{
			if (session.IsBlocked)
			{
				// Nothing was loaded; any start differs from this one.
				return true;
			}
			if (modsOn != session.IsProfile)
			{
				return true;
			}
			if (!modsOn)
			{
				return false;
			}
			var running = new HashSet<string>(session.LoadedModIds, StringComparer.Ordinal);
			return !running.SetEquals(enabled);
		}
	}
}
