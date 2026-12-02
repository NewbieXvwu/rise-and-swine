#if UNITY_WEBGL
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine.Rendering;

// Command-line Web player for the Linux CI (.github/scripts/unity-linux.sh).
// The game loads its bundles through the UNITY_WEBGL path in Bundle.cs.
public static class WebPlayerBuild
{
    private const BuildTarget Target = BuildTarget.WebGL;

    public static void Build()
    {
        // Unity's Web loader tries the configured APIs in order.
        PlayerSettings.SetUseDefaultGraphicsAPIs(Target, false);
        PlayerSettings.SetGraphicsAPIs(Target, new[] { GraphicsDeviceType.WebGPU, GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Minimal);
        // The player stays compressed, and the loader decompresses it itself
        // when the server does not send Content-Encoding headers, so the
        // artifact also runs from a plain static file server.
        PlayerSettings.WebGL.decompressionFallback = true;

        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.FullWithStacktrace;
        PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Embedded;

        string manifestPath = ReleaseBuildSteps.StageAssetBundles(Target, Path.GetFullPath("Library/WebPlayerBundles"));
        ReleaseBuildSteps.BuildPlayer(Target, Path.GetFullPath("Builds/Web"), null, manifestPath);
    }
}
#endif
