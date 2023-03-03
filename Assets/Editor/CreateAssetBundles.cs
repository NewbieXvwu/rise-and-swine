using UnityEditor;
using System.IO;

public class CreateAssetBundles
{
    private static readonly string ASSET_BUNDLE_DIRECTORY = "Assets/StreamingAssets/AssetBundles";

    [MenuItem("Assets/Build AssetBundles")]
    static void BuildAllAssetBundles()
    {
        if (!Directory.Exists(ASSET_BUNDLE_DIRECTORY)) Directory.CreateDirectory(ASSET_BUNDLE_DIRECTORY);
        BuildPipeline.BuildAssetBundles(ASSET_BUNDLE_DIRECTORY, BuildAssetBundleOptions.None, EditorUserBuildSettings.activeBuildTarget);
    }
}