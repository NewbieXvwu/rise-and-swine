using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class TextPilotTests
{
	private static readonly string[] Prefabs =
	{
		"Assets/Prefab/PartButton.prefab",
		"Assets/Resources/ui/tooltip.prefab",
		"Assets/Prefab/LeaderboardEntry.prefab",
		"Assets/Prefab/InGameLevelCompleteMenu.prefab",
	};

	[Test]
	public void CatalogCoversEveryLocaleWithGameFonts()
	{
		ScriptableObject catalog = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/TextMesh Pro/Resources/WorldTextCatalog.asset");
		Assert.That(catalog, Is.Not.Null);
		var serialized = new SerializedObject(catalog);
		SerializedProperty presets = serialized.FindProperty("m_Presets");
		Assert.That(presets, Is.Not.Null);
		Assert.That(presets.arraySize, Is.EqualTo(8));
		var locales = new HashSet<string>();
		for (int i = 0; i < presets.arraySize; i++)
		{
			Object preset = presets.GetArrayElementAtIndex(i).objectReferenceValue;
			Assert.That(preset, Is.Not.Null);
			var presetObject = new SerializedObject(preset);
			string locale = presetObject.FindProperty("Locale").stringValue;
			Font source = presetObject.FindProperty("SourceFont").objectReferenceValue as Font;
			Object fontAsset = presetObject.FindProperty("FontAsset").objectReferenceValue;
			Assert.That(locales.Add(locale), Is.True, "Duplicate locale " + locale);
			Assert.That(source, Is.Not.Null, locale + " has no source Font");
			Assert.That(fontAsset, Is.Not.Null, locale + " has no TMP font asset");
			Assert.That(fontAsset.GetType().Name, Is.EqualTo("TMP_FontAsset"));
			string path = AssetDatabase.GetAssetPath(source);
			Assert.That(path.StartsWith("Assets/Font/") || path.StartsWith("Assets/Resources/localization/fonts/"), Is.True, "Unexpected source font " + path);
			Assert.That(path.Contains("Liberation"), Is.False);
		}
		Assert.That(locales, Is.EquivalentTo(new[] { "en-EN", "fr-FR", "it-IT", "de-DE", "es-ES", "zh-CN", "zh-TW", "ja-JP" }));
	}

	[Test]
	public void TmpSettingsUseTheGameFont()
	{
		ScriptableObject settings = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/TextMesh Pro/Resources/TMP Settings.asset");
		Assert.That(settings, Is.Not.Null);
		var serialized = new SerializedObject(settings);
		Object font = serialized.FindProperty("m_defaultFontAsset").objectReferenceValue;
		Assert.That(font, Is.Not.Null);
		Assert.That(AssetDatabase.GetAssetPath(font), Does.Contain("WorldText"));
		Assert.That(AssetDatabase.FindAssets("LiberationSans", new[] { "Assets" }), Is.Empty);
	}

	[Test]
	public void ConvertedPrefabsKeepLegacySurfaceAndAddOnlyTheBridge()
	{
		foreach (string path in Prefabs)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			Assert.That(prefab, Is.Not.Null, path);
			MonoBehaviour bridge = FindByTypeName(prefab, "TextMeshProBridge");
			Assert.That(bridge, Is.Not.Null, path + " has no bridge");
			var serialized = new SerializedObject(bridge);
			TextMesh source = serialized.FindProperty("m_Source").objectReferenceValue as TextMesh;
			Object target = serialized.FindProperty("m_Target").objectReferenceValue;
			Assert.That(source, Is.Not.Null, path + " lost its TextMesh source");
			Assert.That(target, Is.Not.Null, path + " has no TMP target");
			Assert.That(source.GetComponent<TextMesh>(), Is.Not.Null);
			Transform tmp = source.transform.Find("TMP");
			Assert.That(tmp, Is.Not.Null, path + " has no TMP child");
			Assert.That(tmp.GetComponents<Collider>(), Is.Empty, path + " added a hit region");
			Assert.That(FindByTypeName(prefab, "TextMeshPro"), Is.Not.Null);
		}
	}

	[Test]
	public void DepthLabelKeepsTheDepthTestedMaterial()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/LeaderboardEntry.prefab");
		MonoBehaviour bridge = FindByTypeName(prefab, "TextMeshProBridge");
		var serialized = new SerializedObject(bridge);
		Material material = serialized.FindProperty("m_Material").objectReferenceValue as Material;
		Assert.That(material, Is.Not.Null);
		Assert.That(material.shader.name, Is.EqualTo("Rise and Swine/World Text Depth"));
		TextMesh source = serialized.FindProperty("m_Source").objectReferenceValue as TextMesh;
		Assert.That(material.renderQueue, Is.EqualTo(source.GetComponent<Renderer>().sharedMaterial.renderQueue));
	}

	[Test]
	public void MainMenuSceneContainsTheBridgeWithoutRenamingAnything()
	{
		string scene = System.IO.File.ReadAllText("Assets/Scene/Scenes/UI/MainMenu.unity");
		string bridgeGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/Scripts/Assembly-CSharp/Desktop/TextPilot/TextMeshProBridge.cs")));
		string localeGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/Scripts/Assembly-CSharp/TextMeshLocale.cs")));
		Assert.That(scene, Does.Contain(bridgeGuid));
		Assert.That(scene, Does.Contain(localeGuid));
	}

	private static MonoBehaviour FindByTypeName(GameObject root, string typeName)
	{
		foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (behaviour != null && behaviour.GetType().Name == typeName)
			{
				return behaviour;
			}
		}
		return null;
	}
}
