using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Diagnostic log sink used by mod discovery and resolution.
	/// </summary>
	public interface IModLog
	{
		/// <summary>Logs a non-fatal warning associated with <paramref name="modId" />.</summary>
		void LogWarning(string modId, string message);

		/// <summary>Logs an error associated with <paramref name="modId" />.</summary>
		void LogError(string modId, string message);
	}

	/// <summary>
	/// Default <see cref="IModLog" /> implementation forwarding to Unity's logger.
	/// </summary>
	public sealed class UnityModLog : IModLog
	{
		/// <summary>Shared default logger instance.</summary>
		public static readonly UnityModLog Default = new UnityModLog();

		private UnityModLog()
		{
		}

		/// <inheritdoc />
		public void LogWarning(string modId, string message)
		{
			Debug.LogWarning(FormatMessage(modId, message));
		}

		/// <inheritdoc />
		public void LogError(string modId, string message)
		{
			Debug.LogError(FormatMessage(modId, message));
		}

		private static string FormatMessage(string modId, string message)
		{
			return string.IsNullOrEmpty(modId)
				? "[ModLoader] " + message
				: "[ModLoader] " + modId + ": " + message;
		}
	}

	/// <summary>
	/// Result of scanning and validating one folder under <c>mods/</c>.
	/// </summary>
	public sealed class DiscoveredMod
	{
		internal DiscoveredMod(
			string id,
			string folderName,
			string directoryPath,
			string displayName,
			ModManifest manifest,
			bool hasDllFilesInDirectory,
			ModDisableReasonKind errorKind,
			string errorMessage,
			IReadOnlyList<string> warnings)
		{
			Id = id;
			FolderName = folderName;
			DirectoryPath = directoryPath;
			DisplayName = displayName;
			Manifest = manifest;
			HasDllFilesInDirectory = hasDllFilesInDirectory;
			ErrorKind = errorKind;
			ErrorMessage = errorMessage;
			Warnings = warnings ?? Array.Empty<string>();
		}

		/// <summary>
		/// Stable key for this discovered entry: the manifest ID when valid, or the
		/// folder name on scan/parse failures so an invalid manifest cannot collide
		/// with another mod's ID.
		/// </summary>
		public string Id { get; }

		/// <summary>Directory name directly under <c>mods/</c>.</summary>
		public string FolderName { get; }

		/// <summary>Full directory path on disk, or null for synthetic test entries.</summary>
		public string DirectoryPath { get; }

		/// <summary>Display name if available, otherwise null.</summary>
		public string DisplayName { get; }

		/// <summary>Validated manifest when discovery succeeded; otherwise null.</summary>
		public ModManifest Manifest { get; }

		/// <summary>True when manifest parsing and directory safety checks succeeded.</summary>
		public bool IsValid => Manifest != null && ErrorKind == ModDisableReasonKind.None;

		/// <summary>True when at least one <c>.dll</c> file was found anywhere in the mod folder.</summary>
		public bool HasDllFilesInDirectory { get; }

		/// <summary>
		/// True when the manifest declares <c>assemblies</c> or the mod directory
		/// contains any <c>.dll</c> file (even if <c>assemblies</c> is empty).
		/// </summary>
		public bool IsCodeMod => (Manifest != null && Manifest.DeclaresAssemblies) || HasDllFilesInDirectory;

		/// <summary>Scan or parse error kind when <see cref="IsValid" /> is false.</summary>
		public ModDisableReasonKind ErrorKind { get; }

		/// <summary>Human-readable scan or parse error when <see cref="IsValid" /> is false.</summary>
		public string ErrorMessage { get; }

		/// <summary>Non-fatal manifest or directory warnings.</summary>
		public IReadOnlyList<string> Warnings { get; }
	}

	/// <summary>
	/// Aggregated output of scanning a <c>mods/</c> directory.
	/// </summary>
	public sealed class ModDiscoveryResult
	{
		internal ModDiscoveryResult(string modsDirectory, IReadOnlyList<DiscoveredMod> mods)
		{
			ModsDirectory = modsDirectory;
			Mods = mods;
		}

		/// <summary>Scanned <c>mods/</c> root path.</summary>
		public string ModsDirectory { get; }

		/// <summary>All discovered mod entries sorted deterministically by folder name.</summary>
		public IReadOnlyList<DiscoveredMod> Mods { get; }
	}

	/// <summary>
	/// Scans <c>mods/*/mod.json</c>, validates manifests and relative path syntax, and
	/// rejects any symbolic links inside mod directories without creating files.
	/// </summary>
	public static class ModDiscovery
	{
		/// <summary>
		/// Scans <paramref name="modsDirectory" /> without creating any files or directories.
		/// </summary>
		public static ModDiscoveryResult Scan(string modsDirectory, IModLog log = null)
		{
			IModLog effectiveLog = log ?? UnityModLog.Default;

			if (string.IsNullOrWhiteSpace(modsDirectory) || !Directory.Exists(modsDirectory))
			{
				return new ModDiscoveryResult(modsDirectory, Array.Empty<DiscoveredMod>());
			}

			string[] rawEntries;
			try
			{
				rawEntries = Directory.GetFileSystemEntries(modsDirectory);
			}
			catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException)
			{
				effectiveLog.LogError(null, "Invalid mods directory path '" + modsDirectory + "': " + ex.Message);
				return new ModDiscoveryResult(modsDirectory, Array.Empty<DiscoveredMod>());
			}
			catch (UnauthorizedAccessException ex)
			{
				effectiveLog.LogError(null, "Access denied scanning mods directory '" + modsDirectory + "': " + ex.Message);
				return new ModDiscoveryResult(modsDirectory, Array.Empty<DiscoveredMod>());
			}
			catch (IOException ex)
			{
				effectiveLog.LogError(null, "I/O error scanning mods directory '" + modsDirectory + "': " + ex.Message);
				return new ModDiscoveryResult(modsDirectory, Array.Empty<DiscoveredMod>());
			}

			Array.Sort(rawEntries, (left, right) =>
				string.CompareOrdinal(Path.GetFileName(left), Path.GetFileName(right)));

			var discovered = new List<DiscoveredMod>();
			for (int index = 0; index < rawEntries.Length; index++)
			{
				string entryPath = rawEntries[index];
				string folderName = Path.GetFileName(entryPath);
				DiscoveredMod item = InspectModEntry(entryPath, folderName, effectiveLog);
				if (item != null)
				{
					discovered.Add(item);
				}
			}

			return new ModDiscoveryResult(modsDirectory, discovered);
		}

		private static DiscoveredMod InspectModEntry(string entryPath, string folderName, IModLog log)
		{
			if (!ModPathSafety.TryHasReparsePoint(entryPath, out bool entryIsSymlink, out ModDisableReasonKind entryAttrKind, out string attrError))
			{
				log.LogError(folderName, attrError);
				return FailedDiscovery(folderName, entryPath, null, false, entryAttrKind, attrError, null);
			}
			if (entryIsSymlink)
			{
				string symlinkError = "Mod entry '" + folderName + "' must not be a symbolic link.";
				log.LogError(folderName, symlinkError);
				return FailedDiscovery(folderName, entryPath, null, false, ModDisableReasonKind.SymlinkNotAllowed, symlinkError, null);
			}

			FileAttributes attributes;
			try
			{
				attributes = File.GetAttributes(entryPath);
			}
			catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException)
			{
				string error = "Invalid path '" + entryPath + "': " + ex.Message;
				log.LogError(folderName, error);
				return FailedDiscovery(folderName, entryPath, null, false, ModDisableReasonKind.InvalidPath, error, null);
			}
			catch (UnauthorizedAccessException ex)
			{
				string error = "Access denied inspecting '" + entryPath + "': " + ex.Message;
				log.LogError(folderName, error);
				return FailedDiscovery(folderName, entryPath, null, false, ModDisableReasonKind.ManifestReadError, error, null);
			}
			catch (IOException ex)
			{
				string error = "I/O error inspecting '" + entryPath + "': " + ex.Message;
				log.LogError(folderName, error);
				return FailedDiscovery(folderName, entryPath, null, false, ModDisableReasonKind.ManifestReadError, error, null);
			}

			if ((attributes & FileAttributes.Directory) == 0)
			{
				// Ignore stray files directly inside mods/ (for example .DS_Store).
				return null;
			}

			string manifestPath = Path.Combine(entryPath, ModManifest.ManifestFileName);
			if (!ModPathSafety.TryHasReparsePoint(manifestPath, out bool manifestIsSymlink, out ModDisableReasonKind manifestAttrKind, out string manifestAttrError))
			{
				log.LogError(folderName, manifestAttrError);
				return FailedDiscovery(folderName, entryPath, null, false, manifestAttrKind, manifestAttrError, null);
			}
			if (manifestIsSymlink)
			{
				string symlinkError = "Manifest file '" + manifestPath + "' must not be a symbolic link.";
				log.LogError(folderName, symlinkError);
				return FailedDiscovery(folderName, entryPath, null, false, ModDisableReasonKind.SymlinkNotAllowed, symlinkError, null);
			}

			if (Directory.Exists(manifestPath))
			{
				string dirError = "Expected manifest file at '" + manifestPath + "', found a directory.";
				log.LogError(folderName, dirError);
				return FailedDiscovery(folderName, entryPath, null, false, ModDisableReasonKind.ManifestReadError, dirError, null);
			}

			if (!File.Exists(manifestPath))
			{
				string missingMessage = BuildMissingManifestMessage(entryPath, folderName);
				log.LogError(folderName, missingMessage);
				return FailedDiscovery(folderName, entryPath, null, false, ModDisableReasonKind.ManifestReadError, missingMessage, null);
			}

			ModManifestParseResult parseResult = ModManifestParser.ParseFile(manifestPath, folderName);
			string logAttribution = parseResult.IsSuccess ? parseResult.Manifest.Id : folderName;
			for (int warnIndex = 0; warnIndex < parseResult.Warnings.Count; warnIndex++)
			{
				log.LogWarning(logAttribution, parseResult.Warnings[warnIndex]);
			}
			if (!parseResult.IsSuccess)
			{
				log.LogError(folderName, parseResult.ErrorMessage);
				return FailedDiscovery(
					folderName,
					entryPath,
					parseResult.DisplayName,
					false,
					parseResult.ErrorKind,
					parseResult.ErrorMessage,
					parseResult.Warnings);
			}

			ModManifest manifest = parseResult.Manifest;
			if (!ModPathSafety.TryInspectModDirectoryTree(
				entryPath,
				out bool hasDllFiles,
				out ModDisableReasonKind treeFailKind,
				out string treeError))
			{
				log.LogError(folderName, treeError);
				return FailedDiscovery(
					folderName,
					entryPath,
					manifest.Name,
					hasDllFiles,
					treeFailKind,
					treeError,
					parseResult.Warnings);
			}

			var warnings = new List<string>(parseResult.Warnings);
			if (hasDllFiles && !manifest.DeclaresAssemblies)
			{
				const string UndeclaredDllWarning = "Mod folder contains .dll file(s) while 'assemblies' is empty; treating it as a code mod.";
				warnings.Add(UndeclaredDllWarning);
				log.LogWarning(manifest.Id, UndeclaredDllWarning);
			}

			return new DiscoveredMod(
				manifest.Id,
				folderName,
				entryPath,
				manifest.Name,
				manifest,
				hasDllFiles,
				ModDisableReasonKind.None,
				null,
				warnings);
		}

		private static string BuildMissingManifestMessage(string modDirectoryPath, string folderName)
		{
			string nestedSubfolder = FindSingleNestedManifestFolder(modDirectoryPath);
			if (nestedSubfolder != null)
			{
				return "Missing '" + ModManifest.ManifestFileName + "' in '" + folderName
					+ "'; found one in '" + folderName + "/" + nestedSubfolder + "/' (was the mod extracted one folder too deep?).";
			}
			return "Missing '" + ModManifest.ManifestFileName + "' in folder '" + folderName + "'.";
		}

		private static string FindSingleNestedManifestFolder(string modDirectoryPath)
		{
			string[] entries;
			try
			{
				entries = Directory.GetFileSystemEntries(modDirectoryPath);
			}
			catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is UnauthorizedAccessException || ex is IOException)
			{
				return null;
			}

			Array.Sort(entries, StringComparer.Ordinal);
			string match = null;
			for (int index = 0; index < entries.Length; index++)
			{
				string entry = entries[index];
				if (!ModPathSafety.TryHasReparsePoint(entry, out bool entryIsSymlink, out _, out _) || entryIsSymlink)
				{
					continue;
				}
				if (!Directory.Exists(entry))
				{
					continue;
				}
				string nestedManifest = Path.Combine(entry, ModManifest.ManifestFileName);
				if (!ModPathSafety.TryHasReparsePoint(nestedManifest, out bool manifestIsSymlink, out _, out _) || manifestIsSymlink)
				{
					continue;
				}
				if (File.Exists(nestedManifest))
				{
					if (match != null)
					{
						return null;
					}
					match = Path.GetFileName(entry);
				}
			}
			return match;
		}

		private static DiscoveredMod FailedDiscovery(
			string folderName,
			string directoryPath,
			string displayName,
			bool hasDllFiles,
			ModDisableReasonKind errorKind,
			string errorMessage,
			IReadOnlyList<string> warnings)
		{
			return new DiscoveredMod(
				folderName,
				folderName,
				directoryPath,
				displayName,
				null,
				hasDllFiles,
				errorKind,
				errorMessage,
				warnings);
		}
	}
}
