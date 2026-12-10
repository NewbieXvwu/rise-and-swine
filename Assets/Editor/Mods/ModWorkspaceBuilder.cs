using System;
using System.Collections.Generic;
using System.IO;
using RiseAndSwine.Localization;
using RiseAndSwine.ModLoader;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.EditorTools
{
	/// <summary>
	/// Packages the mods kept as source in the repository's mod workspace
	/// (<c>Assets/Mods/&lt;id&gt;/</c>) into the folder layout the mod loader reads
	/// (<c>mods/&lt;id&gt;/</c>). Each build checks the mod with the loader's own rules, so a
	/// mod that builds is one the game accepts. Build output goes to
	/// <c>Library/ModBuilds/</c> and is never committed.
	/// </summary>
	public static class ModWorkspaceBuilder
	{
		public const string WorkspaceFolder = "Assets/Mods";
		public const string OutputFolder = "Library/ModBuilds";

		private const string MetaExtension = ".meta";

		[MenuItem("Tools/Rise and Swine/Mods/Build Workspace Mods")]
		private static void BuildAllFromMenu()
		{
			string output = Path.Combine(ProjectRoot(), OutputFolder);
			foreach (string modId in WorkspaceModIds())
			{
				Debug.Log("[ModWorkspace] Built '" + modId + "' to " + Build(modId, output));
			}
		}

		/// <summary>The IDs of the mods in the workspace (its folder names), sorted.</summary>
		public static List<string> WorkspaceModIds()
		{
			var ids = new List<string>();
			string workspace = Path.Combine(ProjectRoot(), WorkspaceFolder);
			if (Directory.Exists(workspace))
			{
				foreach (string directory in Directory.GetDirectories(workspace))
				{
					ids.Add(Path.GetFileName(directory));
				}
			}
			ids.Sort(StringComparer.Ordinal);
			return ids;
		}

		/// <summary>
		/// Builds workspace mod <paramref name="modId" /> into
		/// <c>&lt;modsDirectory&gt;/&lt;modId&gt;/</c>, replacing an earlier build, and returns
		/// that folder. Throws when the mod would not load, naming the reason.
		/// </summary>
		public static string Build(string modId, string modsDirectory)
		{
			string source = Path.Combine(ProjectRoot(), WorkspaceFolder, modId);
			ModManifestParseResult parsed = ModManifestParser.ParseFile(Path.Combine(source, ModManifest.ManifestFileName), modId);
			if (!parsed.IsSuccess)
			{
				throw new InvalidOperationException("Workspace mod '" + modId + "' has an invalid " + ModManifest.ManifestFileName + ": " + parsed.ErrorMessage);
			}
			// Asset bundles are built from L5 on, and code mods only once a desktop player can run them (I6).
			if (parsed.Manifest.Bundles.Count > 0)
			{
				throw new NotSupportedException("Workspace mod '" + modId + "' declares bundles; building them is not supported yet.");
			}
			if (parsed.Manifest.DeclaresAssemblies)
			{
				throw new NotSupportedException("Workspace mod '" + modId + "' declares assemblies; code mods are not supported yet.");
			}

			RejectUnknownContent(modId, source);

			// Built and checked beside the target, which is replaced only once the new
			// build passes: a failed build leaves the last good one in place.
			Directory.CreateDirectory(modsDirectory);
			string target = Path.Combine(modsDirectory, modId);
			// Outside modsDirectory, so the loader never discovers a half-built mod.
			string staging = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(modsDirectory)), ".mod-build-" + modId + "-" + Guid.NewGuid().ToString("N"));
			try
			{
				Directory.CreateDirectory(staging);
				File.Copy(Path.Combine(source, ModManifest.ManifestFileName), Path.Combine(staging, ModManifest.ManifestFileName));
				CopyLocalization(modId, source, staging);

				Dictionary<string, Dictionary<string, string>> vanillaTexts = Localizer.ReadVanillaTexts();
				var rules = new ModLocalizationRules(Localizer.SupportedLocaleIds(), Localizer.FallbackLocale, (textId, localeId) => Localizer.VanillaText(vanillaTexts, textId, localeId));
				if (!ModLocalizationLoader.TryLoad(modId, staging, rules, out _, out string error))
				{
					throw new InvalidOperationException("Workspace mod '" + modId + "' has an invalid localization table: " + error);
				}

				if (Directory.Exists(target))
				{
					Directory.Delete(target, recursive: true);
				}
				Directory.Move(staging, target);
			}
			finally
			{
				if (Directory.Exists(staging))
				{
					Directory.Delete(staging, recursive: true);
				}
			}
			return target;
		}

		private static void CopyLocalization(string modId, string source, string target)
		{
			string folder = Path.Combine(source, ModLocalizationLoader.FolderName);
			if (!Directory.Exists(folder))
			{
				return;
			}
			if (Directory.GetDirectories(folder).Length > 0)
			{
				throw new InvalidOperationException("Workspace mod '" + modId + "' has a folder inside '" + ModLocalizationLoader.FolderName + "'.");
			}
			string targetFolder = Path.Combine(target, ModLocalizationLoader.FolderName);
			Directory.CreateDirectory(targetFolder);
			foreach (string file in Directory.GetFiles(folder))
			{
				if (!file.EndsWith(MetaExtension, StringComparison.Ordinal))
				{
					File.Copy(file, Path.Combine(targetFolder, Path.GetFileName(file)));
				}
			}
		}

		// Everything in a workspace mod must reach the build or be refused: a file the
		// builder skipped would be content the author expects and the game never sees.
		private static void RejectUnknownContent(string modId, string source)
		{
			foreach (string entry in Directory.GetFileSystemEntries(source))
			{
				string name = Path.GetFileName(entry);
				if (name.EndsWith(MetaExtension, StringComparison.Ordinal)
					|| name == ModManifest.ManifestFileName
					|| name == ModLocalizationLoader.FolderName)
				{
					continue;
				}
				throw new InvalidOperationException("Workspace mod '" + modId + "' has '" + name + "', which the builder does not package yet.");
			}
		}

		private static string ProjectRoot()
		{
			return Path.GetDirectoryName(Application.dataPath);
		}
	}
}
