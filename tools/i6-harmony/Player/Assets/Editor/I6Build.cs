using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;

public static class I6Build
{
	public static void Run()
	{
		string backend = Environment.GetEnvironmentVariable("I6_BACKEND");
		string output = Environment.GetEnvironmentVariable("I6_OUTPUT");
		var standalone = NamedBuildTarget.Standalone;
		var implementation = Enum.Parse<ScriptingImplementation>(backend);
		PlayerSettings.SetScriptingBackend(standalone, implementation);
		PlayerSettings.SetApiCompatibilityLevel(standalone, ApiCompatibilityLevel.NET_Standard);
		// I6_STRIPPING overrides the level (the Unity 7.0 evidence spike tries Disabled on CoreCLR).
		string stripping = Environment.GetEnvironmentVariable("I6_STRIPPING");
		PlayerSettings.SetManagedStrippingLevel(standalone, !string.IsNullOrEmpty(stripping)
			? Enum.Parse<ManagedStrippingLevel>(stripping)
			: implementation == ScriptingImplementation.Mono2x ? ManagedStrippingLevel.Disabled : ManagedStrippingLevel.Minimal);
		if (implementation == ScriptingImplementation.IL2CPP)
		{
			PlayerSettings.SetIl2CppCompilerConfiguration(standalone, Il2CppCompilerConfiguration.Release);
			PlayerSettings.SetIl2CppCodeGeneration(standalone, Il2CppCodeGeneration.OptimizeSpeed);
		}

		PlayerSettings.productName = "I6Probe";
		PlayerSettings.SetApplicationIdentifier(standalone, "org.riseandswine.i6probe");
#if !UNITY_7000_0_OR_NEWER // 7.0 builds Apple silicon only and made the setting an error
		UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
#endif
		UnityEditor.OSXStandalone.UserBuildSettings.createXcodeProject = false;

		const string scene = "Assets/Probe.unity";
		if (!File.Exists(scene))
			EditorSceneManager.SaveScene(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene), scene);

		var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
		{
			scenes = new[] { scene },
			target = BuildTarget.StandaloneOSX,
			subtarget = (int)StandaloneBuildSubtarget.Player,
			locationPathName = output,
			options = BuildOptions.StrictMode,
			extraScriptingDefines = implementation == ScriptingImplementation.IL2CPP
				? Array.Empty<string>() : new[] { "I6_HARMONY" }
		});
		if (report.summary.result != BuildResult.Succeeded)
			throw new BuildFailedException($"{backend} {report.summary.result}");
	}
}
