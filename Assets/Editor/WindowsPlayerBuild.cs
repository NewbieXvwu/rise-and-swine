#if UNITY_STANDALONE_WIN
using System.IO;
using UnityEditor;
using UnityEditor.Build;

/// <summary>Builds the Windows player for CI.</summary>
// Command-line Windows x64 player for the Linux CI (.github/scripts/unity-linux.sh).
// Mono, because the Linux Editor has no Windows IL2CPP module: IL2CPP for
// Windows needs a Windows host with Visual Studio's compiler.
public static class WindowsPlayerBuild
{
    private const BuildTarget Target = BuildTarget.StandaloneWindows64;

    public static void Build()
    {
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Minimal);

        string manifestPath = ReleaseBuildSteps.StageAssetBundles(Target, Path.GetFullPath("Library/WindowsPlayerBundles"));
        ReleaseBuildSteps.BuildPlayer(Target, Path.GetFullPath("Builds/Windows"), "Rise and Swine.exe", manifestPath);
    }
}
#endif
