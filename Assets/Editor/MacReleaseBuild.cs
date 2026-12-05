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

	// Unity 7.0 evidence spike: the Editor replays read the staged bundles.
	public static void StageAssetBundles()
	{
		ReleaseBuildSteps.StageAssetBundles(Target, Path.GetFullPath("Library/MacReleaseBundles"));
	}

	public static void Build()
	{
#if !UNITY_7000_0_OR_NEWER // 7.0 builds Apple silicon only and made the setting an error
		UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
#endif
		UnityEditor.OSXStandalone.UserBuildSettings.createXcodeProject = false;
		PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
		PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Standalone, Il2CppCompilerConfiguration.Release);
		PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Standalone, Il2CppCodeGeneration.OptimizeSpeed);
		PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Minimal);

		string manifestPath = ReleaseBuildSteps.StageAssetBundles(Target, Path.GetFullPath("Library/MacReleaseBundles"));
		string[] scenes = ReleaseBuildSteps.EnabledScenes();

		BuildPlayer("arm64", scenes, manifestPath);
	}

	private static void BuildPlayer(string variant, string[] scenes, string manifestPath)
	{
		string buildDirectory = Path.GetFullPath(Path.Combine("Builds", variant));
		Directory.CreateDirectory(buildDirectory);

		Debug.Log("Building macOS " + variant);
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
