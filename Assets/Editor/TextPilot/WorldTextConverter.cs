using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// T1 sample migration. This is deliberately an overlay on the legacy TextMesh,
// not a field/type rewrite: the shared scripts and their serialized references
// stay valid, and the bridge mirrors their runtime changes into TMP. T2 can
// remove the legacy renderer and change the script fields once every consumer
// has a TMP path.
public static class WorldTextConverter
{
	private const string CatalogPath = "Assets/TextMesh Pro/Resources/WorldTextCatalog.asset";
	private const string MaterialDirectory = "Assets/TextMesh Pro/Resources/Fonts & Materials/WorldText/Materials";
	private const string DepthShaderPath = "Assets/TextMesh Pro/Shaders/WorldTextDepth.shader";

	private sealed class Sample
	{
		public string AssetPath;
		public string ObjectPath;
		public string Category;
		public bool Scene;
		public bool DepthTested;
		public float FontSizeScale = 1f;
		public float CharacterSizeScale = 1f;
		public Vector3 Offset;
	}

	private static readonly Sample[] Samples =
	{
		new Sample { AssetPath = "Assets/Scene/Scenes/UI/MainMenu.unity", ObjectPath = "LootWheel/SkeletonUtility-Root/root/BN_Shake/TitleRibbon/Text_1", Category = "main-menu", Scene = true, CharacterSizeScale = 1.0f, Offset = new Vector3(0f, 0.5f, 0f) },
		new Sample { AssetPath = "Assets/Scene/Scenes/UI/MainMenu.unity", ObjectPath = "LootWheel/SkeletonUtility-Root/root/BN_Shake/TitleRibbon/Text_1/Text_1", Category = "main-menu-shadow", Scene = true, CharacterSizeScale = 1.0f, Offset = new Vector3(0f, 0.5f, 0f) },
		new Sample { AssetPath = "Assets/Prefab/PartButton.prefab", ObjectPath = "PartButton/PartCount", Category = "counter", CharacterSizeScale = 1.0f, Offset = new Vector3(-0.015f, 0.10f, 0f) },
		new Sample { AssetPath = "Assets/Resources/ui/tooltip.prefab", ObjectPath = "tooltip/Popup/InfoText", Category = "tooltip", CharacterSizeScale = 1f, Offset = new Vector3(0f, 0.4f, 0f) },
		new Sample { AssetPath = "Assets/Prefab/LeaderboardEntry.prefab", ObjectPath = "LeaderboardEntry/RankLabel", Category = "leaderboard-depth", DepthTested = true, CharacterSizeScale = 1.05f, Offset = new Vector3(0f, 0.636f, 0f) },
		new Sample { AssetPath = "Assets/Prefab/LeaderboardEntry.prefab", ObjectPath = "LeaderboardEntry/RankLabel/Shadow", Category = "leaderboard-shadow", CharacterSizeScale = 1.05f, Offset = new Vector3(0f, 0.636f, 0f) },
		new Sample { AssetPath = "Assets/Prefab/InGameLevelCompleteMenu.prefab", ObjectPath = "InGameLevelCompleteMenu/ControlsPanel/DoubleRewardButton/Root/SkeletonUtility-Root/root/EpicWow/DoubleRewardButton/Button/SnoutCoins/Text", Category = "currency", CharacterSizeScale = 0.9f },
		new Sample { AssetPath = "Assets/Prefab/InGameLevelCompleteMenu.prefab", ObjectPath = "InGameLevelCompleteMenu/ControlsPanel/DoubleRewardButton/Root/SkeletonUtility-Root/root/EpicWow/DoubleRewardButton/Button/SnoutCoins/TextShadow", Category = "currency-shadow", CharacterSizeScale = 0.9f },
	};

	[MenuItem("Rise and Swine/World Text/Convert T1 Samples")]
	public static void ConvertSamples()
	{
		WorldTextFontCatalog catalog = AssetDatabase.LoadAssetAtPath<WorldTextFontCatalog>(CatalogPath);
		if (catalog == null || catalog.Presets.Count == 0)
		{
			Debug.LogError("World text catalog is missing; run Rebuild Font Presets first.");
			return;
		}
		EnsureDepthShader();
		if (!AssetDatabase.IsValidFolder(MaterialDirectory))
		{
			Directory.CreateDirectory(MaterialDirectory);
			AssetDatabase.Refresh();
		}
		foreach (Sample sample in Samples)
		{
			if (sample.Scene)
			{
				ConvertScene(sample, catalog);
			}
			else
			{
				ConvertPrefab(sample, catalog);
			}
		}
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
	}

	private static void ConvertPrefab(Sample sample, WorldTextFontCatalog catalog)
	{
		GameObject root = PrefabUtility.LoadPrefabContents(sample.AssetPath);
		try
		{
			if (ConvertObject(root, sample, catalog))
			{
				PrefabUtility.SaveAsPrefabAsset(root, sample.AssetPath);
			}
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(root);
		}
	}

	private static void ConvertScene(Sample sample, WorldTextFontCatalog catalog)
	{
		Scene scene = EditorSceneManager.OpenScene(sample.AssetPath, OpenSceneMode.Single);
		bool changed = false;
		foreach (GameObject root in scene.GetRootGameObjects())
		{
			changed |= ConvertObject(root, sample, catalog);
		}
		if (changed)
		{
			EditorSceneManager.MarkSceneDirty(scene);
			EditorSceneManager.SaveScene(scene);
		}
	}

	private static bool ConvertObject(GameObject root, Sample sample, WorldTextFontCatalog catalog)
	{
		Transform owner = FindPath(root.transform, sample.ObjectPath);
		if (owner == null)
		{
			Debug.LogError("World text sample missing: " + sample.AssetPath + " :: " + sample.ObjectPath);
			return false;
		}
		TextMesh source = owner.GetComponent<TextMesh>();
		if (source == null)
		{
			Debug.LogError("World text sample has no TextMesh: " + sample.AssetPath + " :: " + sample.ObjectPath);
			return false;
		}
		TextMeshProBridge bridge = owner.GetComponent<TextMeshProBridge>();
		Transform targetTransform = owner.Find("TMP");
		if (targetTransform == null)
		{
			var targetObject = new GameObject("TMP");
			targetObject.transform.SetParent(owner, false);
			targetTransform = targetObject.transform;
		}
		TextMeshPro target = targetTransform.GetComponent<TextMeshPro>();
		if (target == null)
		{
			target = targetTransform.gameObject.AddComponent<TextMeshPro>();
		}
		WorldTextFontPreset preset = catalog.Find(source.font) ?? catalog.Find("en-EN");
		if (preset == null)
		{
			preset = AssetDatabase.LoadAssetAtPath<WorldTextFontPreset>("Assets/TextMesh Pro/Resources/WorldText/en-EN.asset");
		}
		if (preset == null)
		{
			Debug.LogError("No world text preset for " + sample.ObjectPath + " (source font: " + (source.font != null ? source.font.name : "null") + ", catalog: " + catalog.Presets.Count + ")");
			return false;
		}
		Material material = CreateMaterial(sample, source, preset);
		if (bridge == null)
		{
			bridge = owner.gameObject.AddComponent<TextMeshProBridge>();
		}
		bridge.Configure(source, target, catalog, null, material, sample.FontSizeScale, sample.CharacterSizeScale, sample.Offset);
		Renderer sourceRenderer = source.GetComponent<Renderer>();
		if (sourceRenderer != null)
		{
			sourceRenderer.enabled = false;
		}
		Debug.Log("Converted world text " + sample.Category + ": " + sample.AssetPath + " :: " + sample.ObjectPath + " using " + preset.FontAsset.name);
		return true;
	}

	private static Transform FindPath(Transform root, string path)
	{
		Transform direct = root.Find(path);
		if (direct != null)
		{
			return direct;
		}
		string suffix = root.name + "/";
		if (path.StartsWith(suffix, System.StringComparison.Ordinal))
		{
			direct = root.Find(path.Substring(suffix.Length));
			if (direct != null)
			{
				return direct;
			}
		}
		int slash = path.IndexOf('/');
		if (slash >= 0)
		{
			direct = root.Find(path.Substring(slash + 1));
			if (direct != null)
			{
				return direct;
			}
		}
		foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
		{
			if (candidate == root)
			{
				continue;
			}
			string relative = candidate.name;
			Transform parent = candidate.parent;
			while (parent != null && parent != root)
			{
				relative = parent.name + "/" + relative;
				parent = parent.parent;
			}
			if (relative == path || path.EndsWith("/" + relative, System.StringComparison.Ordinal))
			{
				return candidate;
			}
		}
		return null;
	}

	private static Material CreateMaterial(Sample sample, TextMesh source, WorldTextFontPreset preset)
	{
		string path = MaterialDirectory + "/" + sample.Category + ".mat";
		Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
		Shader shader = sample.DepthTested ? Shader.Find("Rise and Swine/World Text Depth") : Shader.Find("TextMeshPro/Distance Field");
		if (shader == null)
		{
			Debug.LogError("World text shader missing for " + sample.Category);
			shader = preset.FontAsset.material.shader;
		}
		if (material == null)
		{
			material = new Material(shader);
			AssetDatabase.CreateAsset(material, path);
		}
		material.shader = shader;
		material.CopyPropertiesFromMaterial(preset.FontAsset.material);
		material.SetTexture("_MainTex", preset.FontAsset.atlasTextures[0]);
		Renderer sourceRenderer = source.GetComponent<Renderer>();
		if (sourceRenderer != null && sourceRenderer.sharedMaterial != null)
		{
			material.renderQueue = sourceRenderer.sharedMaterial.renderQueue;
			if (sourceRenderer.sharedMaterial.HasProperty("_Color"))
			{
				material.SetColor("_FaceColor", sourceRenderer.sharedMaterial.GetColor("_Color"));
			}
		}
		material.name = "WorldText " + sample.Category;
		EditorUtility.SetDirty(material);
		return material;
	}

	private static void EnsureDepthShader()
	{
		if (AssetDatabase.LoadAssetAtPath<Shader>(DepthShaderPath) != null)
		{
			return;
		}
		string sourcePath = "Assets/TextMesh Pro/Shaders/TMP_SDF.shader";
		string text = File.ReadAllText(sourcePath);
		text = text.Replace("Shader \"TextMeshPro/Distance Field\"", "Shader \"Rise and Swine/World Text Depth\"");
		text = text.Replace("ZTest [unity_GUIZTestMode]", "ZTest LEqual");
		File.WriteAllText(DepthShaderPath, text);
		AssetDatabase.ImportAsset(DepthShaderPath);
	}
}
