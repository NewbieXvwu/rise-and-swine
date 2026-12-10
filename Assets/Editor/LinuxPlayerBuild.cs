#if UNITY_STANDALONE_LINUX
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine.Rendering;

/// <summary>Builds the Linux player for CI.</summary>
// Command-line Linux x64 player for the Linux CI (.github/scripts/unity-linux.sh).
// IL2CPP with the same settings as the macOS release.
public static class LinuxPlayerBuild
{
    private const BuildTarget Target = BuildTarget.StandaloneLinux64;
    private const string BundleDirectory = "Library/LinuxPlayerBundles";

    // The Editor tests load the game's startup bundles from StreamingAssets,
    // so the CI stages the Linux bundles before running them.
    public static void StageAssetBundles()
    {
        ReleaseBuildSteps.StageAssetBundles(Target, Path.GetFullPath(BundleDirectory));
    }

    public static void Build()
    {
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Standalone, Il2CppCompilerConfiguration.Release);
        PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Standalone, Il2CppCodeGeneration.OptimizeSpeed);
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Minimal);
        // The SimHost package ships this same player for a sandbox with
        // llvmpipe and no Vulkan, and starts it with -force-glcore, so
        // OpenGLCore must be built in. The normal player keeps its own list
        // and order; OpenGLCore is only appended when the list lacks it.
        GraphicsDeviceType[] apis = PlayerSettings.GetGraphicsAPIs(Target);
        if (!apis.Contains(GraphicsDeviceType.OpenGLCore))
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(Target, false);
            PlayerSettings.SetGraphicsAPIs(Target, apis.Append(GraphicsDeviceType.OpenGLCore).ToArray());
        }
        if (!PlayerSettings.GetGraphicsAPIs(Target).Contains(GraphicsDeviceType.OpenGLCore))
        {
            throw new BuildFailedException("Linux SimHost needs GraphicsDeviceType.OpenGLCore.");
        }

        string manifestPath = ReleaseBuildSteps.StageAssetBundles(Target, Path.GetFullPath(BundleDirectory));
        ReleaseBuildSteps.BuildPlayer(Target, Path.GetFullPath("Builds/Linux"), "RiseAndSwine.x86_64", manifestPath);
    }
}
#endif
