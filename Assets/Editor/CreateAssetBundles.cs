using System;
using System.IO;
using UnityEditor;
using UnityEngine;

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
        // into RAM first, which iOS punishes with slow starts and memory kills.
        BuildAssetBundleOptions options = target == BuildTarget.WebGL || target == BuildTarget.iOS
            ? BuildAssetBundleOptions.ChunkBasedCompression
            : BuildAssetBundleOptions.None;
        AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(outputDirectory, options, target);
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
