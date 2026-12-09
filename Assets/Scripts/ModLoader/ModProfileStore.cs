using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Reads, validates, creates, and manages mod profiles, <c>active.json</c>,
	/// crash markers (<c>loading.marker</c>), and <c>profiles/.blocked/</c>.
	/// </summary>
	public static class ModProfileStore
	{
		/// <summary>Directory under <c>SaveRoot</c> containing mod profiles and <c>active.json</c>.</summary>
		public const string ProfilesDirectoryName = "profiles";

		/// <summary>Directory under <c>SaveRoot</c> containing installed mods.</summary>
		public const string ModsDirectoryName = "mods";

		/// <summary>Filename inside <c>profiles/</c> selecting the active profile.</summary>
		public const string ActiveProfileFileName = "active.json";

		/// <summary>Metadata filename inside <c>profiles/&lt;name&gt;/</c>.</summary>
		public const string ProfileFileName = "profile.json";

		/// <summary>Crash marker written when a profile loads and removed upon reaching the main menu.</summary>
		public const string CrashMarkerFileName = "loading.marker";

		/// <summary>Scratch save directory name used for blocked sessions and premature reads.</summary>
		public const string BlockedDirectoryName = ".blocked";

		private const string CreationModeBlank = "blank";
		private const string CreationModeCopyFromVanilla = "copyFromVanilla";
		private const string ContraptionsDirectoryName = "contraptions";
		private const string SettingsFileName = "Settings.xml";
		private const string ProgressFileName = "Progress.dat";
		private const string ProgressPlayerPrefix = "Progress_";
		private const string DatExtension = ".dat";
		private const string BakSuffix = ".bak";
		private const string Bak2Suffix = ".bak2";

		private static readonly string[] s_backupSuffixes =
		{
			string.Empty,
			BakSuffix,
			Bak2Suffix,
		};

		private static readonly HashSet<string> s_knownActiveFields = new HashSet<string>(StringComparer.Ordinal)
		{
			"format",
			"profile",
		};

		private static readonly HashSet<string> s_knownProfileFields = new HashSet<string>(StringComparer.Ordinal)
		{
			"format",
			"name",
			"creationMode",
			"installId",
			"enabledMods",
			"lastVersions",
		};

		/// <summary>Returns the <c>profiles/</c> path under <paramref name="saveRoot" />.</summary>
		public static string GetProfilesDirectory(string saveRoot)
		{
			return Path.Combine(saveRoot, ProfilesDirectoryName);
		}

		/// <summary>Returns the <c>mods/</c> path under <paramref name="saveRoot" />.</summary>
		public static string GetModsDirectory(string saveRoot)
		{
			return Path.Combine(saveRoot, ModsDirectoryName);
		}

		/// <summary>Returns the <c>profiles/active.json</c> path under <paramref name="saveRoot" />.</summary>
		public static string GetActiveProfilePath(string saveRoot)
		{
			return Path.Combine(GetProfilesDirectory(saveRoot), ActiveProfileFileName);
		}

		/// <summary>Returns the <c>profiles/&lt;profileName&gt;/</c> path under <paramref name="saveRoot" />.</summary>
		public static string GetProfileDirectory(string saveRoot, string profileName)
		{
			return Path.Combine(GetProfilesDirectory(saveRoot), profileName);
		}

		/// <summary>Returns the <c>profiles/.blocked/</c> path under <paramref name="saveRoot" />.</summary>
		public static string GetBlockedDirectory(string saveRoot)
		{
			return Path.Combine(GetProfilesDirectory(saveRoot), BlockedDirectoryName);
		}

		/// <summary>
		/// Validates that <paramref name="profileName" /> is a safe single-segment directory name
		/// that does not start with <c>.</c> or collide with <c>active.json</c>.
		/// </summary>
		public static bool TryValidateProfileName(string profileName, out string error)
		{
			if (string.IsNullOrWhiteSpace(profileName))
			{
				error = "Profile name must not be empty.";
				return false;
			}
			if (char.IsWhiteSpace(profileName[0]) || char.IsWhiteSpace(profileName[profileName.Length - 1]))
			{
				error = "Profile name '" + profileName + "' must not start or end with whitespace.";
				return false;
			}
			if (profileName.Length > ModProfileConfig.MaxProfileNameLength)
			{
				error = "Profile name '" + profileName + "' exceeds maximum length of "
					+ ModProfileConfig.MaxProfileNameLength + " characters.";
				return false;
			}
			if (profileName[0] == '.')
			{
				error = "Profile name '" + profileName + "' must not start with '.'.";
				return false;
			}
			if (string.Equals(profileName, ActiveProfileFileName, StringComparison.OrdinalIgnoreCase))
			{
				error = "Profile name '" + profileName + "' is reserved.";
				return false;
			}
			return ModPathSafety.TryValidateBundleName(profileName, out error);
		}

		/// <summary>
		/// Inspects and parses <c>profiles/active.json</c> without creating any files or directories.
		/// </summary>
		public static ModActiveProfileReadResult ReadActiveProfile(string saveRoot, IModLog log = null)
		{
			if (string.IsNullOrWhiteSpace(saveRoot))
			{
				return ModActiveProfileReadResult.Failure(
					ModSessionBlockReason.InvalidActiveProfile,
					"Save root path must not be empty.");
			}

			string profilesDir = GetProfilesDirectory(saveRoot);
			if (!ModPathSafety.TryHasReparsePoint(profilesDir, out bool profilesIsSymlink, out ModDisableReasonKind profilesAttrKind, out string profilesAttrError))
			{
				ModSessionBlockReason reason = profilesAttrKind == ModDisableReasonKind.SymlinkNotAllowed
					? ModSessionBlockReason.SymlinkNotAllowed
					: ModSessionBlockReason.InvalidActiveProfile;
				return ModActiveProfileReadResult.Failure(reason, profilesAttrError);
			}
			if (profilesIsSymlink)
			{
				return ModActiveProfileReadResult.Failure(
					ModSessionBlockReason.SymlinkNotAllowed,
					"Profiles directory '" + profilesDir + "' must not be a symbolic link.");
			}
			if (!Directory.Exists(profilesDir))
			{
				return ModActiveProfileReadResult.Absent();
			}

			string activePath = GetActiveProfilePath(saveRoot);
			if (!ModPathSafety.TryHasReparsePoint(activePath, out bool activeIsSymlink, out ModDisableReasonKind activeAttrKind, out string activeAttrError))
			{
				ModSessionBlockReason reason = activeAttrKind == ModDisableReasonKind.SymlinkNotAllowed
					? ModSessionBlockReason.SymlinkNotAllowed
					: ModSessionBlockReason.InvalidActiveProfile;
				return ModActiveProfileReadResult.Failure(reason, activeAttrError);
			}
			if (activeIsSymlink)
			{
				return ModActiveProfileReadResult.Failure(
					ModSessionBlockReason.SymlinkNotAllowed,
					"Active profile marker '" + activePath + "' must not be a symbolic link.");
			}
			if (Directory.Exists(activePath))
			{
				return ModActiveProfileReadResult.Failure(
					ModSessionBlockReason.InvalidActiveProfile,
					"Expected '" + activePath + "' to be a file, found a directory.");
			}
			if (!File.Exists(activePath))
			{
				return ModActiveProfileReadResult.Absent();
			}

			if (!ModJsonReader.TryReadBoundedUtf8File(
				activePath,
				ModManifest.MaxManifestBytes,
				"Active profile marker",
				out string jsonText,
				out ModJsonReadFailure readFailure,
				out string readError))
			{
				return ModActiveProfileReadResult.Failure(MapReadFailureForActive(readFailure), readError);
			}

			if (!ModJsonReader.TryParseBoundedObject(
				jsonText,
				ModManifest.MaxManifestBytes,
				ModManifest.MaxJsonDepth,
				"Active profile marker",
				out JObject root,
				out ModJsonReadFailure parseFailure,
				out string parseError))
			{
				return ModActiveProfileReadResult.Failure(MapReadFailureForActive(parseFailure), parseError);
			}

			IModLog effectiveLog = log ?? UnityModLog.Default;
			List<string> warnings = ModJsonReader.CollectUnknownFieldWarnings(root, s_knownActiveFields, "active profile");
			for (int index = 0; index < warnings.Count; index++)
			{
				effectiveLog.LogWarning(null, warnings[index]);
			}

			if (!ModJsonReader.TryReadFormatVersion(
				root,
				ModActiveProfileRecord.SupportedFormat,
				"Active profile",
				null,
				out int format,
				out bool isTooNew,
				out _,
				out string formatError))
			{
				ModSessionBlockReason reason = isTooNew
					? ModSessionBlockReason.ActiveProfileFormatTooNew
					: ModSessionBlockReason.InvalidActiveProfile;
				return ModActiveProfileReadResult.Failure(reason, formatError, warnings);
			}

			if (!root.TryGetValue("profile", StringComparison.Ordinal, out JToken profileToken)
				|| profileToken.Type != JTokenType.String)
			{
				return ModActiveProfileReadResult.Failure(
					ModSessionBlockReason.InvalidActiveProfile,
					"Active profile marker requires string field 'profile'.",
					warnings);
			}

			string profileName = (string)profileToken;
			if (!TryValidateProfileName(profileName, out string nameError))
			{
				return ModActiveProfileReadResult.Failure(
					ModSessionBlockReason.InvalidActiveProfile,
					"Invalid active profile name: " + nameError,
					warnings);
			}

			return ModActiveProfileReadResult.Success(new ModActiveProfileRecord(format, profileName, warnings));
		}

		/// <summary>
		/// Reads and validates <c>profiles/&lt;profileName&gt;/profile.json</c> and checks
		/// whether a leftover <c>loading.marker</c> crash marker is present.
		/// </summary>
		public static ModProfileReadResult ReadProfile(string saveRoot, string profileName, IModLog log = null)
		{
			if (!TryValidateProfileName(profileName, out string nameError))
			{
				return ModProfileReadResult.Failure(ModSessionBlockReason.InvalidProfile, nameError);
			}

			string profilesDir = GetProfilesDirectory(saveRoot);
			if (!ModPathSafety.TryHasReparsePoint(profilesDir, out bool profilesIsSymlink, out ModDisableReasonKind profilesKind, out string profilesAttrError))
			{
				return ModProfileReadResult.Failure(
					profilesKind == ModDisableReasonKind.SymlinkNotAllowed
						? ModSessionBlockReason.SymlinkNotAllowed
						: ModSessionBlockReason.InvalidProfile,
					profilesAttrError);
			}
			if (profilesIsSymlink)
			{
				return ModProfileReadResult.Failure(
					ModSessionBlockReason.SymlinkNotAllowed,
					"Profiles directory '" + profilesDir + "' must not be a symbolic link.");
			}

			string profileDir = GetProfileDirectory(saveRoot, profileName);
			if (!ModPathSafety.TryHasReparsePoint(profileDir, out bool dirIsSymlink, out ModDisableReasonKind dirKind, out string dirAttrError))
			{
				return ModProfileReadResult.Failure(
					dirKind == ModDisableReasonKind.SymlinkNotAllowed
						? ModSessionBlockReason.SymlinkNotAllowed
						: ModSessionBlockReason.InvalidProfile,
					dirAttrError);
			}
			if (dirIsSymlink)
			{
				return ModProfileReadResult.Failure(
					ModSessionBlockReason.SymlinkNotAllowed,
					"Profile directory '" + profileDir + "' must not be a symbolic link.");
			}
			if (!Directory.Exists(profileDir))
			{
				return ModProfileReadResult.Failure(
					ModSessionBlockReason.ProfileNotFound,
					"Mod profile '" + profileName + "' does not exist.");
			}

			string markerPath = Path.Combine(profileDir, CrashMarkerFileName);
			if (!ModPathSafety.TryHasReparsePoint(markerPath, out bool markerIsSymlink, out ModDisableReasonKind markerKind, out string markerAttrError))
			{
				return ModProfileReadResult.Failure(
					markerKind == ModDisableReasonKind.SymlinkNotAllowed
						? ModSessionBlockReason.SymlinkNotAllowed
						: ModSessionBlockReason.InvalidProfile,
					markerAttrError);
			}
			if (markerIsSymlink)
			{
				return ModProfileReadResult.Failure(
					ModSessionBlockReason.SymlinkNotAllowed,
					"Crash marker '" + markerPath + "' must not be a symbolic link.");
			}

			bool hasCrashMarker = File.Exists(markerPath) || Directory.Exists(markerPath);

			string profilePath = Path.Combine(profileDir, ProfileFileName);
			if (!ModPathSafety.TryHasReparsePoint(profilePath, out bool fileIsSymlink, out ModDisableReasonKind fileKind, out string fileAttrError))
			{
				return ModProfileReadResult.Failure(
					fileKind == ModDisableReasonKind.SymlinkNotAllowed
						? ModSessionBlockReason.SymlinkNotAllowed
						: ModSessionBlockReason.InvalidProfile,
					fileAttrError,
					hasCrashMarker);
			}
			if (fileIsSymlink)
			{
				return ModProfileReadResult.Failure(
					ModSessionBlockReason.SymlinkNotAllowed,
					"Profile metadata '" + profilePath + "' must not be a symbolic link.",
					hasCrashMarker);
			}
			if (!File.Exists(profilePath))
			{
				return ModProfileReadResult.Failure(
					ModSessionBlockReason.ProfileNotFound,
					"Profile metadata '" + profilePath + "' does not exist.",
					hasCrashMarker);
			}

			if (!ModJsonReader.TryReadBoundedUtf8File(
				profilePath,
				ModManifest.MaxManifestBytes,
				"Profile metadata",
				out string jsonText,
				out ModJsonReadFailure readFailure,
				out string readError))
			{
				return ModProfileReadResult.Failure(MapReadFailureForProfile(readFailure), readError, hasCrashMarker);
			}

			if (!ModJsonReader.TryParseBoundedObject(
				jsonText,
				ModManifest.MaxManifestBytes,
				ModManifest.MaxJsonDepth,
				"Profile metadata",
				out JObject root,
				out ModJsonReadFailure parseFailure,
				out string parseError))
			{
				return ModProfileReadResult.Failure(MapReadFailureForProfile(parseFailure), parseError, hasCrashMarker);
			}

			IModLog effectiveLog = log ?? UnityModLog.Default;
			List<string> warnings = ModJsonReader.CollectUnknownFieldWarnings(root, s_knownProfileFields, "profile");
			for (int index = 0; index < warnings.Count; index++)
			{
				effectiveLog.LogWarning(null, warnings[index]);
			}

			if (!ModJsonReader.TryReadFormatVersion(
				root,
				ModProfileConfig.SupportedFormat,
				"Profile",
				" for profile '" + profileName + "'",
				out int format,
				out bool isTooNew,
				out _,
				out string formatError))
			{
				ModSessionBlockReason reason = isTooNew
					? ModSessionBlockReason.ProfileFormatTooNew
					: ModSessionBlockReason.InvalidProfile;
				return ModProfileReadResult.Failure(reason, formatError, hasCrashMarker, null, warnings);
			}

			if (root.TryGetValue("name", StringComparison.Ordinal, out JToken nameToken))
			{
				if (nameToken.Type != JTokenType.String)
				{
					return ModProfileReadResult.Failure(
						ModSessionBlockReason.InvalidProfile,
						"Profile field 'name' must be a string.",
						hasCrashMarker,
						null,
						warnings);
				}
				string declaredName = (string)nameToken;
				if (!string.Equals(declaredName, profileName, StringComparison.Ordinal))
				{
					string mismatchWarning = "Profile metadata 'name' ('" + declaredName
						+ "') does not match folder name '" + profileName + "'.";
					warnings.Add(mismatchWarning);
					effectiveLog.LogWarning(null, mismatchWarning);
				}
			}

			ModProfileCreationMode creationMode = ModProfileCreationMode.Blank;
			if (root.TryGetValue("creationMode", StringComparison.Ordinal, out JToken modeToken))
			{
				if (modeToken.Type != JTokenType.String)
				{
					return ModProfileReadResult.Failure(
						ModSessionBlockReason.InvalidProfile,
						"Profile field 'creationMode' must be a string.",
						hasCrashMarker,
						null,
						warnings);
				}
				if (!TryParseCreationMode((string)modeToken, out creationMode))
				{
					return ModProfileReadResult.Failure(
						ModSessionBlockReason.InvalidProfile,
						"Unknown profile 'creationMode' value '" + (string)modeToken + "'.",
						hasCrashMarker,
						null,
						warnings);
				}
			}

			string installId = null;
			if (root.TryGetValue("installId", StringComparison.Ordinal, out JToken installIdToken))
			{
				if (installIdToken.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)installIdToken))
				{
					return ModProfileReadResult.Failure(
						ModSessionBlockReason.InvalidProfile,
						"Profile field 'installId' must be a non-empty string.",
						hasCrashMarker,
						null,
						warnings);
				}
				installId = (string)installIdToken;
			}

			if (!TryParseEnabledMods(root, out List<string> enabledMods, out string enabledError))
			{
				return ModProfileReadResult.Failure(
					ModSessionBlockReason.InvalidProfile,
					enabledError,
					hasCrashMarker,
					null,
					warnings);
			}

			if (!TryParseLastVersions(root, out Dictionary<string, string> lastVersions, out string versionsError))
			{
				return ModProfileReadResult.Failure(
					ModSessionBlockReason.InvalidProfile,
					versionsError,
					hasCrashMarker,
					null,
					warnings);
			}

			var config = new ModProfileConfig(
				format,
				profileName,
				profileDir,
				creationMode,
				installId,
				enabledMods,
				lastVersions,
				warnings);

			if (hasCrashMarker)
			{
				return ModProfileReadResult.Failure(
					ModSessionBlockReason.CrashMarkerPresent,
					"Profile '" + profileName + "' did not finish reaching the main menu on the previous startup. Delete '"
						+ markerPath + "' to retry, or delete '" + GetActiveProfilePath(saveRoot) + "' to return to vanilla.",
					true,
					config,
					warnings);
			}

			return ModProfileReadResult.Success(config);
		}

		/// <summary>
		/// Creates a new mod profile synchronously on the caller's thread. Both creation modes
		/// copy <c>Settings.xml</c> (and its <c>.bak</c>/<c>.bak2</c> backups) byte-for-byte;
		/// <see cref="ModProfileCreationMode.CopyFromVanilla" /> also copies <c>Progress.dat</c>,
		/// <c>Progress_*.dat</c>, their backups, <c>contraptions/</c>, and <paramref name="vanillaInstallId" />.
		/// </summary>
		public static ModProfileOperationResult CreateProfile(
			string saveRoot,
			string profileName,
			ModProfileCreationMode creationMode,
			string vanillaInstallId,
			IReadOnlyCollection<string> enabledModIds = null,
			IReadOnlyDictionary<string, string> lastVersions = null)
		{
			if (string.IsNullOrWhiteSpace(saveRoot))
			{
				return ModProfileOperationResult.Failure("Save root path must not be empty.");
			}
			if (!TryValidateProfileName(profileName, out string nameError))
			{
				return ModProfileOperationResult.Failure(nameError);
			}

			string profilesDir = GetProfilesDirectory(saveRoot);
			if (!ModPathSafety.TryHasReparsePoint(profilesDir, out bool profilesIsSymlink, out _, out string profilesAttrError))
			{
				return ModProfileOperationResult.Failure(profilesAttrError);
			}
			if (profilesIsSymlink)
			{
				return ModProfileOperationResult.Failure("Profiles directory '" + profilesDir + "' must not be a symbolic link.");
			}

			string profileDir = GetProfileDirectory(saveRoot, profileName);
			if (!ModPathSafety.TryHasReparsePoint(profileDir, out bool targetIsSymlink, out _, out string targetAttrError))
			{
				return ModProfileOperationResult.Failure(targetAttrError);
			}
			if (targetIsSymlink)
			{
				return ModProfileOperationResult.Failure("Profile path '" + profileDir + "' must not be a symbolic link.");
			}
			if (Directory.Exists(profileDir) || File.Exists(profileDir))
			{
				return ModProfileOperationResult.Failure("Mod profile '" + profileName + "' already exists.");
			}

			var normalizedEnabled = new List<string>();
			if (enabledModIds != null)
			{
				var seen = new HashSet<string>(StringComparer.Ordinal);
				foreach (string modId in enabledModIds)
				{
					if (string.IsNullOrWhiteSpace(modId))
					{
						return ModProfileOperationResult.Failure("Enabled mod IDs must not be empty.");
					}
					if (seen.Add(modId))
					{
						normalizedEnabled.Add(modId);
					}
				}
				normalizedEnabled.Sort(StringComparer.Ordinal);
			}

			var normalizedVersions = new Dictionary<string, string>(StringComparer.Ordinal);
			if (lastVersions != null)
			{
				foreach (KeyValuePair<string, string> entry in lastVersions)
				{
					if (string.IsNullOrWhiteSpace(entry.Key) || string.IsNullOrWhiteSpace(entry.Value))
					{
						return ModProfileOperationResult.Failure("Recorded mod versions must have non-empty ID and version.");
					}
					normalizedVersions[entry.Key] = entry.Value;
				}
			}

			string profileInstallId = creationMode == ModProfileCreationMode.CopyFromVanilla && !string.IsNullOrEmpty(vanillaInstallId)
				? vanillaInstallId
				: Guid.NewGuid().ToString("N");

			string stagingDir = Path.Combine(profilesDir, ".creating-" + Guid.NewGuid().ToString("N"));
			bool createdStaging = false;
			try
			{
				Directory.CreateDirectory(profilesDir);
				Directory.CreateDirectory(stagingDir);
				createdStaging = true;

				if (!TryCopyVanillaSaveFiles(saveRoot, stagingDir, creationMode, out string copyError))
				{
					CleanupDirectoryBestEffort(stagingDir);
					return ModProfileOperationResult.Failure(copyError);
				}

				var config = new ModProfileConfig(
					ModProfileConfig.SupportedFormat,
					profileName,
					profileDir,
					creationMode,
					profileInstallId,
					normalizedEnabled,
					normalizedVersions,
					Array.Empty<string>());

				ModJsonReader.WriteAtomicUtf8(
					Path.Combine(stagingDir, ProfileFileName),
					SerializeProfile(config));

				if (Directory.Exists(profileDir) || File.Exists(profileDir))
				{
					CleanupDirectoryBestEffort(stagingDir);
					return ModProfileOperationResult.Failure("Mod profile '" + profileName + "' already exists.");
				}

				Directory.Move(stagingDir, profileDir);
				return ModProfileOperationResult.Success(config);
			}
			catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is ArgumentException || ex is NotSupportedException)
			{
				if (createdStaging)
				{
					CleanupDirectoryBestEffort(stagingDir);
				}
				return ModProfileOperationResult.Failure("Failed to create profile '" + profileName + "': " + ex.Message);
			}
		}

		/// <summary>
		/// Sets <c>profiles/active.json</c> to point to <paramref name="profileName" />.
		/// </summary>
		public static ModProfileOperationResult SetActiveProfile(string saveRoot, string profileName)
		{
			if (string.IsNullOrWhiteSpace(saveRoot))
			{
				return ModProfileOperationResult.Failure("Save root path must not be empty.");
			}
			if (!TryValidateProfileName(profileName, out string nameError))
			{
				return ModProfileOperationResult.Failure(nameError);
			}

			string profilesDir = GetProfilesDirectory(saveRoot);
			if (!ModPathSafety.TryHasReparsePoint(profilesDir, out bool profilesIsSymlink, out _, out string profilesAttrError))
			{
				return ModProfileOperationResult.Failure(profilesAttrError);
			}
			if (profilesIsSymlink)
			{
				return ModProfileOperationResult.Failure("Profiles directory '" + profilesDir + "' must not be a symbolic link.");
			}

			string profileDir = GetProfileDirectory(saveRoot, profileName);
			string profileJson = Path.Combine(profileDir, ProfileFileName);
			if (!ModPathSafety.TryHasReparsePoint(profileDir, out bool dirIsSymlink, out _, out string dirAttrError))
			{
				return ModProfileOperationResult.Failure(dirAttrError);
			}
			if (dirIsSymlink)
			{
				return ModProfileOperationResult.Failure("Profile directory '" + profileDir + "' must not be a symbolic link.");
			}
			if (!ModPathSafety.TryHasReparsePoint(profileJson, out bool fileIsSymlink, out _, out string fileAttrError))
			{
				return ModProfileOperationResult.Failure(fileAttrError);
			}
			if (fileIsSymlink)
			{
				return ModProfileOperationResult.Failure("Profile metadata '" + profileJson + "' must not be a symbolic link.");
			}
			if (!Directory.Exists(profileDir) || !File.Exists(profileJson))
			{
				return ModProfileOperationResult.Failure("Mod profile '" + profileName + "' does not exist.");
			}

			string activePath = GetActiveProfilePath(saveRoot);
			if (!ModPathSafety.TryHasReparsePoint(activePath, out bool activeIsSymlink, out _, out string activeAttrError))
			{
				return ModProfileOperationResult.Failure(activeAttrError);
			}
			if (activeIsSymlink)
			{
				return ModProfileOperationResult.Failure("Active profile marker '" + activePath + "' must not be a symbolic link.");
			}

			try
			{
				var obj = new JObject
				{
					["format"] = ModActiveProfileRecord.SupportedFormat,
					["profile"] = profileName,
				};
				ModJsonReader.WriteAtomicUtf8(activePath, obj.ToString(Formatting.Indented) + "\n");
				return ModProfileOperationResult.Success();
			}
			catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is ArgumentException || ex is NotSupportedException)
			{
				return ModProfileOperationResult.Failure("Failed to write active profile marker: " + ex.Message);
			}
		}

		/// <summary>
		/// Deletes <c>profiles/active.json</c> so the next launch starts in vanilla mode.
		/// </summary>
		public static ModProfileOperationResult ClearActiveProfile(string saveRoot)
		{
			if (string.IsNullOrWhiteSpace(saveRoot))
			{
				return ModProfileOperationResult.Failure("Save root path must not be empty.");
			}
			string activePath = GetActiveProfilePath(saveRoot);
			if (!ModPathSafety.TryHasReparsePoint(activePath, out bool isSymlink, out _, out string attrError))
			{
				return ModProfileOperationResult.Failure(attrError);
			}
			if (isSymlink)
			{
				return ModProfileOperationResult.Failure("Active profile marker '" + activePath + "' must not be a symbolic link.");
			}
			try
			{
				if (File.Exists(activePath))
				{
					File.Delete(activePath);
				}
				return ModProfileOperationResult.Success();
			}
			catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
			{
				return ModProfileOperationResult.Failure("Failed to delete active profile marker: " + ex.Message);
			}
		}

		/// <summary>
		/// Writes <c>loading.marker</c> inside <paramref name="profileDirectory" />.
		/// </summary>
		public static bool TryWriteCrashMarker(string profileDirectory, out string error)
		{
			string markerPath = Path.Combine(profileDirectory, CrashMarkerFileName);
			if (!ModPathSafety.TryHasReparsePoint(markerPath, out bool isSymlink, out _, out string attrError))
			{
				error = attrError;
				return false;
			}
			if (isSymlink)
			{
				error = "Crash marker '" + markerPath + "' must not be a symbolic link.";
				return false;
			}
			try
			{
				ModJsonReader.WriteAtomicUtf8(markerPath, "{\"format\":1}\n");
				error = null;
				return true;
			}
			catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
			{
				error = "Failed to write crash marker '" + markerPath + "': " + ex.Message;
				return false;
			}
		}

		/// <summary>
		/// Deletes <c>loading.marker</c> inside <paramref name="profileDirectory" /> if present.
		/// </summary>
		public static bool TryClearCrashMarker(string profileDirectory, out string error)
		{
			if (string.IsNullOrWhiteSpace(profileDirectory))
			{
				error = null;
				return true;
			}
			string markerPath = Path.Combine(profileDirectory, CrashMarkerFileName);
			if (!ModPathSafety.TryHasReparsePoint(markerPath, out bool isSymlink, out _, out string attrError))
			{
				error = attrError;
				return false;
			}
			if (isSymlink)
			{
				error = "Crash marker '" + markerPath + "' must not be a symbolic link.";
				return false;
			}
			try
			{
				if (File.Exists(markerPath))
				{
					File.Delete(markerPath);
				}
				error = null;
				return true;
			}
			catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
			{
				error = "Failed to remove crash marker '" + markerPath + "': " + ex.Message;
				return false;
			}
		}

		/// <summary>
		/// Ensures <c>profile.json</c> records a non-empty <c>installId</c>, persisting
		/// <paramref name="fallbackInstallId" /> if missing.
		/// </summary>
		public static bool TryEnsureInstallId(
			string saveRoot,
			string profileName,
			string fallbackInstallId,
			out string installId,
			out string error)
		{
			installId = null;
			if (string.IsNullOrWhiteSpace(fallbackInstallId))
			{
				error = "Fallback install ID must not be empty.";
				return false;
			}
			ModProfileReadResult read = ReadProfile(saveRoot, profileName);
			if (read.Profile == null || (!read.IsSuccess && read.BlockReason != ModSessionBlockReason.CrashMarkerPresent))
			{
				error = read.ErrorMessage ?? ("Failed to read profile '" + profileName + "'.");
				return false;
			}
			if (!string.IsNullOrEmpty(read.Profile.InstallId))
			{
				installId = read.Profile.InstallId;
				error = null;
				return true;
			}

			var updated = new ModProfileConfig(
				read.Profile.Format,
				read.Profile.Name,
				read.Profile.DirectoryPath,
				read.Profile.CreationMode,
				fallbackInstallId,
				read.Profile.EnabledMods,
				read.Profile.LastVersions,
				read.Profile.Warnings);
			try
			{
				ModJsonReader.WriteAtomicUtf8(
					Path.Combine(read.Profile.DirectoryPath, ProfileFileName),
					SerializeProfile(updated));
				installId = fallbackInstallId;
				error = null;
				return true;
			}
			catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is ArgumentException || ex is NotSupportedException)
			{
				error = "Failed to update installId in profile '" + profileName + "': " + ex.Message;
				return false;
			}
		}

		/// <summary>
		/// Replaces the enabled mod IDs in <c>profile.json</c>, keeping every other field.
		/// The IDs are written sorted and without duplicates; the load order comes from
		/// the manifests, never from this list. Takes effect at the next start.
		/// </summary>
		public static ModProfileOperationResult SetEnabledMods(
			string saveRoot,
			string profileName,
			IReadOnlyCollection<string> enabledModIds)
		{
			if (enabledModIds == null)
			{
				return ModProfileOperationResult.Failure("Enabled mod IDs must not be null.");
			}
			var ids = new SortedSet<string>(StringComparer.Ordinal);
			foreach (string id in enabledModIds)
			{
				if (!ModManifestParser.IsValidIdSyntax(id))
				{
					return ModProfileOperationResult.Failure("'" + id + "' is not a valid mod ID.");
				}
				ids.Add(id);
			}
			ModProfileReadResult read = ReadProfile(saveRoot, profileName);
			// A leftover crash marker does not stop the player from changing the mods.
			if (read.Profile == null || (!read.IsSuccess && read.BlockReason != ModSessionBlockReason.CrashMarkerPresent))
			{
				return ModProfileOperationResult.Failure(read.ErrorMessage ?? ("Failed to read profile '" + profileName + "'."));
			}

			var updated = new ModProfileConfig(
				read.Profile.Format,
				read.Profile.Name,
				read.Profile.DirectoryPath,
				read.Profile.CreationMode,
				read.Profile.InstallId,
				new List<string>(ids),
				read.Profile.LastVersions,
				read.Profile.Warnings);
			try
			{
				ModJsonReader.WriteAtomicUtf8(
					Path.Combine(read.Profile.DirectoryPath, ProfileFileName),
					SerializeProfile(updated));
				return ModProfileOperationResult.Success(updated);
			}
			catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is ArgumentException || ex is NotSupportedException)
			{
				return ModProfileOperationResult.Failure("Failed to update the enabled mods of profile '" + profileName + "': " + ex.Message);
			}
		}

		/// <summary>
		/// Empties and recreates <c>profiles/.blocked/</c> under <paramref name="saveRoot" />.
		/// </summary>
		public static bool PrepareBlockedDirectory(
			string saveRoot,
			bool clearExistingContents,
			out string blockedDirectory,
			out ModSessionBlockReason failReason,
			out string error)
		{
			blockedDirectory = GetBlockedDirectory(saveRoot);
			failReason = ModSessionBlockReason.None;
			error = null;

			string profilesDir = GetProfilesDirectory(saveRoot);
			if (!ModPathSafety.TryHasReparsePoint(profilesDir, out bool profilesIsSymlink, out ModDisableReasonKind profilesAttrKind, out string profilesAttrError))
			{
				failReason = profilesAttrKind == ModDisableReasonKind.SymlinkNotAllowed
					? ModSessionBlockReason.SymlinkNotAllowed
					: ModSessionBlockReason.InvalidProfile;
				error = profilesAttrError;
				return false;
			}
			if (profilesIsSymlink)
			{
				failReason = ModSessionBlockReason.SymlinkNotAllowed;
				error = "Profiles directory '" + profilesDir + "' must not be a symbolic link.";
				return false;
			}

			if (!ModPathSafety.TryHasReparsePoint(blockedDirectory, out bool blockedIsSymlink, out ModDisableReasonKind blockedAttrKind, out string blockedAttrError))
			{
				failReason = blockedAttrKind == ModDisableReasonKind.SymlinkNotAllowed
					? ModSessionBlockReason.SymlinkNotAllowed
					: ModSessionBlockReason.InvalidProfile;
				error = blockedAttrError;
				return false;
			}
			if (blockedIsSymlink)
			{
				failReason = ModSessionBlockReason.SymlinkNotAllowed;
				error = "Blocked scratch directory '" + blockedDirectory + "' must not be a symbolic link.";
				return false;
			}

			try
			{
				if (clearExistingContents)
				{
					if (File.Exists(blockedDirectory))
					{
						File.Delete(blockedDirectory);
					}
					else if (Directory.Exists(blockedDirectory))
					{
						Directory.Delete(blockedDirectory, recursive: true);
					}
				}
				Directory.CreateDirectory(blockedDirectory);
				return true;
			}
			catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is ArgumentException || ex is NotSupportedException)
			{
				failReason = ModSessionBlockReason.InvalidProfile;
				error = "Failed to prepare blocked scratch directory '" + blockedDirectory + "': " + ex.Message;
				return false;
			}
		}

		private static bool TryCopyVanillaSaveFiles(
			string saveRoot,
			string profileDir,
			ModProfileCreationMode creationMode,
			out string error)
		{
			error = null;
			if (!Directory.Exists(saveRoot))
			{
				return true;
			}

			for (int suffixIndex = 0; suffixIndex < s_backupSuffixes.Length; suffixIndex++)
			{
				string settingsName = SettingsFileName + s_backupSuffixes[suffixIndex];
				if (!TryCopyOptionalFile(
					Path.Combine(saveRoot, settingsName),
					Path.Combine(profileDir, settingsName),
					out error))
				{
					return false;
				}
			}

			if (creationMode != ModProfileCreationMode.CopyFromVanilla)
			{
				return true;
			}

			string[] rootFiles = Directory.GetFiles(saveRoot);
			Array.Sort(rootFiles, StringComparer.Ordinal);
			for (int index = 0; index < rootFiles.Length; index++)
			{
				string sourcePath = rootFiles[index];
				string fileName = Path.GetFileName(sourcePath);
				if (!IsVanillaProgressFileName(fileName))
				{
					continue;
				}
				if (!TryCopyOptionalFile(sourcePath, Path.Combine(profileDir, fileName), out error))
				{
					return false;
				}
			}

			string sourceContraptions = Path.Combine(saveRoot, ContraptionsDirectoryName);
			if (!ModPathSafety.TryHasReparsePoint(sourceContraptions, out bool contraptionsIsSymlink, out _, out string attrError))
			{
				error = attrError;
				return false;
			}
			if (contraptionsIsSymlink)
			{
				error = "Contraptions directory '" + sourceContraptions + "' must not be a symbolic link.";
				return false;
			}
			if (Directory.Exists(sourceContraptions))
			{
				string destContraptions = Path.Combine(profileDir, ContraptionsDirectoryName);
				if (!TryCopyDirectoryRecursive(sourceContraptions, destContraptions, out error))
				{
					return false;
				}
			}

			return true;
		}

		private static bool TryCopyOptionalFile(string sourcePath, string destinationPath, out string error)
		{
			error = null;
			if (!ModPathSafety.TryHasReparsePoint(sourcePath, out bool isSymlink, out _, out string attrError))
			{
				error = attrError;
				return false;
			}
			if (isSymlink)
			{
				error = "Vanilla save file '" + sourcePath + "' must not be a symbolic link.";
				return false;
			}
			if (!File.Exists(sourcePath))
			{
				return true;
			}
			File.Copy(sourcePath, destinationPath, overwrite: false);
			return true;
		}

		private static bool TryCopyDirectoryRecursive(string sourceDir, string destinationDir, out string error)
		{
			error = null;
			Directory.CreateDirectory(destinationDir);

			string[] entries = Directory.GetFileSystemEntries(sourceDir);
			Array.Sort(entries, StringComparer.Ordinal);
			for (int index = 0; index < entries.Length; index++)
			{
				string entry = entries[index];
				if (!ModPathSafety.TryHasReparsePoint(entry, out bool isSymlink, out _, out string attrError))
				{
					error = attrError;
					return false;
				}
				if (isSymlink)
				{
					error = "Symbolic link is not allowed in copied save folder: '" + entry + "'.";
					return false;
				}

				string name = Path.GetFileName(entry);
				string destinationEntry = Path.Combine(destinationDir, name);
				if (Directory.Exists(entry))
				{
					if (!TryCopyDirectoryRecursive(entry, destinationEntry, out error))
					{
						return false;
					}
				}
				else if (File.Exists(entry))
				{
					File.Copy(entry, destinationEntry, overwrite: false);
				}
			}

			return true;
		}

		private static bool IsVanillaProgressFileName(string fileName)
		{
			for (int suffixIndex = 0; suffixIndex < s_backupSuffixes.Length; suffixIndex++)
			{
				string suffix = s_backupSuffixes[suffixIndex];
				if (string.Equals(fileName, ProgressFileName + suffix, StringComparison.Ordinal))
				{
					return true;
				}
				string playerTail = DatExtension + suffix;
				if (fileName.StartsWith(ProgressPlayerPrefix, StringComparison.Ordinal)
					&& fileName.EndsWith(playerTail, StringComparison.Ordinal)
					&& fileName.Length > ProgressPlayerPrefix.Length + playerTail.Length)
				{
					return true;
				}
			}
			return false;
		}

		private static string SerializeProfile(ModProfileConfig config)
		{
			var enabledArray = new JArray();
			for (int index = 0; index < config.EnabledMods.Count; index++)
			{
				enabledArray.Add(config.EnabledMods[index]);
			}

			var versionKeys = new List<string>(config.LastVersions.Keys);
			versionKeys.Sort(StringComparer.Ordinal);
			var versionsObject = new JObject();
			for (int index = 0; index < versionKeys.Count; index++)
			{
				string key = versionKeys[index];
				versionsObject[key] = config.LastVersions[key];
			}

			var root = new JObject
			{
				["format"] = config.Format,
				["name"] = config.Name,
				["creationMode"] = config.CreationMode == ModProfileCreationMode.CopyFromVanilla
					? CreationModeCopyFromVanilla
					: CreationModeBlank,
				["installId"] = config.InstallId,
				["enabledMods"] = enabledArray,
				["lastVersions"] = versionsObject,
			};
			return root.ToString(Formatting.Indented) + "\n";
		}

		private static bool TryParseCreationMode(string value, out ModProfileCreationMode mode)
		{
			if (string.Equals(value, CreationModeBlank, StringComparison.Ordinal))
			{
				mode = ModProfileCreationMode.Blank;
				return true;
			}
			if (string.Equals(value, CreationModeCopyFromVanilla, StringComparison.Ordinal))
			{
				mode = ModProfileCreationMode.CopyFromVanilla;
				return true;
			}
			mode = ModProfileCreationMode.Blank;
			return false;
		}

		private static bool TryParseEnabledMods(JObject root, out List<string> enabledMods, out string error)
		{
			enabledMods = new List<string>();
			error = null;
			if (!root.TryGetValue("enabledMods", StringComparison.Ordinal, out JToken token))
			{
				return true;
			}
			if (token.Type != JTokenType.Array)
			{
				error = "Profile field 'enabledMods' must be an array of mod IDs.";
				return false;
			}

			var array = (JArray)token;
			var seen = new HashSet<string>(StringComparer.Ordinal);
			for (int index = 0; index < array.Count; index++)
			{
				if (array[index].Type != JTokenType.String)
				{
					error = "All entries in profile field 'enabledMods' must be strings.";
					return false;
				}
				string id = (string)array[index];
				if (string.IsNullOrWhiteSpace(id))
				{
					error = "Profile field 'enabledMods' must not contain empty mod IDs.";
					return false;
				}
				if (seen.Add(id))
				{
					enabledMods.Add(id);
				}
			}
			return true;
		}

		private static bool TryParseLastVersions(
			JObject root,
			out Dictionary<string, string> lastVersions,
			out string error)
		{
			lastVersions = new Dictionary<string, string>(StringComparer.Ordinal);
			error = null;
			if (!root.TryGetValue("lastVersions", StringComparison.Ordinal, out JToken token))
			{
				return true;
			}
			if (token.Type != JTokenType.Object)
			{
				error = "Profile field 'lastVersions' must be an object mapping mod IDs to version strings.";
				return false;
			}

			var obj = (JObject)token;
			foreach (JProperty property in obj.Properties())
			{
				if (property.Value.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)property.Value))
				{
					error = "Profile field 'lastVersions' entry '" + property.Name + "' must be a non-empty string.";
					return false;
				}
				lastVersions[property.Name] = (string)property.Value;
			}
			return true;
		}

		private static ModSessionBlockReason MapReadFailureForActive(ModJsonReadFailure failure)
		{
			return failure == ModJsonReadFailure.SymlinkNotAllowed
				? ModSessionBlockReason.SymlinkNotAllowed
				: ModSessionBlockReason.InvalidActiveProfile;
		}

		private static ModSessionBlockReason MapReadFailureForProfile(ModJsonReadFailure failure)
		{
			return failure == ModJsonReadFailure.SymlinkNotAllowed
				? ModSessionBlockReason.SymlinkNotAllowed
				: ModSessionBlockReason.InvalidProfile;
		}

		private static void CleanupDirectoryBestEffort(string directory)
		{
			try
			{
				if (Directory.Exists(directory))
				{
					Directory.Delete(directory, recursive: true);
				}
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		}
	}
}
