using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Moves the project from the Built-in Render Pipeline to URP, and can be run
// again at any time: it only changes what differs from the target state.
//
//   unity command script eval 'return UrpMigration.Run();' --project-path <project>
//   (or Tools > Rise and Swine > Set Up URP)
//
// 1. Creates the URP asset and its Universal Renderer under
//    Assets/Settings/Rendering, set up for this unlit 2D game: no HDR, no
//    lights or shadows, no depth or opaque texture, no post-processing, 4x
//    MSAA (DesktopGraphicsPipeline applies the player's choice at run time).
//    Assigns it in Graphics and in every quality level.
public static class UrpMigration
{
    public const string Folder = "Assets/Settings/Rendering";
    public const string PipelineAssetPath = Folder + "/UniversalRenderPipeline.asset";
    public const string RendererPath = Folder + "/UniversalRenderer.asset";

    [MenuItem("Tools/Rise and Swine/Set Up URP")]
    private static void RunFromMenu()
    {
        Debug.Log(Run());
    }

    public static string Run()
    {
        var report = new StringBuilder();
        UniversalRenderPipelineAsset pipeline = CreateAssets(report);
        AssignPipeline(pipeline, report);
        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    private static UniversalRenderPipelineAsset CreateAssets(StringBuilder report)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Settings"))
            AssetDatabase.CreateFolder("Assets", "Settings");
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/Settings", "Rendering");

        // URP creates its global settings and default volume profile at the
        // root of Assets the first time it loads; they belong here.
        foreach (string guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineGlobalSettings t:VolumeProfile", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetDirectoryName(path).Replace('\\', '/') == "Assets")
            {
                string error = AssetDatabase.MoveAsset(path, Folder + "/" + System.IO.Path.GetFileName(path));
                if (!string.IsNullOrEmpty(error))
                    throw new System.InvalidOperationException(error);
                report.AppendLine("Moved " + path + " to " + Folder);
            }
        }

        var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
        if (rendererData == null)
        {
            rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(rendererData, RendererPath);
            report.AppendLine("Created " + RendererPath);
        }

        rendererData.renderingMode = RenderingMode.Forward;
        rendererData.depthPrimingMode = DepthPrimingMode.Disabled;
        rendererData.intermediateTextureMode = IntermediateTextureMode.Auto;
        rendererData.opaqueLayerMask = ~0;
        rendererData.transparentLayerMask = ~0;
        // No post-processing: keeps its shaders and passes out of the build.
        rendererData.postProcessData = null;

        EditorUtility.SetDirty(rendererData);

        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelineAssetPath);
        if (pipeline == null)
        {
            pipeline = UniversalRenderPipelineAsset.Create(rendererData);
            AssetDatabase.CreateAsset(pipeline, PipelineAssetPath);
            report.AppendLine("Created " + PipelineAssetPath);
        }

        pipeline.supportsHDR = false;
        pipeline.msaaSampleCount = 4;
        pipeline.renderScale = 1f;
        pipeline.supportsCameraDepthTexture = false;
        pipeline.supportsCameraOpaqueTexture = false;
        pipeline.shadowDistance = 0f;
        var settings = new SerializedObject(pipeline);
        // The game has no Light components: no lighting or shadow work at all.
        settings.FindProperty("m_MainLightRenderingMode").intValue = (int)LightRenderingMode.Disabled;
        settings.FindProperty("m_MainLightShadowsSupported").boolValue = false;
        settings.FindProperty("m_AdditionalLightsRenderingMode").intValue = (int)LightRenderingMode.Disabled;
        settings.FindProperty("m_AdditionalLightShadowsSupported").boolValue = false;
        settings.FindProperty("m_SoftShadowsSupported").boolValue = false;
        settings.FindProperty("m_SupportsTerrainHoles").boolValue = false;
        settings.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(pipeline);
        return pipeline;
    }

    private static void AssignPipeline(UniversalRenderPipelineAsset pipeline, StringBuilder report)
    {
        if (GraphicsSettings.defaultRenderPipeline != pipeline)
        {
            GraphicsSettings.defaultRenderPipeline = pipeline;
            report.AppendLine("Assigned the pipeline in Graphics settings");
        }

        var qualitySettings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
        var levels = qualitySettings.FindProperty("m_QualitySettings");
        for (int i = 0; i < levels.arraySize; i++)
        {
            var level = levels.GetArrayElementAtIndex(i);
            var custom = level.FindPropertyRelative("customRenderPipeline");
            if (custom.objectReferenceValue != pipeline)
            {
                custom.objectReferenceValue = pipeline;
                report.AppendLine("Assigned the pipeline in quality level " + level.FindPropertyRelative("name").stringValue);
            }
        }
        qualitySettings.ApplyModifiedPropertiesWithoutUndo();
    }
}
