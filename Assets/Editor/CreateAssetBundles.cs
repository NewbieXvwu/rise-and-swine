using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.EditorTools
{
	/// <summary>Builds the game's AssetBundles (LZ4) for a target and stages them in StreamingAssets/AssetBundles.</summary>
	public class CreateAssetBundles
	{
		// Builds the bundles for the active platform and copies them to
		// StreamingAssets/AssetBundles, where the game loads them in Play mode
		// and in builds.
		[MenuItem("Assets/Build AssetBundles")]
		private static void BuildAllAssetBundles()
		{
			BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
			ReleaseBuildSteps.StageAssetBundles(target, Path.GetFullPath(Path.Combine("Library", "AssetBundles", target.ToString())));
		}

		internal static AssetBundleManifest Build(string outputDirectory, BuildTarget target)
		{
			Directory.CreateDirectory(outputDirectory);
			// LZ4 (chunk-based) bundles load only the chunks that are read. With the
			// default LZMA, AssetBundle.LoadFromFile decompresses each whole bundle
			// into RAM first and keeps it there while the bundle is open: 5.65 MB on
			// a chapter 1 level and 30.27 MB in chapter 6
			// (docs/research/runtime-memory.md). Every platform uses LZ4 for that,
			// at the cost of somewhat larger files.
			AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(outputDirectory, BuildAssetBundleOptions.ChunkBasedCompression, target);
			if (manifest == null || manifest.GetAllAssetBundles().Length == 0)
				throw new InvalidOperationException("Unity did not generate any asset bundles.");

			return manifest;
		}

		internal static string GetFileName(string bundleName)
		{
			if (!bundleName.EndsWith(".unity3d", StringComparison.Ordinal))
				return bundleName;

			string[] parts = Path.GetFileNameWithoutExtension(bundleName).Split('_');
			for (int i = 0; i < parts.Length; i++)
			{
				if (parts[i].Length > 0)
					parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1).ToLowerInvariant();
			}

			return string.Join("_", parts) + ".unity3d";
		}
	}
}
