using System;
using System.Collections.Generic;
using System.IO;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Validates relative paths declared in mod manifests and checks that
	/// every directory and file component stays inside <c>mods/&lt;id&gt;/</c>
	/// without traversing symbolic links.
	/// </summary>
	public static class ModPathSafety
	{
		private const string DllExtension = ".dll";
		private const char SpaceChar = ' ';
		private const char DotChar = '.';
		private const string ForbiddenWindowsChars = "\"*<>?|";

		private static readonly HashSet<string> s_reservedWindowsNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"CON", "PRN", "AUX", "NUL",
			"COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
			"LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
		};

		// Note: Path checks here and in ModManifestParser are lstat-then-open;
		// L4/L5/C1 loaders must re-run TryResolveInsideMod right before opening
		// AssetBundles, localization files, or assemblies to minimize TOCTOU risk.
		// Symlink detection relies on FileAttributes.ReparsePoint, verified on
		// Unity 6.7 MonoBleedingEdge and pending IL2CPP-player verification in L2.

		/// <summary>
		/// Checks that <paramref name="relativePath" /> is a clean relative POSIX-style
		/// path with no rooted prefix, drive colon, backslash, control/illegal Windows
		/// characters, reserved device names, or <c>..</c> segments.
		/// </summary>
		public static bool TryValidateRelativePath(string relativePath, out string[] segments, out string error)
		{
			segments = Array.Empty<string>();
			if (string.IsNullOrWhiteSpace(relativePath))
			{
				error = "Relative path must not be empty.";
				return false;
			}
			if (relativePath.IndexOf('\0') >= 0)
			{
				error = "Relative path contains a NUL character.";
				return false;
			}
			if (relativePath.IndexOf('\\') >= 0)
			{
				error = "Relative path '" + relativePath + "' must use '/' separators instead of '\\'.";
				return false;
			}
			if (relativePath.IndexOf(':') >= 0 || IsRootedPathSafely(relativePath) || relativePath[0] == '/')
			{
				error = "Path '" + relativePath + "' must be relative to the mod folder.";
				return false;
			}
			if (relativePath[relativePath.Length - 1] == '/')
			{
				error = "Relative path '" + relativePath + "' must not end with '/'.";
				return false;
			}

			string[] parts = relativePath.Split('/');
			for (int index = 0; index < parts.Length; index++)
			{
				string segment = parts[index];
				if (string.IsNullOrEmpty(segment) || segment == "." || segment == "..")
				{
					error = "Relative path '" + relativePath + "' contains an invalid segment '" + segment + "'.";
					return false;
				}
				if (!TryValidateSegmentCharacters(relativePath, segment, out error))
				{
					return false;
				}
			}

			segments = parts;
			error = null;
			return true;
		}

		/// <summary>
		/// Checks that <paramref name="bundleName" /> is a single safe path segment
		/// (base name under <c>bundles/&lt;BuildTarget&gt;/</c>).
		/// </summary>
		public static bool TryValidateBundleName(string bundleName, out string error)
		{
			if (!TryValidateRelativePath(bundleName, out string[] segments, out error))
			{
				return false;
			}
			if (segments.Length != 1)
			{
				error = "Bundle name '" + bundleName + "' must be a single path segment without '/'.";
				return false;
			}
			return true;
		}

		/// <summary>
		/// Resolves <paramref name="relativePath" /> under <paramref name="modDirectoryPath" />,
		/// rejecting path traversal and any symbolic link along the mod root or any
		/// component inside it.
		/// </summary>
		public static bool TryResolveInsideMod(
			string modDirectoryPath,
			string relativePath,
			out string resolvedFullPath,
			out ModDisableReasonKind failureKind,
			out string error)
		{
			resolvedFullPath = null;
			if (string.IsNullOrWhiteSpace(modDirectoryPath))
			{
				failureKind = ModDisableReasonKind.InvalidPath;
				error = "Mod directory path must not be empty.";
				return false;
			}

			string modRootFullPath;
			try
			{
				modRootFullPath = Path.GetFullPath(TrimTrailingSeparators(modDirectoryPath));
			}
			catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
			{
				failureKind = ModDisableReasonKind.InvalidPath;
				error = "Invalid mod directory path '" + modDirectoryPath + "': " + ex.Message;
				return false;
			}

			if (!TryHasReparsePoint(modRootFullPath, out bool rootIsSymlink, out ModDisableReasonKind rootAttrKind, out string rootError))
			{
				failureKind = rootAttrKind;
				error = rootError;
				return false;
			}
			if (rootIsSymlink)
			{
				failureKind = ModDisableReasonKind.SymlinkNotAllowed;
				error = "Mod directory '" + modRootFullPath + "' must not be a symbolic link.";
				return false;
			}

			if (!TryValidateRelativePath(relativePath, out string[] segments, out string pathError))
			{
				failureKind = ModDisableReasonKind.InvalidPath;
				error = pathError;
				return false;
			}

			string current = modRootFullPath;
			for (int index = 0; index < segments.Length; index++)
			{
				try
				{
					current = Path.Combine(current, segments[index]);
				}
				catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException)
				{
					failureKind = ModDisableReasonKind.InvalidPath;
					error = "Invalid mod path '" + relativePath + "': " + ex.Message;
					return false;
				}

				if (!TryHasReparsePoint(current, out bool segmentIsSymlink, out ModDisableReasonKind segAttrKind, out string segmentError))
				{
					failureKind = segAttrKind;
					error = segmentError;
					return false;
				}
				if (segmentIsSymlink)
				{
					failureKind = ModDisableReasonKind.SymlinkNotAllowed;
					error = "Symbolic links are not allowed in mod path '" + relativePath + "'.";
					return false;
				}
			}

			string candidateFullPath;
			try
			{
				candidateFullPath = Path.GetFullPath(current);
			}
			catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
			{
				failureKind = ModDisableReasonKind.InvalidPath;
				error = "Invalid mod path '" + relativePath + "': " + ex.Message;
				return false;
			}

			string prefix = modRootFullPath.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
				? modRootFullPath
				: modRootFullPath + Path.DirectorySeparatorChar;
			if (!candidateFullPath.StartsWith(prefix, GetPathComparison()))
			{
				failureKind = ModDisableReasonKind.InvalidPath;
				error = "Path '" + relativePath + "' resolves outside the mod folder.";
				return false;
			}

			resolvedFullPath = candidateFullPath;
			failureKind = ModDisableReasonKind.None;
			error = null;
			return true;
		}

		internal static bool TryHasReparsePoint(
			string path,
			out bool isReparsePoint,
			out ModDisableReasonKind failureKind,
			out string error)
		{
			isReparsePoint = false;
			failureKind = ModDisableReasonKind.None;
			error = null;
			string trimmed = TrimTrailingSeparators(path);
			try
			{
				FileAttributes attributes = File.GetAttributes(trimmed);
				isReparsePoint = (attributes & FileAttributes.ReparsePoint) != 0;
				return true;
			}
			catch (FileNotFoundException)
			{
				return true;
			}
			catch (DirectoryNotFoundException)
			{
				return true;
			}
			catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
			{
				failureKind = ModDisableReasonKind.InvalidPath;
				error = "Invalid path '" + path + "': " + ex.Message;
				return false;
			}
			catch (UnauthorizedAccessException ex)
			{
				failureKind = ModDisableReasonKind.ManifestReadError;
				error = "Access denied inspecting '" + path + "': " + ex.Message;
				return false;
			}
			catch (IOException ex)
			{
				failureKind = ModDisableReasonKind.ManifestReadError;
				error = "I/O error inspecting '" + path + "': " + ex.Message;
				return false;
			}
		}

		internal static bool TryInspectModDirectoryTree(
			string modDirectoryPath,
			out bool hasDllFiles,
			out ModDisableReasonKind failureKind,
			out string error)
		{
			hasDllFiles = false;
			failureKind = ModDisableReasonKind.None;
			error = null;

			if (!TryHasReparsePoint(modDirectoryPath, out bool rootIsSymlink, out ModDisableReasonKind rootAttrKind, out string rootError))
			{
				failureKind = rootAttrKind;
				error = rootError;
				return false;
			}
			if (rootIsSymlink)
			{
				failureKind = ModDisableReasonKind.SymlinkNotAllowed;
				error = "Mod folder '" + Path.GetFileName(TrimTrailingSeparators(modDirectoryPath)) + "' must not be a symbolic link.";
				return false;
			}

			var pendingDirectories = new Queue<string>();
			pendingDirectories.Enqueue(TrimTrailingSeparators(modDirectoryPath));

			while (pendingDirectories.Count > 0)
			{
				string directory = pendingDirectories.Dequeue();
				string[] entries;
				try
				{
					entries = Directory.GetFileSystemEntries(directory);
				}
				catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
				{
					failureKind = ModDisableReasonKind.InvalidPath;
					error = "Invalid directory path '" + directory + "': " + ex.Message;
					return false;
				}
				catch (UnauthorizedAccessException ex)
				{
					failureKind = ModDisableReasonKind.ManifestReadError;
					error = "Access denied scanning '" + directory + "': " + ex.Message;
					return false;
				}
				catch (IOException ex)
				{
					failureKind = ModDisableReasonKind.ManifestReadError;
					error = "I/O error scanning '" + directory + "': " + ex.Message;
					return false;
				}

				Array.Sort(entries, StringComparer.Ordinal);
				for (int index = 0; index < entries.Length; index++)
				{
					string entry = entries[index];
					if (!TryHasReparsePoint(entry, out bool entryIsSymlink, out ModDisableReasonKind entryAttrKind, out string entryError))
					{
						failureKind = entryAttrKind;
						error = entryError;
						return false;
					}
					if (entryIsSymlink)
					{
						failureKind = ModDisableReasonKind.SymlinkNotAllowed;
						error = "Symbolic link is not allowed inside mod folder: '" + entry + "'.";
						return false;
					}

					FileAttributes attributes;
					try
					{
						attributes = File.GetAttributes(entry);
					}
					catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
					{
						failureKind = ModDisableReasonKind.InvalidPath;
						error = "Invalid path '" + entry + "': " + ex.Message;
						return false;
					}
					catch (UnauthorizedAccessException ex)
					{
						failureKind = ModDisableReasonKind.ManifestReadError;
						error = "Access denied inspecting '" + entry + "': " + ex.Message;
						return false;
					}
					catch (IOException ex)
					{
						failureKind = ModDisableReasonKind.ManifestReadError;
						error = "I/O error inspecting '" + entry + "': " + ex.Message;
						return false;
					}

					if ((attributes & FileAttributes.Directory) != 0)
					{
						pendingDirectories.Enqueue(entry);
					}
					else if (entry.EndsWith(DllExtension, StringComparison.OrdinalIgnoreCase))
					{
						hasDllFiles = true;
					}
				}
			}

			return true;
		}

		internal static string TrimTrailingSeparators(string path)
		{
			if (string.IsNullOrEmpty(path) || path.Length <= 1)
			{
				return path;
			}
			int end = path.Length;
			while (end > 1 && (path[end - 1] == Path.DirectorySeparatorChar || path[end - 1] == Path.AltDirectorySeparatorChar))
			{
				end--;
			}
			return end == path.Length ? path : path.Substring(0, end);
		}

		private static bool IsRootedPathSafely(string path)
		{
			try
			{
				return Path.IsPathRooted(path);
			}
			catch (ArgumentException)
			{
				return true;
			}
		}

		private static bool TryValidateSegmentCharacters(string fullRelativePath, string segment, out string error)
		{
			for (int index = 0; index < segment.Length; index++)
			{
				char ch = segment[index];
				if (char.IsControl(ch) || ForbiddenWindowsChars.IndexOf(ch) >= 0)
				{
					error = "Relative path '" + fullRelativePath + "' contains illegal character in segment '" + segment + "'.";
					return false;
				}
			}

			char lastChar = segment[segment.Length - 1];
			if (lastChar == DotChar || lastChar == SpaceChar)
			{
				error = "Relative path '" + fullRelativePath + "' segment '" + segment + "' must not end with '.' or space.";
				return false;
			}

			int dotIndex = segment.IndexOf(DotChar);
			string stem = dotIndex >= 0 ? segment.Substring(0, dotIndex) : segment;
			if (s_reservedWindowsNames.Contains(stem))
			{
				error = "Relative path '" + fullRelativePath + "' uses reserved device name '" + segment + "'.";
				return false;
			}

			error = null;
			return true;
		}

		private static StringComparison GetPathComparison()
		{
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
			return StringComparison.OrdinalIgnoreCase;
#else
			return StringComparison.Ordinal;
#endif
		}
	}
}
