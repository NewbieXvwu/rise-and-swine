using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;

namespace RiseAndSwine.ModLoader.EditorTests
{
	/// <summary>
	/// Checks the repository's mod workspace (<c>Assets/Mods/</c>) through the AssetDatabase:
	/// no workspace asset carries an AssetBundle name, so the vanilla bundle build
	/// (<c>CreateAssetBundles</c>, which packs every named asset) never takes mod content;
	/// nothing a player build ships (build scenes, <c>Resources</c>, bundles) depends on
	/// the workspace, and the workspace has no code or special folders a build picks up
	/// by name; and every workspace mod builds into a folder the loader discovers as valid.
	/// Reads assets only; it opens no scene.
	/// </summary>
	public sealed class ModWorkspaceTests
	{
		private const string WorkspaceFolder = "Assets/Mods";
		private const string BuilderTypeName = "RiseAndSwine.EditorTools.ModWorkspaceBuilder, Assembly-CSharp-Editor";

		[Test]
		public void WorkspaceAssetsHaveNoAssetBundleName()
		{
			var checkedPaths = 0;
			var named = new List<string>();
			foreach (string path in AssetDatabase.GetAllAssetPaths())
			{
				if (!IsInWorkspace(path))
				{
					continue;
				}
				checkedPaths++;
				AssetImporter importer = AssetImporter.GetAtPath(path);
				if (importer != null && !string.IsNullOrEmpty(importer.assetBundleName))
				{
					named.Add(path + " -> " + importer.assetBundleName);
				}
			}

			Assert.That(checkedPaths, Is.GreaterThan(0), "The workspace has no assets; the check would pass vacuously.");
			Assert.That(named, Is.Empty, "Mod workspace assets must not be in a vanilla AssetBundle.");
		}

		[Test]
		public void NothingAPlayerShipsDependsOnTheWorkspace()
		{
			var roots = new List<string>();
			foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
			{
				if (scene.enabled)
				{
					roots.Add(scene.path);
				}
			}
			foreach (string path in AssetDatabase.GetAllAssetPaths())
			{
				if (IsInFolderNamed(path, "Resources") && !AssetDatabase.IsValidFolder(path))
				{
					roots.Add(path);
				}
			}
			foreach (string bundle in AssetDatabase.GetAllAssetBundleNames())
			{
				roots.AddRange(AssetDatabase.GetAssetPathsFromAssetBundle(bundle));
			}
			Assert.That(roots, Is.Not.Empty);

			var reached = new List<string>();
			foreach (string dependency in AssetDatabase.GetDependencies(roots.ToArray(), recursive: true))
			{
				if (IsInWorkspace(dependency))
				{
					reached.Add(dependency);
				}
			}
			Assert.That(reached, Is.Empty, "A shipped scene, Resources asset or bundle depends on mod workspace assets.");
		}

		[Test]
		public void WorkspaceHasNoCodeOrSpecialFolders()
		{
			// Unity compiles scripts and imports plugins wherever they are, and ships
			// Resources and StreamingAssets folders by name.
			string[] specialFolders = { "Resources", "StreamingAssets", "Plugins", "Editor" };
			string[] codeExtensions = { ".cs", ".dll", ".asmdef", ".asmref", ".so", ".dylib", ".bundle", ".jslib" };
			var problems = new List<string>();
			foreach (string path in AssetDatabase.GetAllAssetPaths())
			{
				if (!IsInWorkspace(path))
				{
					continue;
				}
				foreach (string folder in specialFolders)
				{
					if (IsInFolderNamed(path, folder) || Path.GetFileName(path) == folder)
					{
						problems.Add(path);
					}
				}
				foreach (string extension in codeExtensions)
				{
					if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
					{
						problems.Add(path);
					}
				}
			}
			Assert.That(problems, Is.Empty);
		}

		private static bool IsInWorkspace(string path)
		{
			return path == WorkspaceFolder || path.StartsWith(WorkspaceFolder + "/", StringComparison.Ordinal);
		}

		private static bool IsInFolderNamed(string path, string folder)
		{
			return path.StartsWith(folder + "/", StringComparison.Ordinal) || path.Contains("/" + folder + "/");
		}

		[Test]
		public void EveryWorkspaceModBuildsIntoAValidMod()
		{
			Type builder = Type.GetType(BuilderTypeName, throwOnError: true);
			var modIds = (List<string>)builder.GetMethod("WorkspaceModIds").Invoke(null, null);
			Assert.That(modIds, Does.Contain("slice"));

			string modsDirectory = Path.Combine(Path.GetTempPath(), "rs-modloader-workspace-" + Guid.NewGuid().ToString("N"), "mods");
			try
			{
				foreach (string modId in modIds)
				{
					builder.GetMethod("Build").Invoke(null, new object[] { modId, modsDirectory });
				}

				ModDiscoveryResult discovery = ModDiscovery.Scan(modsDirectory);
				Assert.That(discovery.Mods.Count, Is.EqualTo(modIds.Count));
				foreach (DiscoveredMod mod in discovery.Mods)
				{
					Assert.That(mod.IsValid, Is.True, mod.Id + ": " + mod.ErrorMessage);
					Assert.That(mod.IsCodeMod, Is.False, mod.Id);
				}
			}
			finally
			{
				string root = Path.GetDirectoryName(modsDirectory);
				if (Directory.Exists(root))
				{
					Directory.Delete(root, recursive: true);
				}
			}
		}
	}
}
