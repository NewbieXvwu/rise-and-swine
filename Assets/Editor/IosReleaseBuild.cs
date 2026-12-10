#if UNITY_IOS
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.iOS.Xcode;
using UnityEngine;
using UnityEngine.iOS;

/// <summary>Builds the iOS Xcode project for CI.</summary>
// Command-line iOS / iPadOS build: exports the Xcode project to Builds/iOS.
// .github/scripts/unity-macos.sh compiles it without code signing and packs
// the unsigned .ipa.
public static class IosReleaseBuild
{
    public const string BundleIdentifier = "com.newbiexvwu.riseandswine";

    // Unity 6.6 supports iOS / iPadOS 15 and later.
    private const string MinimumOSVersion = "15.0";

    private const string OutputDirectory = "Builds/iOS";

    public static void Build()
    {
        ApplyPlayerSettings();

        string manifestPath = ReleaseBuildSteps.StageAssetBundles(BuildTarget.iOS, Path.GetFullPath("Library/iOSReleaseBundles"));
        string outputPath = Path.GetFullPath(OutputDirectory);
        if (Directory.Exists(outputPath))
            Directory.Delete(outputPath, true);

        Debug.Log("Exporting the iOS Xcode project to " + outputPath);
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = ReleaseBuildSteps.EnabledScenes(),
            target = BuildTarget.iOS,
            locationPathName = outputPath,
            assetBundleManifestPath = manifestPath,
            options = BuildOptions.StrictMode
        });

        if (report.summary.result != BuildResult.Succeeded)
            throw new BuildFailedException("iOS build failed: " + report.summary.result);
    }

    private static void ApplyPlayerSettings()
    {
        NamedBuildTarget target = NamedBuildTarget.iOS;
        PlayerSettings.SetApplicationIdentifier(target, BundleIdentifier);
        PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetIl2CppCompilerConfiguration(target, Il2CppCompilerConfiguration.Release);
        PlayerSettings.SetIl2CppCodeGeneration(target, Il2CppCodeGeneration.OptimizeSpeed);
        PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.Minimal);

        PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
        PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
        PlayerSettings.iOS.targetOSVersionString = MinimumOSVersion;
        // The .ipa is unsigned; sideloading tools sign it with the user's own
        // Apple ID.
        PlayerSettings.iOS.appleEnableAutomaticSigning = false;
        PlayerSettings.iOS.appleDeveloperTeamID = string.Empty;
        string runNumber = Environment.GetEnvironmentVariable("GITHUB_RUN_NUMBER");
        if (!string.IsNullOrEmpty(runNumber))
            PlayerSettings.iOS.buildNumber = runNumber;

        // The game is laid out for landscape only.
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.statusBarHidden = true;

        // The home indicator fades out while playing, and the first swipe from
        // the top or bottom edge goes to the game (dragging parts out of the
        // bottom tray, panning the map) instead of opening Notification
        // Center or leaving the app; a second swipe still does.
        PlayerSettings.iOS.hideHomeButton = true;
        PlayerSettings.iOS.deferSystemGesturesMode = SystemGestureDeferMode.TopEdge | SystemGestureDeferMode.BottomEdge;

        // iPadOS 26 deprecates the full-screen compatibility mode and iPadOS 27
        // ignores it. The game already handles live resizing (it does on macOS),
        // so it takes part in Split View, Stage Manager and windowed apps.
        PlayerSettings.iOS.requiresFullScreen = false;
    }
}

/// <summary>Adds the Info.plist entries Unity has no Player setting for, to every iOS build, including ones made from the Build Profiles window.</summary>
public sealed class IosInfoPlist : IPostprocessBuildWithReport
{
    public int callbackOrder
    {
        get { return 0; }
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.iOS)
            return;

        string path = Path.Combine(report.summary.outputPath, "Info.plist");
        if (!File.Exists(path))
            throw new BuildFailedException("Could not find the exported Info.plist at " + path);

        var plist = new PlistDocument();
        plist.ReadFromFile(path);
        PlistElementDict root = plist.root;

        // Same name as the macOS app.
        root.SetString("CFBundleDisplayName", "Rise and Swine");
        // Without this key iPhones cap third-party apps at 60 Hz; the game asks
        // for the panel's refresh rate (120 Hz on ProMotion iPhones).
        root.SetBoolean("CADisableMinimumFrameDurationOnPhone", true);
        // Saves and contraptions live in Documents. Showing it in the Files
        // app lets players back them up before reinstalling a sideloaded build.
        root.SetBoolean("UIFileSharingEnabled", true);
        root.SetBoolean("LSSupportsOpeningDocumentsInPlace", true);

        plist.WriteToFile(path);
    }
}
#endif
