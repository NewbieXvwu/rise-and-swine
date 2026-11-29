using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Moves the project from the Built-in Render Pipeline to URP, and can be run
// again at any time: it only changes what differs from the target state.
//
//   unity command script eval 'return UrpMigration.Run();' --project-path <project>
//   (or Tools > Rise and Swine > Set Up URP)
//
// 1. Creates the URP asset and its Universal Renderer under
//    Assets/Settings/Rendering, set up for this unlit 2D game: no HDR, no
//    lights or shadows, no depth or opaque texture, no post-processing, 4x
//    MSAA (DesktopGraphicsPipeline applies the player's choice at run time),
//    and the RCAS renderer feature. Assigns it in Graphics and in every
//    quality level.
// 2. Converts every camera in the build scenes and prefabs to a URP camera
//    stack that draws what the Built-in pipeline drew. Built-in drew every
//    camera in depth order, each with its own clear flags; URP draws Base
//    cameras, each followed by the Overlay cameras of its stack. So a camera
//    that cleared colour (Skybox or Solid Color) becomes a Base camera, a
//    camera that cleared only depth (or nothing) becomes an Overlay camera
//    that clears depth (or not), and each overlay joins the stack of the Base
//    camera that drew just before it, in depth order. Culling masks,
//    orthographic sizes and viewport rects stay on the Camera components.
//    Overlay cameras from another scene are stacked at run time by
//    OverlayCameraStacking.
public static class UrpMigration
{
    public const string Folder = "Assets/Settings/Rendering";
    public const string PipelineAssetPath = Folder + "/UniversalRenderPipeline.asset";
    public const string RendererPath = Folder + "/UniversalRenderer.asset";
    private const string RcasShaderPath = "Assets/Shader/RS_DesktopPost.shader";

    private static readonly string[] CameraPrefabs =
    {
        "Assets/Prefab/CameraSystem.prefab",
        "Assets/Prefab/AchievementPopup.prefab",
    };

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
        ConvertCameras(report);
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

        var rcas = rendererData.rendererFeatures.OfType<RcasRendererFeature>().FirstOrDefault();
        if (rcas == null)
        {
            rcas = ScriptableObject.CreateInstance<RcasRendererFeature>();
            rcas.name = "RCAS";
            AssetDatabase.AddObjectToAsset(rcas, rendererData);
            rendererData.rendererFeatures.Add(rcas);
            var features = new SerializedObject(rendererData);
            var maps = features.FindProperty("m_RendererFeatureMap");
            maps.arraySize = rendererData.rendererFeatures.Count;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rcas, out string _, out long localId);
            maps.GetArrayElementAtIndex(maps.arraySize - 1).longValue = localId;
            features.ApplyModifiedPropertiesWithoutUndo();
            report.AppendLine("Added the RCAS renderer feature");
        }
        var rcasObject = new SerializedObject(rcas);
        rcasObject.FindProperty("m_shader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>(RcasShaderPath);
        rcasObject.ApplyModifiedPropertiesWithoutUndo();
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

    private static void ConvertCameras(StringBuilder report)
    {
        foreach (EditorBuildSettingsScene buildScene in EditorBuildSettings.scenes)
        {
            Scene scene = EditorSceneManager.OpenScene(buildScene.path, OpenSceneMode.Single);
            var cameras = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Camera>(true)).ToList();
            if (cameras.Count == 0)
                continue;
            if (ConvertGroup(cameras, buildScene.path, report))
                EditorSceneManager.SaveScene(scene);
        }

        foreach (string path in CameraPrefabs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (ConvertGroup(root.GetComponentsInChildren<Camera>(true).ToList(), path, report))
                    PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }

    // Converts the cameras of one scene or prefab; true if anything changed.
    private static bool ConvertGroup(List<Camera> cameras, string owner, StringBuilder report)
    {
        bool changed = false;
        var screenCameras = cameras.Where(camera => camera.targetTexture == null).OrderBy(camera => camera.depth).ToList();
        foreach (Camera camera in cameras)
        {
            bool overlay = camera.clearFlags == CameraClearFlags.Depth || camera.clearFlags == CameraClearFlags.Nothing;
            if (!camera.TryGetComponent<UniversalAdditionalCameraData>(out var data))
            {
                data = camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
                changed = true;
            }
            var serialized = new SerializedObject(data);
            changed |= Set(serialized, "m_CameraType", (int)(overlay ? CameraRenderType.Overlay : CameraRenderType.Base));
            changed |= Set(serialized, "m_ClearDepth", camera.clearFlags != CameraClearFlags.Nothing);
            changed |= Set(serialized, "m_RenderPostProcessing", false);
            changed |= Set(serialized, "m_Antialiasing", (int)AntialiasingMode.None);
            changed |= Set(serialized, "m_RenderShadows", false);
            changed |= Set(serialized, "m_RequiresDepthTextureOption", (int)CameraOverrideOption.Off);
            changed |= Set(serialized, "m_RequiresOpaqueTextureOption", (int)CameraOverrideOption.Off);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        foreach (Camera camera in screenCameras)
        {
            var data = camera.GetComponent<UniversalAdditionalCameraData>();
            if (data.renderType != CameraRenderType.Base)
                continue;
            float nextBaseDepth = screenCameras
                .Where(other => other.depth > camera.depth && other.GetComponent<UniversalAdditionalCameraData>().renderType == CameraRenderType.Base)
                .Select(other => other.depth)
                .DefaultIfEmpty(float.PositiveInfinity)
                .Min();
            List<Camera> stack = screenCameras
                .Where(other => other.depth > camera.depth && other.depth < nextBaseDepth && other.GetComponent<UniversalAdditionalCameraData>().renderType == CameraRenderType.Overlay)
                .ToList();
            if (!data.cameraStack.SequenceEqual(stack))
            {
                data.cameraStack.Clear();
                data.cameraStack.AddRange(stack);
                EditorUtility.SetDirty(data);
                changed = true;
            }
            report.AppendLine(owner + ": " + camera.name + " (Base, depth " + camera.depth + ")" + string.Concat(stack.Select(other => " + " + other.name + " (Overlay, depth " + other.depth + ")")));
        }

        foreach (Camera camera in screenCameras.Where(camera => camera.GetComponent<UniversalAdditionalCameraData>().renderType == CameraRenderType.Overlay))
        {
            bool stacked = screenCameras.Any(other => other.GetComponent<UniversalAdditionalCameraData>().renderType == CameraRenderType.Base && other.GetComponent<UniversalAdditionalCameraData>().cameraStack.Contains(camera));
            if (!stacked)
                report.AppendLine(owner + ": " + camera.name + " (Overlay, depth " + camera.depth + ") has no Base camera here; stacked at run time");
        }

        return changed;
    }

    private static bool Set(SerializedObject serialized, string name, int value)
    {
        SerializedProperty property = serialized.FindProperty(name);
        if (property == null)
            throw new System.InvalidOperationException("UniversalAdditionalCameraData has no field " + name);
        if (property.intValue == value)
            return false;
        property.intValue = value;
        return true;
    }

    private static bool Set(SerializedObject serialized, string name, bool value)
    {
        SerializedProperty property = serialized.FindProperty(name);
        if (property == null)
            throw new System.InvalidOperationException("UniversalAdditionalCameraData has no field " + name);
        if (property.boolValue == value)
            return false;
        property.boolValue = value;
        return true;
    }
}
