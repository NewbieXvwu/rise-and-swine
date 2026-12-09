using System;
using System.Collections.Generic;
using System.IO;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Selects how <see cref="ModSessionCoordinator" /> resolves a session at startup.
	/// </summary>
	public enum ModSessionStartMode
	{
		AutoFromSaveRoot = 0,
		ForceVanilla = 1,
		Automation = 2,
	}

	/// <summary>
	/// Extension point used by L4/L5/L6/C1 to run read-only stage-1 checks before
	/// selecting the profile save directory and stage-2 content publishing afterwards.
	/// </summary>
	public interface IModSessionStageHandler
	{
		/// <summary>
		/// Performs read-only validation of <paramref name="mod" /> before any save
		/// directory is opened or <c>loading.marker</c> is written. Returning false
		/// blocks the session into <c>profiles/.blocked/</c>.
		/// </summary>
		bool ValidateStageOne(ModSessionStageContext context, ResolvedMod mod, out string failureReason);

		/// <summary>
		/// Publishes content from <paramref name="mod" /> after the profile save directory
		/// has been committed. An exception disables only this mod for the session.
		/// </summary>
		void PublishStageTwo(ModSessionStageContext context, ResolvedMod mod);
	}

	/// <summary>
	/// Read-only context supplied to <see cref="IModSessionStageHandler" /> during startup.
	/// </summary>
	public sealed class ModSessionStageContext
	{
		internal ModSessionStageContext(
			string saveRoot,
			ModProfileConfig profile,
			ModResolutionResult resolution,
			IModLog log)
		{
			SaveRoot = saveRoot;
			Profile = profile;
			Resolution = resolution;
			Log = log;
		}

		/// <summary>Vanilla save root path.</summary>
		public string SaveRoot { get; }

		/// <summary>Target profile configuration.</summary>
		public ModProfileConfig Profile { get; }

		/// <summary>Resolved mod set and topological load order.</summary>
		public ModResolutionResult Resolution { get; }

		/// <summary>Diagnostic mod logger.</summary>
		public IModLog Log { get; }
	}

	/// <summary>
	/// Read-only snapshot of the active session kind, save paths, and published mod IDs.
	/// </summary>
	public sealed class ModSessionInfo
	{
		internal ModSessionInfo(
			ModSessionKind kind,
			string saveRoot,
			string saveDirectory,
			string profileName,
			ModProfileCreationMode? profileCreationMode,
			string installId,
			IReadOnlyList<string> loadedModIds,
			ModResolutionResult resolution,
			bool hadCrashMarker,
			ModSessionBlockReason blockReason,
			string blockMessage,
			IReadOnlyList<string> warnings)
		{
			Kind = kind;
			SaveRoot = saveRoot;
			SaveDirectory = saveDirectory;
			ProfileName = profileName;
			ProfileCreationMode = profileCreationMode;
			InstallId = installId;
			LoadedModIds = loadedModIds ?? Array.Empty<string>();
			Resolution = resolution;
			HadCrashMarker = hadCrashMarker;
			BlockReason = blockReason;
			BlockMessage = blockMessage;
			Warnings = warnings ?? Array.Empty<string>();
		}

		/// <summary>Resolved session kind.</summary>
		public ModSessionKind Kind { get; }

		/// <summary>Base save root (<c>WPFPrefs.SaveRoot</c>).</summary>
		public string SaveRoot { get; }

		/// <summary>Resolved save directory for this session.</summary>
		public string SaveDirectory { get; }

		/// <summary>Active profile name when <see cref="Kind" /> is Profile or Blocked for a named profile.</summary>
		public string ProfileName { get; }

		/// <summary>Creation mode of the active profile, if available.</summary>
		public ModProfileCreationMode? ProfileCreationMode { get; }

		/// <summary>Profile install ID from <c>profile.json</c> when <see cref="Kind" /> is Profile.</summary>
		public string InstallId { get; }

		/// <summary>Mod IDs whose content published cleanly in stage 2 (empty unless <see cref="Kind" /> is Profile).</summary>
		public IReadOnlyList<string> LoadedModIds { get; }

		/// <summary>Mod resolution result when discovery/resolution ran; otherwise null.</summary>
		public ModResolutionResult Resolution { get; }

		/// <summary>True when a leftover <c>loading.marker</c> triggered blocking.</summary>
		public bool HadCrashMarker { get; }

		/// <summary>Structured reason when <see cref="Kind" /> is <see cref="ModSessionKind.Blocked" />.</summary>
		public ModSessionBlockReason BlockReason { get; }

		/// <summary>Human-readable reason when <see cref="Kind" /> is <see cref="ModSessionKind.Blocked" />.</summary>
		public string BlockMessage { get; }

		/// <summary>Non-fatal warnings collected while starting the session.</summary>
		public IReadOnlyList<string> Warnings { get; }

		/// <summary>True when <see cref="Kind" /> is <see cref="ModSessionKind.Vanilla" />.</summary>
		public bool IsVanilla => Kind == ModSessionKind.Vanilla;

		/// <summary>True when <see cref="Kind" /> is <see cref="ModSessionKind.Automation" />.</summary>
		public bool IsAutomation => Kind == ModSessionKind.Automation;

		/// <summary>True when <see cref="Kind" /> is <see cref="ModSessionKind.Profile" />.</summary>
		public bool IsProfile => Kind == ModSessionKind.Profile;

		/// <summary>True when <see cref="Kind" /> is <see cref="ModSessionKind.Blocked" />.</summary>
		public bool IsBlocked => Kind == ModSessionKind.Blocked;
	}

	/// <summary>
	/// Executes the two-phase startup protocol for a mod session:
	/// stage 1 validates profile metadata, crash markers, manifests, and content read-only
	/// before settling the save directory; stage 2 publishes content after the profile
	/// directory and <c>loading.marker</c> are committed.
	/// </summary>
	public static class ModSessionCoordinator
	{
		internal const string SimPortFlag = "-rs-sim-port";
		internal const string CaptureFlag = "-rs-capture";
		internal const string ReplaySessionFlag = "-rsReplaySession";
		internal const string VanillaFlag = "-rs-vanilla";

		/// <summary>
		/// Maps standalone/player command-line arguments to the startup session mode.
		/// Automation flags take precedence over <c>-rs-vanilla</c>, and both override
		/// <c>profiles/active.json</c>.
		/// </summary>
		public static ModSessionStartMode DeterminePlayerStartMode(string[] args)
		{
			if (HasCommandLineFlag(args, SimPortFlag)
				|| HasCommandLineFlag(args, CaptureFlag)
				|| HasCommandLineFlag(args, ReplaySessionFlag))
			{
				return ModSessionStartMode.Automation;
			}
			if (HasCommandLineFlag(args, VanillaFlag))
			{
				return ModSessionStartMode.ForceVanilla;
			}
			return ModSessionStartMode.AutoFromSaveRoot;
		}

		private static bool HasCommandLineFlag(string[] args, string flag)
		{
			if (args == null || string.IsNullOrEmpty(flag))
			{
				return false;
			}
			string prefix = flag + "=";
			for (int i = 0; i < args.Length; i++)
			{
				string arg = args[i];
				if (string.IsNullOrEmpty(arg))
				{
					continue;
				}
				if (string.Equals(arg, flag, StringComparison.Ordinal)
					|| arg.StartsWith(prefix, StringComparison.Ordinal))
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// Runs startup session resolution against <paramref name="saveRoot" />.
		/// </summary>
		public static ModSessionInfo StartSession(
			string saveRoot,
			ModSessionStartMode mode,
			IModSessionStageHandler stageHandler = null,
			IModLog log = null,
			SemVer? apiVersion = null,
			SemVer? gameVersion = null,
			string bundleTarget = null,
			bool? codeModsSupported = null,
			Action<string> onSaveDirectorySettled = null,
			Func<IModSessionStageHandler> stageHandlerFactory = null)
		{
			IModLog effectiveLog = log ?? UnityModLog.Default;
			string trackedProfileName = null;
			ModProfileCreationMode? trackedCreationMode = null;
			ModResolutionResult trackedResolution = null;
			var trackedWarnings = new List<string>();

			try
			{
				if (mode == ModSessionStartMode.ForceVanilla || mode == ModSessionStartMode.Automation)
				{
					ModSessionKind kind = mode == ModSessionStartMode.Automation
						? ModSessionKind.Automation
						: ModSessionKind.Vanilla;
					onSaveDirectorySettled?.Invoke(saveRoot);
					return new ModSessionInfo(
						kind,
						saveRoot,
						saveRoot,
						null,
						null,
						null,
						Array.Empty<string>(),
						null,
						false,
						ModSessionBlockReason.None,
						null,
						Array.Empty<string>());
				}

				ModActiveProfileReadResult activeRead = ModProfileStore.ReadActiveProfile(saveRoot, effectiveLog);
				if (!activeRead.Exists)
				{
					onSaveDirectorySettled?.Invoke(saveRoot);
					return new ModSessionInfo(
						ModSessionKind.Vanilla,
						saveRoot,
						saveRoot,
						null,
						null,
						null,
						Array.Empty<string>(),
						null,
						false,
						ModSessionBlockReason.None,
						null,
						Array.Empty<string>());
				}

				if (!activeRead.IsSuccess)
				{
					string reason = WithRecoveryHint(saveRoot, activeRead.ErrorMessage);
					effectiveLog.LogError(null, reason);
					return CreateBlockedSession(
						saveRoot,
						null,
						null,
						null,
						false,
						activeRead.BlockReason,
						reason,
						activeRead.Warnings,
						effectiveLog,
						onSaveDirectorySettled);
				}

				trackedProfileName = activeRead.Record.ProfileName;
				ModProfileReadResult profileRead = ModProfileStore.ReadProfile(saveRoot, trackedProfileName, effectiveLog);
				trackedWarnings.AddRange(activeRead.Warnings);
				trackedWarnings.AddRange(profileRead.Warnings);
				if (profileRead.Profile != null)
				{
					trackedCreationMode = profileRead.Profile.CreationMode;
				}

				if (!profileRead.IsSuccess)
				{
					string reason = WithRecoveryHint(saveRoot, profileRead.ErrorMessage);
					effectiveLog.LogError(null, reason);
					return CreateBlockedSession(
						saveRoot,
						trackedProfileName,
						trackedCreationMode,
						null,
						profileRead.HasCrashMarker,
						profileRead.BlockReason,
						reason,
						trackedWarnings,
						effectiveLog,
						onSaveDirectorySettled);
				}

				ModProfileConfig profile = profileRead.Profile;
				// Only a profile session gets this far, so vanilla and automation sessions
				// never create the handler or anything it holds.
				if (stageHandler == null && stageHandlerFactory != null)
				{
					stageHandler = stageHandlerFactory();
				}
				ModDiscoveryResult discovery = ModDiscovery.Scan(ModProfileStore.GetModsDirectory(saveRoot), effectiveLog);
				ModResolveOptions resolveOptions = BuildResolveOptions(
					profile.EnabledMods,
					effectiveLog,
					apiVersion,
					gameVersion,
					bundleTarget,
					codeModsSupported);
				trackedResolution = ModResolver.Resolve(discovery, resolveOptions);

				if (!TryFindFirstEnabledModFailure(profile.EnabledMods, trackedResolution, out string modFailureReason))
				{
					string reason = WithRecoveryHint(saveRoot, modFailureReason);
					effectiveLog.LogError(null, reason);
					return CreateBlockedSession(
						saveRoot,
						trackedProfileName,
						profile.CreationMode,
						trackedResolution,
						false,
						ModSessionBlockReason.EnabledModInvalidOrDisabled,
						reason,
						trackedWarnings,
						effectiveLog,
						onSaveDirectorySettled);
				}

				var stageContext = new ModSessionStageContext(saveRoot, profile, trackedResolution, effectiveLog);
				if (stageHandler != null)
				{
					for (int index = 0; index < trackedResolution.LoadOrder.Count; index++)
					{
						ResolvedMod mod = trackedResolution.LoadOrder[index];
						bool stageOnePassed;
						string stageOneError;
						try
						{
							stageOnePassed = stageHandler.ValidateStageOne(stageContext, mod, out stageOneError);
						}
						catch (Exception ex)
						{
							stageOnePassed = false;
							stageOneError = "Stage 1 validation threw " + ex.GetType().Name + ": " + ex.Message;
						}

						if (!stageOnePassed)
						{
							string baseReason = string.IsNullOrEmpty(stageOneError)
								? "Mod '" + mod.Id + "' failed stage 1 validation."
								: stageOneError;
							string reason = WithRecoveryHint(saveRoot, baseReason);
							effectiveLog.LogError(mod.Id, reason);
							return CreateBlockedSession(
								saveRoot,
								trackedProfileName,
								profile.CreationMode,
								trackedResolution,
								false,
								ModSessionBlockReason.StageOneValidationFailed,
								reason,
								trackedWarnings,
								effectiveLog,
								onSaveDirectorySettled);
						}
					}
				}

				if (!ModProfileStore.TryWriteCrashMarker(profile.DirectoryPath, out string markerWriteError))
				{
					string reason = WithRecoveryHint(saveRoot, markerWriteError);
					effectiveLog.LogError(null, reason);
					return CreateBlockedSession(
						saveRoot,
						trackedProfileName,
						profile.CreationMode,
						trackedResolution,
						false,
						ModSessionBlockReason.InvalidProfile,
						reason,
						trackedWarnings,
						effectiveLog,
						onSaveDirectorySettled);
				}

				onSaveDirectorySettled?.Invoke(profile.DirectoryPath);

				var loadedModIds = new List<string>(trackedResolution.LoadOrder.Count);
				for (int index = 0; index < trackedResolution.LoadOrder.Count; index++)
				{
					ResolvedMod mod = trackedResolution.LoadOrder[index];
					if (stageHandler != null)
					{
						try
						{
							stageHandler.PublishStageTwo(stageContext, mod);
						}
						catch (Exception ex)
						{
							// Stage 2 runs after the profile save directory is committed:
							// disable only the throwing mod and keep the profile directory active.
							effectiveLog.LogError(mod.Id, "Stage 2 publish failed: " + ex.Message);
							continue;
						}
					}
					loadedModIds.Add(mod.Id);
				}

				return new ModSessionInfo(
					ModSessionKind.Profile,
					saveRoot,
					profile.DirectoryPath,
					trackedProfileName,
					profile.CreationMode,
					profile.InstallId,
					loadedModIds,
					trackedResolution,
					false,
					ModSessionBlockReason.None,
					null,
					trackedWarnings);
			}
			catch (Exception ex)
			{
				string reason = WithRecoveryHint(
					saveRoot,
					"Mod loader startup threw " + ex.GetType().Name + ": " + ex.Message);
				try
				{
					effectiveLog.LogError(null, reason);
				}
				catch
				{
				}
				return CreateBlockedSessionSafe(
					saveRoot,
					trackedProfileName,
					trackedCreationMode,
					trackedResolution,
					false,
					ModSessionBlockReason.StartupFailed,
					reason,
					trackedWarnings,
					effectiveLog,
					onSaveDirectorySettled);
			}
		}

		private static string WithRecoveryHint(string saveRoot, string message)
		{
			if (string.IsNullOrEmpty(saveRoot))
			{
				return message;
			}
			string activePath = ModProfileStore.GetActiveProfilePath(saveRoot);
			string baseMessage = string.IsNullOrEmpty(message) ? "Mod session startup was blocked." : message;
			if (baseMessage.IndexOf(activePath, StringComparison.Ordinal) >= 0)
			{
				return baseMessage;
			}
			return baseMessage + " Delete '" + activePath + "' to return to vanilla.";
		}

		private static ModSessionInfo CreateBlockedSessionSafe(
			string saveRoot,
			string profileName,
			ModProfileCreationMode? creationMode,
			ModResolutionResult resolution,
			bool hadCrashMarker,
			ModSessionBlockReason blockReason,
			string blockMessage,
			IReadOnlyList<string> warnings,
			IModLog log,
			Action<string> onSaveDirectorySettled)
		{
			try
			{
				return CreateBlockedSession(
					saveRoot,
					profileName,
					creationMode,
					resolution,
					hadCrashMarker,
					blockReason,
					blockMessage,
					warnings,
					log,
					onSaveDirectorySettled);
			}
			catch
			{
				string fallbackBlocked = ModLoaderRuntime.ResolveLastResortBlockedDirectory(saveRoot);
				try
				{
					onSaveDirectorySettled?.Invoke(fallbackBlocked);
				}
				catch
				{
				}
				return new ModSessionInfo(
					ModSessionKind.Blocked,
					saveRoot,
					fallbackBlocked,
					profileName,
					creationMode,
					null,
					Array.Empty<string>(),
					resolution,
					hadCrashMarker,
					blockReason,
					blockMessage,
					warnings);
			}
		}

		private static ModResolveOptions BuildResolveOptions(
			IReadOnlyCollection<string> enabledMods,
			IModLog log,
			SemVer? apiVersion,
			SemVer? gameVersion,
			string bundleTarget,
			bool? codeModsSupported)
		{
			if (gameVersion.HasValue || !string.IsNullOrEmpty(bundleTarget) || codeModsSupported.HasValue)
			{
				ModResolveOptions runtimeDefaults = ModResolveOptions.ForCurrentRuntime(enabledMods, apiVersion, log);
				return new ModResolveOptions(
					apiVersion ?? runtimeDefaults.ApiVersion,
					gameVersion ?? runtimeDefaults.GameVersion,
					string.IsNullOrEmpty(bundleTarget) ? runtimeDefaults.BundleTarget : bundleTarget,
					codeModsSupported ?? runtimeDefaults.CodeModsSupported,
					enabledMods,
					log);
			}
			return ModResolveOptions.ForCurrentRuntime(enabledMods, apiVersion, log);
		}

		private static bool TryFindFirstEnabledModFailure(
			IReadOnlyList<string> enabledMods,
			ModResolutionResult resolution,
			out string failureReason)
		{
			if (resolution.MissingEnabledIds.Count > 0)
			{
				failureReason = "Enabled mod '" + resolution.MissingEnabledIds[0] + "' is not installed.";
				return false;
			}

			var resolvedById = new Dictionary<string, ResolvedMod>(StringComparer.Ordinal);
			for (int index = 0; index < resolution.AllMods.Count; index++)
			{
				ResolvedMod resolved = resolution.AllMods[index];
				if (!resolvedById.ContainsKey(resolved.Id))
				{
					resolvedById.Add(resolved.Id, resolved);
				}
			}

			for (int index = 0; index < enabledMods.Count; index++)
			{
				string enabledId = enabledMods[index];
				if (!resolvedById.TryGetValue(enabledId, out ResolvedMod mod))
				{
					failureReason = "Enabled mod '" + enabledId + "' could not be resolved.";
					return false;
				}
				if (!mod.IsLoaded)
				{
					failureReason = "Mod '" + mod.Id + "' cannot be loaded: " + mod.DisableReason;
					return false;
				}
			}

			failureReason = null;
			return true;
		}

		private static ModSessionInfo CreateBlockedSession(
			string saveRoot,
			string profileName,
			ModProfileCreationMode? creationMode,
			ModResolutionResult resolution,
			bool hadCrashMarker,
			ModSessionBlockReason blockReason,
			string blockMessage,
			IReadOnlyList<string> warnings,
			IModLog log,
			Action<string> onSaveDirectorySettled)
		{
			if (!ModProfileStore.PrepareBlockedDirectory(
				saveRoot,
				clearExistingContents: true,
				out string blockedDirectory,
				out ModSessionBlockReason prepFailReason,
				out string prepError))
			{
				log.LogError(null, prepError);
				// Fall back to a non-empty scratch path inside profiles/.blocked if preparation
				// itself hit an error so vanilla and profile directories are still never selected.
				blockedDirectory = ModProfileStore.GetBlockedDirectory(saveRoot);
				if (blockReason == ModSessionBlockReason.None)
				{
					blockReason = prepFailReason;
					blockMessage = prepError;
				}
			}

			onSaveDirectorySettled?.Invoke(blockedDirectory);
			return new ModSessionInfo(
				ModSessionKind.Blocked,
				saveRoot,
				blockedDirectory,
				profileName,
				creationMode,
				null,
				Array.Empty<string>(),
				resolution,
				hadCrashMarker,
				blockReason,
				blockMessage,
				warnings);
		}
	}
}
