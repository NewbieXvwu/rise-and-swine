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
