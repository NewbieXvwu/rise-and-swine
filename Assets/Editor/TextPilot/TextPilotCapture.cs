using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Local E6 evidence for the T1 sample set. Each sample is cloned into an
// isolated layer, rendered at 1920x1080 and 3840x2160 for all eight locales,
// once through the legacy TextMesh and once through the TMP bridge.
public static class TextPilotCapture
{
	private const int Layer = 30;
	private sealed class Sample
	{
		public string Name;
		public string AssetPath;
		public string ObjectPath;
		public string TextKey;
		public bool Scene;
	}

	private static readonly Sample[] Samples =
	{
		new Sample { Name = "main-menu", AssetPath = "Assets/Scene/Scenes/UI/MainMenu.unity", ObjectPath = "LootWheel/SkeletonUtility-Root/root/BN_Shake/TitleRibbon/Text_1", TextKey = "LOOT_WHEEL_TITLE", Scene = true },
		new Sample { Name = "counter", AssetPath = "Assets/Prefab/PartButton.prefab", ObjectPath = "PartButton/PartCount", TextKey = "12" },
		new Sample { Name = "tooltip", AssetPath = "Assets/Resources/ui/tooltip.prefab", ObjectPath = "tooltip/Popup/InfoText", TextKey = "CR_CUP_DESCRIPTION" },
		new Sample { Name = "leaderboard-depth", AssetPath = "Assets/Prefab/LeaderboardEntry.prefab", ObjectPath = "LeaderboardEntry/RankLabel", TextKey = "1" },
		new Sample { Name = "currency", AssetPath = "Assets/Prefab/InGameLevelCompleteMenu.prefab", ObjectPath = "InGameLevelCompleteMenu/ControlsPanel/DoubleRewardButton/Root/SkeletonUtility-Root/root/EpicWow/DoubleRewardButton/Button/SnoutCoins", TextKey = "+999" },
	};

	public static string Capture(string outputRoot)
	{
		Directory.CreateDirectory(outputRoot);
		Dictionary<string, string> fonts = LoadFonts();
		Dictionary<string, string> translations = LoadTranslations();
		Scene preview = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
		GameObject cameraObject = new GameObject("TextPilotCamera");
		SceneManager.MoveGameObjectToScene(cameraObject, preview);
		Camera camera = cameraObject.AddComponent<Camera>();
		camera.enabled = true;
		camera.orthographic = true;
		camera.clearFlags = CameraClearFlags.SolidColor;
		camera.backgroundColor = new Color(0.16f, 0.16f, 0.16f, 1f);
		camera.cullingMask = 1 << Layer;
		camera.nearClipPlane = 0.01f;
		camera.farClipPlane = 100f;
		camera.allowHDR = false;
		camera.allowMSAA = false;
		var savedCameras = new List<KeyValuePair<Camera, bool>>();
		foreach (Camera other in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
		{
			if (other != camera)
			{
				savedCameras.Add(new KeyValuePair<Camera, bool>(other, other.enabled));
				other.enabled = false;
			}
		}
		try
		{
			foreach (Sample sample in Samples)
			{
				GameObject sourceRoot = sample.Scene ? LoadSceneObject(sample) : LoadPrefabObject(sample);
				if (sourceRoot == null)
				{
					Debug.LogError("Text pilot capture sample missing: " + sample.Name);
					continue;
				}
				SceneManager.MoveGameObjectToScene(sourceRoot, preview);
				sourceRoot.transform.position = Vector3.zero;
				SetLayer(sourceRoot, Layer);
				foreach (string locale in new[] { "en-EN", "fr-FR", "it-IT", "de-DE", "es-ES", "zh-CN", "zh-TW", "ja-JP" })
				{
					ApplyLocale(sourceRoot, sample, locale, fonts, translations);
					TextMeshProBridge[] bridges = sourceRoot.GetComponentsInChildren<TextMeshProBridge>(true);
					if (bridges.Length == 0)
					{
						Debug.LogError("Text pilot capture has no bridge: " + sample.Name);
						continue;
					}
					foreach (TextMeshProBridge bridge in bridges)
					{
						bridge.SetConverted(true);
					}
					Bounds bounds = Bounds(sourceRoot);
					Frame(camera, bounds);
					foreach (TextMeshProBridge bridge in bridges)
					{
						bridge.SetConverted(false);
					}
					string directory = Path.Combine(outputRoot, locale, sample.Name);
					Directory.CreateDirectory(directory);
					Render(camera, Path.Combine(directory, "before_1920x1080.png"), 1920, 1080);
					Render(camera, Path.Combine(directory, "before_3840x2160.png"), 3840, 2160);
					foreach (TextMeshProBridge bridge in bridges)
					{
						bridge.SetConverted(true);
					}
					Render(camera, Path.Combine(directory, "after_1920x1080.png"), 1920, 1080);
					Render(camera, Path.Combine(directory, "after_3840x2160.png"), 3840, 2160);
				}
				Object.DestroyImmediate(sourceRoot);
			}
		}
		finally
		{
			foreach (KeyValuePair<Camera, bool> entry in savedCameras)
			{
				if (entry.Key != null)
				{
					entry.Key.enabled = entry.Value;
				}
			}
			Object.DestroyImmediate(cameraObject);
		}
		AssetDatabase.Refresh();
		return outputRoot;
	}

	private static GameObject LoadPrefabObject(Sample sample)
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(sample.AssetPath);
		if (prefab == null)
		{
			return null;
		}
		Transform target = prefab.transform.Find(sample.ObjectPath);
		if (target == null && sample.ObjectPath.StartsWith(prefab.name + "/", System.StringComparison.Ordinal))
		{
			target = prefab.transform.Find(sample.ObjectPath.Substring(prefab.name.Length + 1));
		}
		if (target == null)
		{
			return null;
		}
		GameObject clone = Object.Instantiate(target.gameObject);
		clone.name = sample.Name;
		return clone;
	}

	private static GameObject LoadSceneObject(Sample sample)
	{
		Scene scene = EditorSceneManager.OpenScene(sample.AssetPath, OpenSceneMode.Additive);
		GameObject clone = null;
		try
		{
			foreach (GameObject root in scene.GetRootGameObjects())
			{
				Transform target = root.transform.Find(sample.ObjectPath);
				if (target == null && sample.ObjectPath.Contains("/"))
				{
					target = root.transform.Find(sample.ObjectPath.Substring(sample.ObjectPath.IndexOf('/') + 1));
				}
				if (target != null)
				{
					clone = Object.Instantiate(target.gameObject);
					clone.name = sample.Name;
					break;
				}
			}
		}
		finally
		{
			if (scene.IsValid() && scene.isLoaded)
			{
				EditorSceneManager.CloseScene(scene, true);
			}
		}
		return clone;
	}

	private static void ApplyLocale(GameObject root, Sample sample, string locale, Dictionary<string, string> fonts, Dictionary<string, string> translations)
	{
		Font font = null;
		if (fonts.TryGetValue(locale, out string fontName))
		{
			font = Resources.Load<Font>("Localization/Fonts/" + fontName);
		}
		string text = translations.TryGetValue(locale + "/" + sample.TextKey, out string localized) ? localized : sample.TextKey;
		foreach (TextMesh source in root.GetComponentsInChildren<TextMesh>(true))
		{
			source.text = text;
			if (font != null)
			{
				Renderer renderer = source.GetComponent<Renderer>();
				Color color = renderer != null && renderer.sharedMaterial != null ? renderer.sharedMaterial.color : source.color;
				source.font = font;
				if (renderer != null && font.material != null)
				{
					Material copy = new Material(font.material);
					copy.color = color;
					renderer.sharedMaterial = copy;
				}
			}
		}
		foreach (TextMeshProBridge bridge in root.GetComponentsInChildren<TextMeshProBridge>(true))
		{
			bridge.Refresh();
		}
	}

	private static Bounds Bounds(GameObject root)
	{
		TextMeshProBridge bridge = root.GetComponentInChildren<TextMeshProBridge>(true);
		Transform target = bridge != null && bridge.Target != null ? bridge.Target.transform : null;
		Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
		Bounds bounds = new Bounds(root.transform.position, Vector3.zero);
		bool first = true;
		foreach (Renderer renderer in renderers)
		{
			if (target != null && renderer.transform.IsChildOf(target))
			{
				continue;
			}
			if (first)
			{
				bounds = renderer.bounds;
				first = false;
			}
			else
			{
				bounds.Encapsulate(renderer.bounds);
			}
		}
		return bounds;
	}

	private static void Frame(Camera camera, Bounds bounds)
	{
		float aspect = 16f / 9f;
		float size = Mathf.Max(bounds.extents.y * 1.35f, bounds.extents.x / aspect * 1.2f);
		camera.orthographicSize = Mathf.Max(0.05f, size);
		camera.transform.position = new Vector3(bounds.center.x, bounds.center.y, -10f);
	}

	private static void Render(Camera camera, string path, int width, int height)
	{
		var texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
		camera.aspect = (float)width / height;
		camera.targetTexture = texture;
		camera.Render();
		RenderTexture.active = texture;
		var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
		image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
		image.Apply();
		File.WriteAllBytes(path, image.EncodeToPNG());
		RenderTexture.active = null;
		camera.targetTexture = null;
		Object.DestroyImmediate(texture);
		Object.DestroyImmediate(image);
	}

	private static void SetLayer(GameObject root, int layer)
	{
		foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
		{
			transform.gameObject.layer = layer;
		}
	}

	private static Dictionary<string, string> LoadFonts()
	{
		var result = new Dictionary<string, string>();
		XDocument document = XDocument.Load("Assets/Resources/localization/localization_data.bytes");
		foreach (XElement language in document.Root.Element("languages").Elements())
		{
			result[language.Name.LocalName] = language.Element("font").Value;
		}
		return result;
	}

	private static Dictionary<string, string> LoadTranslations()
	{
		var result = new Dictionary<string, string>();
		XDocument document = XDocument.Load("Assets/Resources/localization/localization_data.bytes");
		foreach (XElement text in document.Root.Elements("text"))
		{
			string id = text.Element("text_id").Value;
			foreach (XElement language in text.Elements())
			{
				if (language.Name == "text_id" || language.Name == "description")
				{
					continue;
				}
				if (!string.IsNullOrEmpty(language.Value))
				{
					result[language.Name.LocalName + "/" + id] = language.Value;
				}
			}
		}
		return result;
	}
}
