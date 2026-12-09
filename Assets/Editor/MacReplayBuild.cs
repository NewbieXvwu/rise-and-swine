#if UNITY_EDITOR_OSX && UNITY_STANDALONE_OSX
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using RiseAndSwine.Core;

// The macOS replay players (tools/physics-replay/compare_macos_players.py for
// the strict layer, player_statistical.py for the statistical one): one arm64 player per
// scripting backend, each with the release build's settings for that
// backend, plus the RS_PLAYER_REPLAY define that compiles PhysicsReplay in.
// The players start in an empty scene, as the Editor replay does, and
// PhysicsReplay runs the batch named on the command line.
public static class MacReplayBuild
{
	private const BuildTarget Target = BuildTarget.StandaloneOSX;

	public static void Build()
	{
		string output = Environment.GetEnvironmentVariable("RS_REPLAY_OUTPUT");
		if (string.IsNullOrEmpty(output))
			throw new BuildFailedException("RS_REPLAY_OUTPUT must name the replay output directory.");
		string[] backends = (Environment.GetEnvironmentVariable("RS_REPLAY_BACKENDS") ?? "IL2CPP Mono2x CoreCLR")
			.Split(' ', StringSplitOptions.RemoveEmptyEntries);

		string manifest = ReleaseBuildSteps.StageAssetBundles(Target, Path.GetFullPath("Library/MacReleaseBundles"));
		string scratch = AssetDatabase.GenerateUniqueAssetPath("Assets/StrictReplayBuild");
		var standalone = NamedBuildTarget.Standalone;
		var priorBackend = PlayerSettings.GetScriptingBackend(standalone);
		var priorStripping = PlayerSettings.GetManagedStrippingLevel(standalone);
		var priorCompiler = PlayerSettings.GetIl2CppCompilerConfiguration(standalone);
		var priorGeneration = PlayerSettings.GetIl2CppCodeGeneration(standalone);
#if !UNITY_7000_0_OR_NEWER // 7.0 builds Apple silicon only and made the setting an error
		var priorArchitecture = UnityEditor.OSXStandalone.UserBuildSettings.architecture;
#endif
		bool priorXcode = UnityEditor.OSXStandalone.UserBuildSettings.createXcodeProject;
		int built = 0;
		try
		{
			Directory.CreateDirectory(scratch);
			// GamePhysics binds these two private Unity methods by name for the
			// replay's own PhysX scenes; the linker would strip them.
			File.WriteAllText(Path.Combine(scratch, "link.xml"),
				"<linker><assembly fullname=\"UnityEngine.PhysicsModule\"><type fullname=\"UnityEngine.Physics\">" +
				"<method name=\"OverlapSphere_Internal\"/><method name=\"CheckSphere_Internal\"/>" +
				"</type></assembly></linker>");
			AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
			string scenePath = scratch + "/StrictReplay.unity";
			if (!EditorSceneManager.SaveScene(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene), scenePath))
				throw new BuildFailedException("Could not save the empty replay scene.");

			// The settings of MacReleaseBuild, which only builds IL2CPP.
#if !UNITY_7000_0_OR_NEWER // 7.0 builds Apple silicon only and made the setting an error
			UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
#endif
			UnityEditor.OSXStandalone.UserBuildSettings.createXcodeProject = false;
			PlayerSettings.SetIl2CppCompilerConfiguration(standalone, Il2CppCompilerConfiguration.Release);
			PlayerSettings.SetIl2CppCodeGeneration(standalone, Il2CppCodeGeneration.OptimizeSpeed);
			PlayerSettings.SetManagedStrippingLevel(standalone, ManagedStrippingLevel.Minimal);
			foreach (string name in backends)
			{
				string destination = Path.Combine(output, name);
				if (Directory.Exists(destination))
					Directory.Delete(destination, true);
				Directory.CreateDirectory(destination);
				// A backend that fails to build is reported by the comparison;
				// the others still run.
				try
				{
					PlayerSettings.SetScriptingBackend(standalone, Enum.Parse<ScriptingImplementation>(name));
					var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
					{
						// The player starts in the empty scene; the release
						// scenes after it are never loaded, but bring in what
						// the release build has and the replay reaches by name
						// (e2dTerrainFillMesh's Shader.Find of a shader only
						// MainMenu's materials use) and the release's stripping.
						scenes = new[] { scenePath }.Concat(ReleaseBuildSteps.EnabledScenes()).ToArray(),
						target = Target,
						subtarget = (int)StandaloneBuildSubtarget.Player,
						locationPathName = Path.Combine(destination, "StrictReplay.app"),
						assetBundleManifestPath = manifest,
						options = BuildOptions.StrictMode,
						extraScriptingDefines = new[] { "RS_PLAYER_REPLAY" },
					});
					if (report.summary.result != BuildResult.Succeeded)
						throw new BuildFailedException($"{report.summary.result}, {report.summary.totalErrors} errors");
					built++;
				}
				catch (Exception error)
				{
					Debug.LogError($"The {name} replay player failed to build: {error.Message}");
					File.WriteAllText(Path.Combine(destination, "build-failed.txt"), error + "\n");
				}
			}
		}
		finally
		{
			PlayerSettings.SetScriptingBackend(standalone, priorBackend);
			PlayerSettings.SetManagedStrippingLevel(standalone, priorStripping);
			PlayerSettings.SetIl2CppCompilerConfiguration(standalone, priorCompiler);
			PlayerSettings.SetIl2CppCodeGeneration(standalone, priorGeneration);
#if !UNITY_7000_0_OR_NEWER // 7.0 builds Apple silicon only and made the setting an error
			UnityEditor.OSXStandalone.UserBuildSettings.architecture = priorArchitecture;
#endif
			UnityEditor.OSXStandalone.UserBuildSettings.createXcodeProject = priorXcode;
			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
			AssetDatabase.DeleteAsset(scratch);
		}
		if (built == 0)
			throw new BuildFailedException("No replay player built.");
	}

	// Writes the statistical layer's batch plan to PHYSICS_REPLAY_EXPORT_PLAN
	// without replaying it: the players replay every batch, and the Editor
	// only lists the loaders and spaces their canonical start clocks. The
	// usual variables choose the plan (PHYSICS_REPLAY_FILTER, _SEEDS, _STEPS,
	// _SAMPLE_SLOTS); PHYSICS_REPLAY_RECORD=1 is required, as a plan has no
	// baseline to compare with.
	public static void ExportStatisticalPlan()
	{
		if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PHYSICS_REPLAY_EXPORT_PLAN")))
			throw new InvalidOperationException("PHYSICS_REPLAY_EXPORT_PLAN must name the plan file to write.");
		string session = PhysicsReplay.PrepareSession(true, out int batches);
		PhysicsReplay.CleanupSession(session);
		Debug.Log($"Exported a statistical replay plan of {batches} batches.");
	}

	// Writes the level source check's batch plan to PHYSICS_REPLAY_EXPORT_PLAN
	// without replaying it (compare_macos_players.py level-source): each
	// level selected by PHYSICS_REPLAY_FILTER (every level when it is not
	// set), loaded from its binary data and then from its baked level, each
	// in its own player process.
	public static void ExportLevelSourcePlan()
	{
		string session = PhysicsReplay.ExportLevelSourcePlan(Environment.GetEnvironmentVariable("PHYSICS_REPLAY_FILTER"), out int batches);
		PhysicsReplay.CleanupSession(session);
		Debug.Log($"Exported a level source replay plan of {batches} batches.");
	}
}
#endif
