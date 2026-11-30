using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Steps shared by the command-line builds (MacReleaseBuild, IosReleaseBuild
// and the Linux CI players: LinuxPlayerBuild, WindowsPlayerBuild,
// AndroidPlayerBuild, WebPlayerBuild). Each of those classes only compiles
// while its own build target is active, so the common parts live here.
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

    // Builds the enabled scenes into an emptied output directory, as
    // playerFileName inside it, or as the directory itself when playerFileName
    // is null (Web). Throws when the build does not succeed, which makes a
    // batch-mode -executeMethod run exit with an error.
    public static void BuildPlayer(BuildTarget target, string outputDirectory, string playerFileName, string manifestPath)
    {
        if (Directory.Exists(outputDirectory))
            Directory.Delete(outputDirectory, true);
        Directory.CreateDirectory(outputDirectory);
        string locationPathName = playerFileName == null ? outputDirectory : Path.Combine(outputDirectory, playerFileName);

        Debug.Log("Building " + target + " at " + locationPathName);
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = EnabledScenes(),
            target = target,
            locationPathName = locationPathName,
            assetBundleManifestPath = manifestPath,
            options = BuildOptions.StrictMode
        });

        if (report.summary.result != BuildResult.Succeeded)
            throw new BuildFailedException(target + " build failed: " + report.summary.result);
    }
}
