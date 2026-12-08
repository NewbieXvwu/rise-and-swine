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
	/// (<c>CreateAssetBundles</c>, which packs every named asset) never takes mod content,
	/// and every workspace mod builds into a folder the loader discovers as valid.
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
				if (path != WorkspaceFolder && !path.StartsWith(WorkspaceFolder + "/", StringComparison.Ordinal))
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
