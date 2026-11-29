using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Steps shared by the command-line release builds (MacReleaseBuild,
// IosReleaseBuild). Each of those classes only compiles while its own build
// target is active, so the common parts live here.
public static class ReleaseBuildSteps
{
    public static void UpgradeLegacyAssets()
    {
        // Unity loads old prefab, scene and mesh formats in the editor, but the
        // player build requires those assets to be saved at a supported version.
        string[] paths = AssetDatabase.GetAllAssetPaths()
            .Where(path => path.StartsWith("Assets/", StringComparison.Ordinal))
            .Where(path => path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
                || (path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)
                    && AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(Mesh)))
            .ToArray();

        Debug.Log("Reserializing " + paths.Length + " prefab, scene and mesh assets before building.");
        AssetDatabase.ForceReserializeAssets(paths, ForceReserializeAssetsOptions.ReserializeAssets);
    }

    // Builds the asset bundles for the target, copies them to
    // StreamingAssets/AssetBundles under the names the game loads, and returns
    // the manifest path for BuildPlayerOptions.assetBundleManifestPath.
    public static string StageAssetBundles(BuildTarget target, string bundleDirectory)
    {
        var manifest = CreateAssetBundles.Build(bundleDirectory, target);
        string streamingDirectory = Path.Combine(Application.streamingAssetsPath, "AssetBundles");
        Directory.CreateDirectory(streamingDirectory);
        foreach (string bundleName in manifest.GetAllAssetBundles())
        {
            string bundlePath = Path.Combine(bundleDirectory, bundleName);
            string streamingPath = Path.Combine(streamingDirectory, CreateAssetBundles.GetFileName(bundleName));
            File.Copy(bundlePath, streamingPath, true);
        }

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        return Path.Combine(bundleDirectory, Path.GetFileName(bundleDirectory) + ".manifest");
    }

    public static string[] EnabledScenes()
    {
        return EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
    }
}
