#if UNITY_STANDALONE_OSX
using System.IO;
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
        ReleaseBuildSteps.UpgradeLegacyAssets();

        UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
        UnityEditor.OSXStandalone.UserBuildSettings.createXcodeProject = false;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Standalone, Il2CppCompilerConfiguration.Release);
        PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Standalone, Il2CppCodeGeneration.OptimizeSpeed);
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Minimal);

        string manifestPath = ReleaseBuildSteps.StageAssetBundles(Target, Path.GetFullPath("Library/MacReleaseBundles"));
        string[] scenes = ReleaseBuildSteps.EnabledScenes();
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
