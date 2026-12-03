#if UNITY_EDITOR_OSX && UNITY_STANDALONE_OSX
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;

public static class MacReplayBuild
{
	private const BuildTarget Target = BuildTarget.StandaloneOSX;

	public static void Build()
	{
		string output = Environment.GetEnvironmentVariable("RS_REPLAY_OUTPUT");
		if (string.IsNullOrEmpty(output))
			throw new BuildFailedException("RS_REPLAY_OUTPUT must name the replay output directory.");

		string manifest = ReleaseBuildSteps.StageAssetBundles(Target, Path.GetFullPath("Library/MacReleaseBundles"));
		string scratch = AssetDatabase.GenerateUniqueAssetPath("Assets/StrictReplayBuild");
		var standalone = NamedBuildTarget.Standalone;
		var priorBackend = PlayerSettings.GetScriptingBackend(standalone);
		var priorStripping = PlayerSettings.GetManagedStrippingLevel(standalone);
		var priorCompiler = PlayerSettings.GetIl2CppCompilerConfiguration(standalone);
		var priorGeneration = PlayerSettings.GetIl2CppCodeGeneration(standalone);
		var priorArchitecture = UnityEditor.OSXStandalone.UserBuildSettings.architecture;
		bool priorXcode = UnityEditor.OSXStandalone.UserBuildSettings.createXcodeProject;
		try
		{
			Directory.CreateDirectory(scratch);
			// The isolated PhysX scenes use the same two private Unity bindings as Editor replay.
			File.WriteAllText(Path.Combine(scratch, "link.xml"),
				"<linker><assembly fullname=\"UnityEngine.PhysicsModule\"><type fullname=\"UnityEngine.Physics\">" +
				"<method name=\"OverlapSphere_Internal\"/><method name=\"CheckSphere_Internal\"/>" +
				"</type></assembly></linker>");
			AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
			string scenePath = scratch + "/StrictReplay.unity";
			if (!EditorSceneManager.SaveScene(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene), scenePath))
				throw new BuildFailedException("Could not save the empty replay scene.");

			UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
			UnityEditor.OSXStandalone.UserBuildSettings.createXcodeProject = false;
			PlayerSettings.SetIl2CppCompilerConfiguration(standalone, Il2CppCompilerConfiguration.Release);
			PlayerSettings.SetIl2CppCodeGeneration(standalone, Il2CppCodeGeneration.OptimizeSpeed);
			PlayerSettings.SetManagedStrippingLevel(standalone, ManagedStrippingLevel.Minimal);
			foreach (var backend in new[] { ScriptingImplementation.IL2CPP, ScriptingImplementation.Mono2x })
			{
				PlayerSettings.SetScriptingBackend(standalone, backend);
				string destination = Path.Combine(output, backend.ToString());
				Directory.CreateDirectory(destination);
				var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
				{
					scenes = new[] { scenePath },
					target = Target,
					subtarget = (int)StandaloneBuildSubtarget.Player,
					locationPathName = Path.Combine(destination, "StrictReplay.app"),
					assetBundleManifestPath = manifest,
					options = BuildOptions.StrictMode | BuildOptions.Development,
					extraScriptingDefines = new[] { "RS_PLAYER_REPLAY" },
				});
				if (report.summary.result != BuildResult.Succeeded)
					throw new BuildFailedException($"{backend} replay build failed: {report.summary.result}.");
			}
		}
		finally
		{
			PlayerSettings.SetScriptingBackend(standalone, priorBackend);
			PlayerSettings.SetManagedStrippingLevel(standalone, priorStripping);
			PlayerSettings.SetIl2CppCompilerConfiguration(standalone, priorCompiler);
			PlayerSettings.SetIl2CppCodeGeneration(standalone, priorGeneration);
			UnityEditor.OSXStandalone.UserBuildSettings.architecture = priorArchitecture;
			UnityEditor.OSXStandalone.UserBuildSettings.createXcodeProject = priorXcode;
			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
			AssetDatabase.DeleteAsset(scratch);
		}
	}
}
#endif
