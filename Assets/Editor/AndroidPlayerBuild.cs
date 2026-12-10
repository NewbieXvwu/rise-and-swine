#if UNITY_ANDROID
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;

/// <summary>Builds the Android test player for CI.</summary>
// Command-line Android player for the Linux CI (.github/scripts/unity-linux.sh):
// an arm64 IL2CPP APK signed with the Editor's debug key, for testing only.
// A store build would be an app bundle signed with the project's own key.
public static class AndroidPlayerBuild
{
    private const BuildTarget Target = BuildTarget.Android;

    public static void Build()
    {
        NamedBuildTarget target = NamedBuildTarget.Android;
        PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetIl2CppCompilerConfiguration(target, Il2CppCompilerConfiguration.Release);
        PlayerSettings.SetIl2CppCodeGeneration(target, Il2CppCodeGeneration.OptimizeSpeed);
        PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.Minimal);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.useCustomKeystore = false;
        EditorUserBuildSettings.buildAppBundle = false;
        string runNumber = Environment.GetEnvironmentVariable("GITHUB_RUN_NUMBER");
        if (int.TryParse(runNumber, out int versionCode))
            PlayerSettings.Android.bundleVersionCode = versionCode;

        string manifestPath = ReleaseBuildSteps.StageAssetBundles(Target, Path.GetFullPath("Library/AndroidPlayerBundles"));
        ReleaseBuildSteps.BuildPlayer(Target, Path.GetFullPath("Builds/Android"), "rise-and-swine.apk", manifestPath);
    }
}
#endif
