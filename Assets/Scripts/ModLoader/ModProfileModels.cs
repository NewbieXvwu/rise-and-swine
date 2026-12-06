using System;
using System.Collections.Generic;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// High-level reason why a modded session was blocked into <c>profiles/.blocked/</c>.
	/// </summary>
	public enum ModSessionBlockReason
	{
		None = 0,
		SymlinkNotAllowed = 1,
		InvalidActiveProfile = 2,
		ActiveProfileFormatTooNew = 3,
		ProfileNotFound = 4,
		InvalidProfile = 5,
		ProfileFormatTooNew = 6,
		CrashMarkerPresent = 7,
		EnabledModInvalidOrDisabled = 8,
		StageOneValidationFailed = 9,
		StartupFailed = 10,
	}

	/// <summary>
	/// Parsed contents of <c>profiles/active.json</c>.
	/// </summary>
	public sealed class ModActiveProfileRecord
	{
		/// <summary>Format version supported for <c>profiles/active.json</c>.</summary>
		public const int SupportedFormat = 1;

		internal ModActiveProfileRecord(int format, string profileName, IReadOnlyList<string> warnings)
		{
			Format = format;
			ProfileName = profileName;
			Warnings = warnings ?? Array.Empty<string>();
		}

		/// <summary>File format version.</summary>
		public int Format { get; }

		/// <summary>Selected profile directory name under <c>profiles/</c>.</summary>
		public string ProfileName { get; }

		/// <summary>Non-fatal warnings such as unrecognized fields.</summary>
		public IReadOnlyList<string> Warnings { get; }
	}

	/// <summary>
	/// Result of checking and parsing <c>profiles/active.json</c>.
	/// </summary>
	public sealed class ModActiveProfileReadResult
	{
		private ModActiveProfileReadResult(
			bool exists,
			bool isSuccess,
			ModActiveProfileRecord record,
			ModSessionBlockReason blockReason,
			string errorMessage,
			IReadOnlyList<string> warnings)
		{
			Exists = exists;
			IsSuccess = isSuccess;
			Record = record;
			BlockReason = blockReason;
			ErrorMessage = errorMessage;
			Warnings = warnings ?? Array.Empty<string>();
		}

		/// <summary>True when <c>profiles/active.json</c> (or an invalid entry at its path) was found.</summary>
		public bool Exists { get; }

		/// <summary>True when <see cref="Exists" /> is true and parsing succeeded.</summary>
		public bool IsSuccess { get; }

		/// <summary>Parsed active-profile pointer when <see cref="IsSuccess" /> is true; otherwise null.</summary>
		public ModActiveProfileRecord Record { get; }

		/// <summary>Failure category when <see cref="Exists" /> is true and <see cref="IsSuccess" /> is false.</summary>
		public ModSessionBlockReason BlockReason { get; }

		/// <summary>Human-readable error reason on failure; otherwise null.</summary>
		public string ErrorMessage { get; }

		/// <summary>Non-fatal warnings.</summary>
		public IReadOnlyList<string> Warnings { get; }

		internal static ModActiveProfileReadResult Absent()
		{
			return new ModActiveProfileReadResult(false, false, null, ModSessionBlockReason.None, null, null);
		}

		internal static ModActiveProfileReadResult Success(ModActiveProfileRecord record)
		{
			return new ModActiveProfileReadResult(true, true, record, ModSessionBlockReason.None, null, record.Warnings);
		}

		internal static ModActiveProfileReadResult Failure(ModSessionBlockReason reason, string message, IReadOnlyList<string> warnings = null)
		{
			return new ModActiveProfileReadResult(true, false, null, reason, message, warnings);
		}
	}

	/// <summary>
	/// Parsed contents of <c>profiles/&lt;name&gt;/profile.json</c>.
	/// </summary>
	public sealed class ModProfileConfig
	{
		/// <summary>Format version supported for <c>profile.json</c>.</summary>
		public const int SupportedFormat = 1;

		/// <summary>Maximum allowed length for a profile directory name.</summary>
		public const int MaxProfileNameLength = 64;

		internal ModProfileConfig(
			int format,
			string name,
			string directoryPath,
			ModProfileCreationMode creationMode,
			string installId,
			IReadOnlyList<string> enabledMods,
			IReadOnlyDictionary<string, string> lastVersions,
			IReadOnlyList<string> warnings)
		{
			Format = format;
			Name = name;
			DirectoryPath = directoryPath;
			CreationMode = creationMode;
			InstallId = installId;
			EnabledMods = enabledMods ?? Array.Empty<string>();
			LastVersions = lastVersions ?? new Dictionary<string, string>(StringComparer.Ordinal);
			Warnings = warnings ?? Array.Empty<string>();
		}

		/// <summary>File format version.</summary>
		public int Format { get; }

		/// <summary>Profile folder name under <c>profiles/</c>.</summary>
		public string Name { get; }

		/// <summary>Full path to <c>profiles/&lt;name&gt;/</c>.</summary>
		public string DirectoryPath { get; }

		/// <summary>Whether the profile started blank or copied vanilla progress.</summary>
		public ModProfileCreationMode CreationMode { get; }

		/// <summary>Profile-local install ID persisted in <c>profile.json</c>, or null if omitted.</summary>
		public string InstallId { get; }

		/// <summary>Enabled mod IDs listed in this profile.</summary>
		public IReadOnlyList<string> EnabledMods { get; }

		/// <summary>Last recorded version string per mod ID.</summary>
		public IReadOnlyDictionary<string, string> LastVersions { get; }

		/// <summary>Non-fatal warnings such as unrecognized fields.</summary>
		public IReadOnlyList<string> Warnings { get; }
	}

	/// <summary>
	/// Result of inspecting and parsing <c>profiles/&lt;name&gt;/profile.json</c>.
	/// </summary>
	public sealed class ModProfileReadResult
	{
		private ModProfileReadResult(
			bool isSuccess,
			ModProfileConfig profile,
			bool hasCrashMarker,
			ModSessionBlockReason blockReason,
			string errorMessage,
			IReadOnlyList<string> warnings)
		{
			IsSuccess = isSuccess;
			Profile = profile;
			HasCrashMarker = hasCrashMarker;
			BlockReason = blockReason;
			ErrorMessage = errorMessage;
			Warnings = warnings ?? Array.Empty<string>();
		}

		/// <summary>True when the profile metadata is valid and no crash marker blocks startup.</summary>
		public bool IsSuccess { get; }

		/// <summary>Parsed profile metadata when readable; may be non-null even when <see cref="HasCrashMarker" /> is true.</summary>
		public ModProfileConfig Profile { get; }

		/// <summary>True when <c>loading.marker</c> was left behind by a previous startup.</summary>
		public bool HasCrashMarker { get; }

		/// <summary>Failure category when <see cref="IsSuccess" /> is false.</summary>
		public ModSessionBlockReason BlockReason { get; }

		/// <summary>Human-readable error reason when <see cref="IsSuccess" /> is false.</summary>
		public string ErrorMessage { get; }

		/// <summary>Non-fatal warnings.</summary>
		public IReadOnlyList<string> Warnings { get; }

		internal static ModProfileReadResult Success(ModProfileConfig profile)
		{
			return new ModProfileReadResult(true, profile, false, ModSessionBlockReason.None, null, profile.Warnings);
		}

		internal static ModProfileReadResult Failure(
			ModSessionBlockReason reason,
			string message,
			bool hasCrashMarker = false,
			ModProfileConfig profile = null,
			IReadOnlyList<string> warnings = null)
		{
			return new ModProfileReadResult(false, profile, hasCrashMarker, reason, message, warnings);
		}
	}

	/// <summary>
	/// Result of creating, activating, or updating a profile on disk.
	/// </summary>
	public sealed class ModProfileOperationResult
	{
		private ModProfileOperationResult(bool isSuccess, ModProfileConfig profile, string errorMessage)
		{
			IsSuccess = isSuccess;
			Profile = profile;
			ErrorMessage = errorMessage;
		}

		/// <summary>True when the operation completed cleanly.</summary>
		public bool IsSuccess { get; }

		/// <summary>Created profile metadata when applicable; otherwise null.</summary>
		public ModProfileConfig Profile { get; }

		/// <summary>Error message when <see cref="IsSuccess" /> is false.</summary>
		public string ErrorMessage { get; }

		internal static ModProfileOperationResult Success(ModProfileConfig profile = null)
		{
			return new ModProfileOperationResult(true, profile, null);
		}

		internal static ModProfileOperationResult Failure(string message)
		{
			return new ModProfileOperationResult(false, null, message);
		}
	}
}
