#if UNITY_STANDALONE_OSX
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class MacReleaseBuild
{
    private const BuildTarget Target = BuildTarget.StandaloneOSX;
    private const string AppName = "Rise and Swine.app";

    public static void Build()
    {
        UpgradeLegacyAssets();

        UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
        UnityEditor.OSXStandalone.UserBuildSettings.createXcodeProject = false;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Standalone, Il2CppCompilerConfiguration.Release);
        PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Standalone, Il2CppCodeGeneration.OptimizeSpeed);
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Minimal);

        string bundleDirectory = Path.GetFullPath("Library/MacReleaseBundles");
        var manifest = CreateAssetBundles.Build(bundleDirectory, Target);
        string streamingDirectory = Path.Combine(Application.streamingAssetsPath, "AssetBundles");
        Directory.CreateDirectory(streamingDirectory);
        foreach (string bundleName in manifest.GetAllAssetBundles())
        {
            string bundlePath = Path.Combine(bundleDirectory, bundleName);
            string streamingPath = Path.Combine(streamingDirectory, CreateAssetBundles.GetFileName(bundleName));
            File.Copy(bundlePath, streamingPath, true);
        }

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
        string manifestPath = Path.Combine(bundleDirectory, Path.GetFileName(bundleDirectory) + ".manifest");
        string originalArguments = PlayerSettings.GetAdditionalIl2CppArgs();

        try
        {
            BuildPlayer("arm64", scenes, manifestPath,
                (originalArguments + " --compiler-flags=-mcpu=apple-m1").Trim());
            BuildPlayer("arm64-m5", scenes, manifestPath,
                (originalArguments + " --compiler-flags=-mcpu=apple-m5").Trim());
        }
        finally
        {
            PlayerSettings.SetAdditionalIl2CppArgs(originalArguments);
        }
    }

    private static void UpgradeLegacyAssets()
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

    private static void BuildPlayer(string variant, string[] scenes, string manifestPath, string compilerArguments)
    {
        string buildDirectory = Path.GetFullPath(Path.Combine("Builds", variant));
        Directory.CreateDirectory(buildDirectory);
        PlayerSettings.SetAdditionalIl2CppArgs(compilerArguments);

        Debug.Log("Building macOS " + variant + " with additional IL2CPP arguments: " + compilerArguments);
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            target = Target,
            locationPathName = Path.Combine(buildDirectory, AppName),
            assetBundleManifestPath = manifestPath,
            options = BuildOptions.StrictMode
        });

        if (report.summary.result != BuildResult.Succeeded)
            throw new BuildFailedException("macOS " + variant + " build failed: " + report.summary.result);
    }
}
#endif
