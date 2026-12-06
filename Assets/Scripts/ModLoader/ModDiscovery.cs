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
			IReadOnlyList<string> warnings,
			IReadOnlyList<string> resolvedBundlePaths,
			IReadOnlyList<string> resolvedAssemblyPaths)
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
			ResolvedBundlePaths = resolvedBundlePaths ?? Array.Empty<string>();
			ResolvedAssemblyPaths = resolvedAssemblyPaths ?? Array.Empty<string>();
		}

		/// <summary>Mod ID (manifest ID when valid, or folder name / peeked ID fallback).</summary>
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

		/// <summary>Resolved bundle paths for the scan target when <see cref="IsValid" /> is true.</summary>
		public IReadOnlyList<string> ResolvedBundlePaths { get; }

		/// <summary>Resolved assembly paths when <see cref="IsValid" /> is true.</summary>
		public IReadOnlyList<string> ResolvedAssemblyPaths { get; }
	}

	/// <summary>
	/// Aggregated output of scanning a <c>mods/</c> directory.
	/// </summary>
	public sealed class ModDiscoveryResult
	{
		internal ModDiscoveryResult(string modsDirectory, string bundleTarget, IReadOnlyList<DiscoveredMod> mods)
		{
			ModsDirectory = modsDirectory;
			BundleTarget = bundleTarget;
			Mods = mods;
		}

		/// <summary>Scanned <c>mods/</c> root path.</summary>
		public string ModsDirectory { get; }

		/// <summary>BuildTarget folder name checked during discovery.</summary>
		public string BundleTarget { get; }

		/// <summary>All discovered mod entries sorted deterministically by folder name.</summary>
		public IReadOnlyList<DiscoveredMod> Mods { get; }
	}

	/// <summary>
	/// Scans <c>mods/*/mod.json</c>, validates manifests and relative paths, and
	/// rejects any symbolic links inside mod directories without creating files.
	/// </summary>
	public static class ModDiscovery
	{
		/// <summary>
		/// Scans <paramref name="modsDirectory" /> without creating any files or directories.
		/// </summary>
		public static ModDiscoveryResult Scan(
			string modsDirectory,
			string bundleTarget = null,
			IModLog log = null)
		{
			string effectiveTarget = string.IsNullOrEmpty(bundleTarget)
				? ModLoaderCapabilities.CurrentBundleTarget
				: bundleTarget;
			IModLog effectiveLog = log ?? UnityModLog.Default;

			if (string.IsNullOrWhiteSpace(modsDirectory) || !Directory.Exists(modsDirectory))
			{
				return new ModDiscoveryResult(modsDirectory, effectiveTarget, Array.Empty<DiscoveredMod>());
			}

			string[] rawEntries;
			try
			{
				rawEntries = Directory.GetFileSystemEntries(modsDirectory);
			}
			catch (UnauthorizedAccessException ex)
			{
				effectiveLog.LogError(null, "Access denied scanning mods directory '" + modsDirectory + "': " + ex.Message);
				return new ModDiscoveryResult(modsDirectory, effectiveTarget, Array.Empty<DiscoveredMod>());
			}
			catch (IOException ex)
			{
				effectiveLog.LogError(null, "I/O error scanning mods directory '" + modsDirectory + "': " + ex.Message);
				return new ModDiscoveryResult(modsDirectory, effectiveTarget, Array.Empty<DiscoveredMod>());
			}

			Array.Sort(rawEntries, (left, right) =>
				string.CompareOrdinal(Path.GetFileName(left), Path.GetFileName(right)));

			var discovered = new List<DiscoveredMod>();
			for (int index = 0; index < rawEntries.Length; index++)
			{
				string entryPath = rawEntries[index];
				string folderName = Path.GetFileName(entryPath);
				DiscoveredMod item = InspectModEntry(entryPath, folderName, effectiveTarget, effectiveLog);
				if (item != null)
				{
					discovered.Add(item);
				}
			}

			return new ModDiscoveryResult(modsDirectory, effectiveTarget, discovered);
		}

		private static DiscoveredMod InspectModEntry(
			string entryPath,
			string folderName,
			string bundleTarget,
			IModLog log)
		{
			if (!ModPathSafety.TryHasReparsePoint(entryPath, out bool entryIsSymlink, out string attrError))
			{
				log.LogError(folderName, attrError);
				return FailedDiscovery(folderName, folderName, entryPath, null, false, ModDisableReasonKind.ManifestReadError, attrError, null);
			}
			if (entryIsSymlink)
			{
				string symlinkError = "Mod entry '" + folderName + "' must not be a symbolic link.";
				log.LogError(folderName, symlinkError);
				return FailedDiscovery(folderName, folderName, entryPath, null, false, ModDisableReasonKind.SymlinkNotAllowed, symlinkError, null);
			}

			FileAttributes attributes;
			try
			{
				attributes = File.GetAttributes(entryPath);
			}
			catch (UnauthorizedAccessException ex)
			{
				string error = "Access denied inspecting '" + entryPath + "': " + ex.Message;
				log.LogError(folderName, error);
				return FailedDiscovery(folderName, folderName, entryPath, null, false, ModDisableReasonKind.ManifestReadError, error, null);
			}
			catch (IOException ex)
			{
				string error = "I/O error inspecting '" + entryPath + "': " + ex.Message;
				log.LogError(folderName, error);
				return FailedDiscovery(folderName, folderName, entryPath, null, false, ModDisableReasonKind.ManifestReadError, error, null);
			}

			if ((attributes & FileAttributes.Directory) == 0)
			{
				// Ignore stray files directly inside mods/ (for example .DS_Store).
				return null;
			}

			string manifestPath = Path.Combine(entryPath, ModManifest.ManifestFileName);
			if (!ModPathSafety.TryHasReparsePoint(manifestPath, out bool manifestIsSymlink, out string manifestAttrError))
			{
				log.LogError(folderName, manifestAttrError);
				return FailedDiscovery(folderName, folderName, entryPath, null, false, ModDisableReasonKind.ManifestReadError, manifestAttrError, null);
			}
			if (manifestIsSymlink)
			{
				string symlinkError = "Manifest file '" + manifestPath + "' must not be a symbolic link.";
				log.LogError(folderName, symlinkError);
				return FailedDiscovery(folderName, folderName, entryPath, null, false, ModDisableReasonKind.SymlinkNotAllowed, symlinkError, null);
			}

			if (Directory.Exists(manifestPath))
			{
				string dirError = "Expected manifest file at '" + manifestPath + "', found a directory.";
				log.LogError(folderName, dirError);
				return FailedDiscovery(folderName, folderName, entryPath, null, false, ModDisableReasonKind.ManifestReadError, dirError, null);
			}

			if (!File.Exists(manifestPath))
			{
				// Subdirectories without a mod.json are not treated as mods.
				return null;
			}

			ModManifestParseResult parseResult = ModManifestParser.ParseFile(manifestPath, folderName);
			for (int warnIndex = 0; warnIndex < parseResult.Warnings.Count; warnIndex++)
			{
				log.LogWarning(parseResult.ModId, parseResult.Warnings[warnIndex]);
			}
			if (!parseResult.IsSuccess)
			{
				log.LogError(parseResult.ModId, parseResult.ErrorMessage);
				return FailedDiscovery(
					parseResult.ModId,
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
				log.LogError(manifest.Id, treeError);
				return FailedDiscovery(
					manifest.Id,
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

			var bundlePaths = new List<string>(manifest.Bundles.Count);
			for (int bundleIndex = 0; bundleIndex < manifest.Bundles.Count; bundleIndex++)
			{
				string relativeBundlePath = "bundles/" + bundleTarget + "/" + manifest.Bundles[bundleIndex];
				if (!ModPathSafety.TryResolveInsideMod(
					entryPath,
					relativeBundlePath,
					out string resolvedBundlePath,
					out ModDisableReasonKind pathFailKind,
					out string pathError))
				{
					log.LogError(manifest.Id, pathError);
					return FailedDiscovery(
						manifest.Id,
						folderName,
						entryPath,
						manifest.Name,
						hasDllFiles,
						pathFailKind,
						pathError,
						warnings);
				}
				bundlePaths.Add(resolvedBundlePath);
			}

			var assemblyPaths = new List<string>(manifest.Assemblies.Count);
			for (int asmIndex = 0; asmIndex < manifest.Assemblies.Count; asmIndex++)
			{
				string relativeAssemblyPath = manifest.Assemblies[asmIndex];
				if (!ModPathSafety.TryResolveInsideMod(
					entryPath,
					relativeAssemblyPath,
					out string resolvedAssemblyPath,
					out ModDisableReasonKind pathFailKind,
					out string pathError))
				{
					log.LogError(manifest.Id, pathError);
					return FailedDiscovery(
						manifest.Id,
						folderName,
						entryPath,
						manifest.Name,
						hasDllFiles,
						pathFailKind,
						pathError,
						warnings);
				}
				assemblyPaths.Add(resolvedAssemblyPath);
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
				warnings,
				bundlePaths,
				assemblyPaths);
		}

		private static DiscoveredMod FailedDiscovery(
			string id,
			string folderName,
			string directoryPath,
			string displayName,
			bool hasDllFiles,
			ModDisableReasonKind errorKind,
			string errorMessage,
			IReadOnlyList<string> warnings)
		{
			return new DiscoveredMod(
				id,
				folderName,
				directoryPath,
				displayName,
				null,
				hasDllFiles,
				errorKind,
				errorMessage,
				warnings,
				Array.Empty<string>(),
				Array.Empty<string>());
		}
	}
}
