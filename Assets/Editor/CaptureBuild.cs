using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Development build of the macOS player for the screenshot comparison
// (tools/screenshots/, ScreenshotCapture.cs). Mono instead of IL2CPP, which
// renders the same and builds much faster. The build gets its own product
// name and bundle identifier, so it keeps its save data and PlayerPrefs apart
// from a real install and ScreenshotCapture may wipe them. The project's
// player settings are restored afterwards.
//
//   Unity -batchmode -quit -projectPath . -executeMethod CaptureBuild.Build [-captureBuildPath <dir>]
public static class CaptureBuild
{
    public const string ProductName = "Rise and Swine Capture";

    // ScreenshotCapture only wipes save data of an identifier ending in this.
    public const string IdentifierSuffix = ".capture";

    public const string AppName = ProductName + ".app";

#if UNITY_STANDALONE_OSX

    private const BuildTarget Target = BuildTarget.StandaloneOSX;

    public static void Build()
    {
        string directory = Path.GetFullPath(Path.Combine("Builds", "capture"));
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-captureBuildPath")
                directory = Path.GetFullPath(args[i + 1]);
        }

        BuildTo(directory);
    }

    public static string BuildTo(string directory)
    {
        // Setting an identifier or a backend also flips other serialized
        // fields (the identifier override flag, an explicit backend entry), so
        // the whole PlayerSettings object is saved and put back afterwards.
        Object playerSettings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0];
        string savedSettings = EditorJsonUtility.ToJson(playerSettings);
        string identifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Standalone);
        try
        {
            PlayerSettings.productName = ProductName;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, identifier + IdentifierSuffix);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            // Keep running while the window is in the background or covered.
            PlayerSettings.runInBackground = true;
            UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
            UnityEditor.OSXStandalone.UserBuildSettings.createXcodeProject = false;

            string manifestPath = ReleaseBuildSteps.StageAssetBundles(Target, Path.GetFullPath(Path.Combine("Library", "AssetBundles", Target.ToString())));
            Directory.CreateDirectory(directory);
            string location = Path.Combine(directory, AppName);
            Debug.Log("Building the capture player at " + location);
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = ReleaseBuildSteps.EnabledScenes(),
                target = Target,
                locationPathName = location,
                assetBundleManifestPath = manifestPath,
                options = BuildOptions.Development | BuildOptions.StrictMode
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Capture build failed: " + report.summary.result);

            return location;
        }
        finally
        {
            EditorJsonUtility.FromJsonOverwrite(savedSettings, playerSettings);
            EditorUtility.SetDirty(playerSettings);
            AssetDatabase.SaveAssets();
        }
    }
#endif
}
