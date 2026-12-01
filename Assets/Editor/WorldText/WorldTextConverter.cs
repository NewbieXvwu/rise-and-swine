using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore;

// Replaces legacy TextMesh components with TextMeshPro ones that look and lay
// out the same, in two steps around the code change that retypes the fields
// pointing at them:
//
//   1. With the old field types compiled:
//      unity command script eval 'return WorldTextConverter.CaptureReferences();' --project-path <project>
//      records every serialized reference to the texts and their transforms,
//      in the asset itself and in every asset that depends on it, to
//      Library/WorldText/references.json. Once a field is retyped Unity can
//      no longer read a reference to a TextMesh from it.
//   2. With the new field types:
//      unity command script eval 'return WorldTextConverter.Convert();' --project-path <project>
//      replaces each text and points the recorded references at the new
//      components, then checks every one of them (Verify).
//
// For each text: the TextMesh goes and a TextMeshPro takes its place in the
// component list, on the same GameObject and MeshRenderer, so the renderer's
// sorting layer and order, enabled state and every reference to the renderer
// and the GameObject stay as they were. Unity turns the Transform into a
// RectTransform; its local position, rotation and scale are restored, and its
// rect is a point at the pivot, which is where the legacy text was anchored.
// WorldTextLayout carries the TextMesh anchor and alignment. Size and line
// spacing are converted exactly (fontSize = font size x characterSize). The
// material becomes a preset of the world text font asset with the legacy
// material's colour, depth test and render queue (see PresetMaterial).
//
// The texts are listed by asset and hierarchy path: this is the pilot set of
// docs/plans/animation-and-text.md (T1).
public static class WorldTextConverter
{
	public const string PresetFolder = "Assets/Material/WorldText";

	private const string CapturePath = "Library/WorldText/references.json";

	private static readonly string[] HeaderProperties = { "m_GameObject", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset" };

	public static readonly (string Asset, string[] Paths)[] PilotTexts =
	{
		("Assets/Scene/Scenes/UI/MainMenu.unity", new[]
		{
			"MainMenuPage/LeftButtons/OptionsGearButton/NotConnectedBubble/Label",
			"MainMenuPage/StartLayout/CakeRaceButton/Locked/LevelIcon/Label",
			"MainMenuPage/StartLayout/CakeRaceButton/Locked/LevelIcon/Label/LabelShadow1",
			"MainMenuPage/StartLayout/CakeRaceButton/Locked/LevelIcon/Label/LabelShadow2",
			"MainMenuPage/StartLayout/CakeRaceButton/Locked/LevelIcon/Label/LabelShadow3",
			"MainMenuPage/StartLayout/CakeRaceButton/Locked/LevelIcon/Label/LabelShadow4",
		}),
		("Assets/Prefab/PartButton.prefab", new[] { "PartButton/PartCount" }),
		("Assets/Prefab/DessertButton.prefab", new[] { "DessertButton/PartCount" }),
		("Assets/Prefab/PartUnavailableButton.prefab", new[] { "PartUnavailableButton/Starlimit" }),
		("Assets/Resources/ui/tooltip.prefab", new[] { "tooltip/Popup/InfoText" }),
		("Assets/Prefab/LeaderboardEntry.prefab", new[] { "LeaderboardEntry/RankLabel", "LeaderboardEntry/RankLabel/Shadow" }),
		("Assets/Prefab/SingleLeaderboardEntry.prefab", new[] { "SingleLeaderboardEntry/RankLabel", "SingleLeaderboardEntry/RankLabel/Shadow" }),
		("Assets/Prefab/LeaderboardDialog.prefab", new[]
		{
			"LeaderboardDialog/SkeletonUtility-Root/root/BN_Shake/PlayerInfoContainer/Trophies/CoinsWonPanel/CoinsLabel",
			"LeaderboardDialog/SkeletonUtility-Root/root/BN_Shake/PlayerInfoContainer/Trophies/CoinsWonPanel/CoinsLabel/Shadow",
		}),
	};

	[Serializable]
	private sealed class Capture
	{
		public List<Reference> references = new List<Reference>();
	}

	// A serialized reference to a converted text or its transform: the
	// property of the holder, in the holder asset, and what it points at.
	[Serializable]
	private sealed class Reference
	{
		public string holderAsset;
		public string holderPath;
		public string holderType;
		public int holderIndex;
		public string property;
		public string targetAsset;
		public string targetPath;
		public string targetKind;
		// A reference to the text of a prefab instance in the holder (a scene,
		// or a prefab that nests the target prefab): where that text is in the
		// holder, as names and as sibling indices from its root. The indices
		// tell apart instances with the same name; the text in the prefab asset
		// would be the wrong object, shared by every instance. Empty for a
		// reference into the prefab asset itself.
		public string instancePath;
		public int[] instanceIndices;

		public override string ToString()
		{
			return holderAsset + ": " + holderPath + " [" + holderType + "]." + property + " -> " + targetAsset + ": " + targetPath + " [" + targetKind + "]";
		}
	}

	[MenuItem("Tools/Rise and Swine/World Text/1. Capture References")]
	private static void CaptureFromMenu()
	{
		Debug.Log(CaptureReferences());
	}

	[MenuItem("Tools/Rise and Swine/World Text/2. Convert Pilot Texts")]
	private static void ConvertFromMenu()
	{
		Debug.Log(Convert());
	}

	public static string CaptureReferences()
	{
		return CaptureReferences(PilotTexts, CapturePath);
	}

	// The texts to convert, by asset and path, and where the capture goes.
	public static string CaptureReferences((string Asset, string[] Paths)[] texts, string capturePath)
	{
		var capture = new Capture();
		foreach ((string asset, string[] paths) in texts)
		{
			var holders = new List<string> { asset };
			holders.AddRange(Dependents(asset));
			foreach (string holder in holders)
			{
				capture.references.AddRange(FindReferences(holder, asset, paths));
			}
		}
		Directory.CreateDirectory(Path.GetDirectoryName(capturePath));
		File.WriteAllText(capturePath, JsonUtility.ToJson(capture, true));
		var report = new StringBuilder("World text references, captured to " + capturePath + "\n");
		foreach (Reference reference in capture.references)
		{
			report.AppendLine("  " + reference);
		}
		return report.ToString();
	}

	public static string Convert()
	{
		return Convert(PilotTexts, CapturePath, PresetFolder);
	}

	public static string Convert((string Asset, string[] Paths)[] texts, string capturePath, string presetFolder)
	{
		if (!File.Exists(capturePath))
		{
			throw new InvalidOperationException("Run CaptureReferences first, with the old field types compiled.");
		}
		var capture = JsonUtility.FromJson<Capture>(File.ReadAllText(capturePath));
		var report = new StringBuilder("World text conversion\n");
		foreach ((string asset, string[] paths) in texts)
		{
			Edit(asset, roots =>
			{
				var touched = new List<UnityEngine.Object>();
				// Parents first, so that a shadow's position is restored under
				// its parent's final transform.
				foreach (string path in paths.OrderBy(p => p.Count(c => c == '/')))
				{
					GameObject owner = Find(roots, path);
					if (owner == null)
					{
						throw new InvalidOperationException(asset + " has no " + path);
					}
					report.AppendLine("  " + asset + ": " + ConvertText(owner, path, presetFolder));
					touched.Add(owner);
					touched.AddRange(owner.GetComponents<Component>());
				}
				// References from the same prefab or scene, before it is saved
				// with them dangling.
				foreach (Reference reference in capture.references.Where(r => r.holderAsset == asset && r.targetAsset == asset))
				{
					touched.Add(Rebind(roots, reference));
					report.AppendLine("  rebound " + reference);
				}
				return touched;
			});
		}
		foreach (IGrouping<string, Reference> holder in capture.references.Where(r => r.holderAsset != r.targetAsset).GroupBy(r => r.holderAsset))
		{
			Edit(holder.Key, roots =>
			{
				var touched = new List<UnityEngine.Object>();
				foreach (Reference reference in holder)
				{
					touched.Add(Rebind(roots, reference));
					report.AppendLine("  rebound " + reference);
				}
				return touched;
			});
		}
		AssetDatabase.SaveAssets();
		report.Append(Verify(texts, capturePath));
		return report.ToString();
	}

	public static string Verify()
	{
		return Verify(PilotTexts, CapturePath);
	}

	// Every captured reference points at the converted component, and no
	// converted object has a TextMesh left. A reference is checked from the
	// object it points at (Mismatch), not by resolving the capture again the
	// way Rebind does.
	public static string Verify((string Asset, string[] Paths)[] texts, string capturePath)
	{
		var problems = new List<string>();
		var capture = File.Exists(capturePath) ? JsonUtility.FromJson<Capture>(File.ReadAllText(capturePath)) : new Capture();
		foreach ((string asset, string[] paths) in texts)
		{
			Edit(asset, roots =>
			{
				foreach (string path in paths)
				{
					GameObject owner = Find(roots, path);
					if (owner == null || owner.GetComponent<TextMesh>() != null || owner.GetComponent<TextMeshPro>() == null || owner.GetComponent(LayoutType) == null)
					{
						problems.Add(asset + ": " + path + " is not converted");
					}
					foreach (Animation animation in owner.GetComponents<Animation>())
					{
						foreach (AnimationState state in animation)
						{
							foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(state.clip))
							{
								if (AnimationUtility.GetAnimatedObject(owner, binding) == null)
								{
									problems.Add(asset + ": " + path + ": " + state.clip.name + " animates " + binding.type.Name + "." + binding.propertyName + " at \"" + binding.path + "\", which no longer resolves");
								}
							}
						}
					}
				}
				return null;
			});
		}
		foreach (IGrouping<string, Reference> holder in capture.references.GroupBy(r => r.holderAsset))
		{
			Edit(holder.Key, roots =>
			{
				foreach (Reference reference in holder)
				{
					SerializedProperty property = HolderProperty(roots, reference, out _);
					string mismatch = property == null ? "no such property" : Mismatch(roots, reference, property.objectReferenceValue);
					if (mismatch != null)
					{
						problems.Add(reference + ": " + mismatch);
					}
				}
				return null;
			});
		}
		return problems.Count == 0
			? "Verified: every pilot text is TextMeshPro and all " + capture.references.Count + " references point at it.\n"
			: "Problems:\n  " + string.Join("\n  ", problems) + "\n";
	}

	private static Type LayoutType
	{
		get { return Type.GetType("WorldTextLayout, Assembly-CSharp", true); }
	}

	private static string ConvertText(GameObject owner, string path, string presetFolder)
	{
		var legacy = owner.GetComponent<TextMesh>();
		if (legacy == null)
		{
			throw new InvalidOperationException(path + " has no TextMesh");
		}
		if (PrefabUtility.IsPartOfPrefabInstance(owner))
		{
			throw new InvalidOperationException(path + " is part of a prefab instance; convert the prefab");
		}
		if (legacy.offsetZ != 0f || legacy.fontStyle != FontStyle.Normal || legacy.fontSize != 0)
		{
			throw new InvalidOperationException(path + " uses offsetZ, fontStyle or fontSize, which the pilot does not convert");
		}
		Transform transform = owner.transform;
		Vector3 position = transform.localPosition;
		Quaternion rotation = transform.localRotation;
		Vector3 scale = transform.localScale;
		Renderer renderer = owner.GetComponent<Renderer>();
		Material legacyMaterial = renderer.sharedMaterial;
		Component[] original = owner.GetComponents<Component>();
		Component previous = original[Array.IndexOf(original, legacy) - 1];
		string text = legacy.text;
		TextAnchor anchor = legacy.anchor;
		TextAlignment alignment = legacy.alignment;
		float characterSize = legacy.characterSize;
		float lineSpacing = legacy.lineSpacing;
		bool richText = legacy.richText;
		Color color = legacy.color;
		Font font = legacy.font;

		UnityEngine.Object.DestroyImmediate(legacy, true);
		var tmp = owner.AddComponent<TextMeshPro>();
		var rect = (RectTransform)owner.transform;
		rect.hideFlags = HideFlags.None;
		rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
		rect.sizeDelta = Vector2.zero;
		rect.localPosition = position;
		rect.localRotation = rotation;
		rect.localScale = scale;

		TMP_FontAsset fontAsset = FontAsset(font);
		bool depthTested = IsDepthTested(legacyMaterial);
		tmp.font = fontAsset;
		tmp.fontSharedMaterial = PresetMaterial(legacyMaterial, fontAsset, presetFolder);
		tmp.text = text;
		tmp.fontSize = font.fontSize * characterSize;
		tmp.lineSpacing = (lineSpacing - 1f) * 100f;
		tmp.richText = richText;
		tmp.parseCtrlCharacters = false;
		tmp.textWrappingMode = TextWrappingModes.NoWrap;
		tmp.overflowMode = TextOverflowModes.Overflow;
		tmp.enableAutoSizing = false;
		tmp.isOrthographic = false;
		tmp.extraPadding = false;
		tmp.margin = Vector4.zero;
		// WorldTextLayout kerns the way TextMesh did.
		tmp.fontFeatures = new List<OTL_FeatureTag>();
		tmp.alignment = Alignment(anchor, alignment);
		// The depth-tested legacy shader ignored vertex colour, unless
		// TextMeshLocale swapped in the locale font's own material, which
		// does not (see WorldText.LocaleMaterial).
		tmp.color = depthTested && owner.GetComponent<TextMeshLocale>() == null ? Color.white : color;

		Component layout = owner.AddComponent(LayoutType);
		var serializedLayout = new SerializedObject(layout);
		serializedLayout.FindProperty("anchor").intValue = (int)anchor;
		serializedLayout.FindProperty("alignment").intValue = (int)alignment;
		serializedLayout.ApplyModifiedPropertiesWithoutUndo();

		// Where the TextMesh was (after the component that preceded it),
		// followed by its layout, so scripts on the object keep their order
		// relative to the text component.
		MoveAfter(tmp, previous is Transform ? owner.transform : previous);
		MoveAfter(layout, tmp);
		return path + ": " + fontAsset.name + ", " + tmp.fontSharedMaterial.name + ", " + anchor + "/" + alignment + ", font size " + tmp.fontSize;
	}

	private static void MoveAfter(Component component, Component previous)
	{
		for (int guard = 0; guard < 64; guard++)
		{
			// TextMeshPro's MeshFilter is never saved and cannot be moved past.
			Component[] components = component.GetComponents<Component>().Where(c => (c.hideFlags & HideFlags.DontSave) == 0).ToArray();
			int at = Array.IndexOf(components, component);
			int after = Array.IndexOf(components, previous);
			if (at == after + 1)
			{
				return;
			}
			if (at > after)
			{
				UnityEditorInternal.ComponentUtility.MoveComponentUp(component);
			}
			else
			{
				UnityEditorInternal.ComponentUtility.MoveComponentDown(component);
			}
		}
		throw new InvalidOperationException("Could not move " + component.GetType().Name + " after " + previous.GetType().Name);
	}

	private static TextAlignmentOptions Alignment(TextAnchor anchor, TextAlignment alignment)
	{
		var horizontal = (HorizontalAlignmentOptions)(1 << (int)alignment);
		int row = (int)anchor / 3;
		VerticalAlignmentOptions vertical = row == 0 ? VerticalAlignmentOptions.Top : row == 1 ? VerticalAlignmentOptions.Middle : VerticalAlignmentOptions.Bottom;
		return (TextAlignmentOptions)((int)horizontal | (int)vertical);
	}

	// The world text font asset made from the same font file.
	public static TMP_FontAsset FontAsset(Font font)
	{
		byte[] bytes = File.ReadAllBytes(AssetDatabase.GetAssetPath(font));
		foreach (string guid in AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { WorldTextFontBuilder.FontFolder }))
		{
			var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
			string name = asset.name.Substring(0, asset.name.Length - " SDF".Length);
			Font source = Resources.Load<Font>("Localization/Fonts/" + name);
			if (source != null && File.ReadAllBytes(AssetDatabase.GetAssetPath(source)).SequenceEqual(bytes) && asset.fallbackFontAssetTable.Count == 0)
			{
				return asset;
			}
		}
		throw new InvalidOperationException("No world text font asset for " + AssetDatabase.GetAssetPath(font));
	}

	private static bool IsDepthTested(Material legacy)
	{
		switch (legacy.shader.name)
		{
			case "GUI/Text Shader":
				return false;
			case "_Custom/Text Shader With Z Test":
				return true;
			default:
				throw new InvalidOperationException(legacy.name + " uses " + legacy.shader.name + ", which world text has no preset for");
		}
	}

	// The font asset's material with what the legacy material decided: its
	// colour (GUI/Text multiplies it with the vertex colour like TextMeshPro
	// does; the Z test shader clamps it and ignores the vertex colour), its
	// depth test (GUI/Text Shader draws over nearer geometry in URP, the Z test
	// shader does not, see WorldTextLayoutTests) and its render queue.
	public static Material PresetMaterial(Material legacy, TMP_FontAsset fontAsset)
	{
		return PresetMaterial(legacy, fontAsset, PresetFolder);
	}

	private static Material PresetMaterial(Material legacy, TMP_FontAsset fontAsset, string presetFolder)
	{
		string path = presetFolder + "/" + legacy.name + " (" + fontAsset.name + ").mat";
		Material preset = AssetDatabase.LoadAssetAtPath<Material>(path);
		if (preset == null)
		{
			Directory.CreateDirectory(presetFolder);
			preset = new Material(fontAsset.material);
			AssetDatabase.CreateAsset(preset, path);
		}
		else
		{
			preset.CopyPropertiesFromMaterial(fontAsset.material);
			preset.shader = fontAsset.material.shader;
		}
		bool depthTested = IsDepthTested(legacy);
		Color color = legacy.color;
		if (depthTested)
		{
			color = new Color(Mathf.Clamp01(color.r), Mathf.Clamp01(color.g), Mathf.Clamp01(color.b), Mathf.Clamp01(color.a));
		}
		preset.SetColor(ShaderUtilities.ID_FaceColor, color);
		preset.SetFloat("_ZTestMode", (float)(depthTested ? CompareFunction.LessEqual : CompareFunction.Always));
		preset.renderQueue = legacy.renderQueue;
		EditorUtility.SetDirty(preset);
		return preset;
	}

	// Opens a prefab or scene, runs the edit on its root objects and, when it
	// returns the objects it changed, saves. A ScriptableObject asset has no
	// roots.
	private static void Edit(string asset, Func<GameObject[], List<UnityEngine.Object>> edit)
	{
		if (asset.EndsWith(".prefab", StringComparison.Ordinal))
		{
			GameObject root = PrefabUtility.LoadPrefabContents(asset);
			try
			{
				if (edit(new[] { root }) != null)
				{
					PrefabUtility.SaveAsPrefabAsset(root, asset);
				}
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			return;
		}
		if (asset.EndsWith(".unity", StringComparison.Ordinal))
		{
			string original = File.ReadAllText(asset);
			Scene scene = EditorSceneManager.OpenScene(asset, OpenSceneMode.Single);
			List<UnityEngine.Object> touched = edit(scene.GetRootGameObjects());
			if (touched != null)
			{
				EditorSceneManager.MarkSceneDirty(scene);
				EditorSceneManager.SaveScene(scene);
				KeepOnly(asset, original, touched);
				EditorSceneManager.OpenScene(asset, OpenSceneMode.Single);
			}
			return;
		}
		if (edit(new GameObject[0]) != null)
		{
			foreach (UnityEngine.Object holder in AssetDatabase.LoadAllAssetsAtPath(asset))
			{
				EditorUtility.SetDirty(holder);
			}
		}
	}

	// Edit-mode scripts in a scene (GridLayout, NeatLayout...) move objects
	// as soon as it opens, and saving writes that too. Every object of the
	// saved scene that the conversion did not touch gets its original text
	// back, so the scene changes only where texts were converted.
	private static void KeepOnly(string asset, string original, List<UnityEngine.Object> touched)
	{
		var ids = new HashSet<string>(touched.Where(o => o != null).Select(o => GlobalObjectId.GetGlobalObjectIdSlow(o).targetObjectId.ToString()));
		Dictionary<string, string> before = YamlDocuments(original, out _);
		Dictionary<string, string> after = YamlDocuments(File.ReadAllText(asset), out List<string> order);
		var merged = new StringBuilder(after[string.Empty]);
		foreach (string id in order)
		{
			merged.Append(!ids.Contains(id) && before.TryGetValue(id, out string kept) ? kept : after[id]);
		}
		File.WriteAllText(asset, merged.ToString());
		AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
	}

	// The documents of a Unity YAML file by their "&fileID" anchor, each with
	// its "--- !u!" header line; the text before the first is under "".
	private static Dictionary<string, string> YamlDocuments(string text, out List<string> order)
	{
		var documents = new Dictionary<string, string>();
		order = new List<string>();
		int start = text.IndexOf("\n--- !u!", StringComparison.Ordinal) + 1;
		documents[string.Empty] = text.Substring(0, start);
		while (start < text.Length)
		{
			int next = text.IndexOf("\n--- !u!", start, StringComparison.Ordinal);
			int end = next < 0 ? text.Length : next + 1;
			string document = text.Substring(start, end - start);
			int anchor = document.IndexOf('&');
			int anchorEnd = document.IndexOfAny(new[] { ' ', '\n' }, anchor);
			string id = document.Substring(anchor + 1, anchorEnd - anchor - 1);
			documents[id] = document;
			order.Add(id);
			start = end;
		}
		return documents;
	}

	// A hierarchy path from a root object: "Root/Child/Grandchild".
	private static GameObject Find(GameObject[] roots, string path)
	{
		int slash = path.IndexOf('/');
		string rootName = slash < 0 ? path : path.Substring(0, slash);
		foreach (GameObject root in roots)
		{
			if (root.name == rootName)
			{
				Transform found = slash < 0 ? root.transform : root.transform.Find(path.Substring(slash + 1));
				if (found != null)
				{
					return found.gameObject;
				}
			}
		}
		return null;
	}

	private static GameObject Find(GameObject root, string path)
	{
		return Find(new[] { root }, path);
	}

	private static string PathOf(Transform transform)
	{
		string path = transform.name;
		while (transform.parent != null)
		{
			transform = transform.parent;
			path = transform.name + "/" + path;
		}
		return path;
	}

	// Sibling indices from the root (a scene root's index is its place among
	// the scene's roots).
	private static int[] IndicesOf(Transform transform)
	{
		var indices = new List<int>();
		for (; transform != null; transform = transform.parent)
		{
			indices.Insert(0, transform.GetSiblingIndex());
		}
		return indices.ToArray();
	}

	private static GameObject Find(GameObject[] roots, int[] indices)
	{
		Transform found = roots.Select(root => root.transform).FirstOrDefault(root => root.GetSiblingIndex() == indices[0]);
		for (int i = 1; found != null && i < indices.Length; i++)
		{
			found = indices[i] < found.childCount ? found.GetChild(indices[i]) : null;
		}
		return found != null ? found.gameObject : null;
	}

	// Assets that may hold a reference into the asset: those that depend on it.
	private static IEnumerable<string> Dependents(string asset)
	{
		foreach (string path in AssetDatabase.GetAllAssetPaths())
		{
			if (path.StartsWith("Assets/", StringComparison.Ordinal) && path != asset && (path.EndsWith(".prefab") || path.EndsWith(".unity") || path.EndsWith(".asset")) && AssetDatabase.GetDependencies(path, false).Contains(asset))
			{
				yield return path;
			}
		}
	}

	private static IEnumerable<Reference> FindReferences(string holderAsset, string targetAsset, string[] targetPaths)
	{
		var found = new List<Reference>();
		if (holderAsset.EndsWith(".asset", StringComparison.Ordinal))
		{
			foreach (UnityEngine.Object holder in AssetDatabase.LoadAllAssetsAtPath(holderAsset))
			{
				found.AddRange(FindReferences(holder, holderAsset, string.Empty, 0, targetAsset, targetPaths, null));
			}
			return found;
		}
		Edit(holderAsset, roots =>
		{
			found.AddRange(FindReferences(roots, holderAsset, targetAsset, targetPaths));
			return null;
		});
		return found;
	}

	private static List<Reference> FindReferences(GameObject[] roots, string holderAsset, string targetAsset, string[] targetPaths)
	{
		var found = new List<Reference>();
		// The texts themselves when they are in this hierarchy.
		var local = new Dictionary<UnityEngine.Object, (string, string)>();
		if (holderAsset == targetAsset)
		{
			foreach (string path in targetPaths)
			{
				GameObject owner = Find(roots, path);
				if (owner != null)
				{
					local[owner.GetComponent<TextMesh>()] = (path, "TextMesh");
					local[owner.transform] = (path, "Transform");
				}
			}
		}
		foreach (Component component in roots.SelectMany(root => root.GetComponentsInChildren<Component>(true)))
		{
			if (component == null || component is Transform)
			{
				continue;
			}
			int index = Array.IndexOf(component.GetComponents(component.GetType()), component);
			found.AddRange(FindReferences(component, holderAsset, PathOf(component.transform), index, targetAsset, targetPaths, local));
		}
		return found;
	}

	private static IEnumerable<Reference> FindReferences(UnityEngine.Object holder, string holderAsset, string holderPath, int holderIndex, string targetAsset, string[] targetPaths, Dictionary<UnityEngine.Object, (string, string)> local)
	{
		var serialized = new SerializedObject(holder);
		SerializedProperty property = serialized.GetIterator();
		while (property.Next(true))
		{
			// The object's own header (its GameObject and, in a prefab
			// instance, its prefab source) is not a reference to rebind.
			if (property.propertyType != SerializedPropertyType.ObjectReference || property.objectReferenceValue == null || HeaderProperties.Contains(property.propertyPath))
			{
				continue;
			}
			UnityEngine.Object value = property.objectReferenceValue;
			(string path, string kind) target = default;
			string instancePath = null;
			int[] instanceIndices = null;
			if (local != null && local.TryGetValue(value, out target))
			{
			}
			else if (value is TextMesh || value is Transform)
			{
				// A reference into the target asset, directly or through a
				// prefab instance of it.
				UnityEngine.Object source = PrefabUtility.IsPartOfPrefabInstance(value) ? PrefabUtility.GetCorrespondingObjectFromOriginalSource(value) : value;
				if (AssetDatabase.GetAssetPath(source) != targetAsset)
				{
					continue;
				}
				Transform transform = source is Transform t ? t : ((Component)source).transform;
				string path = PathOf(transform);
				if (!targetPaths.Contains(path))
				{
					continue;
				}
				target = (path, value is TextMesh ? "TextMesh" : "Transform");
				if (source != value)
				{
					Transform instance = value is Transform i ? i : ((Component)value).transform;
					instancePath = PathOf(instance);
					instanceIndices = IndicesOf(instance);
				}
			}
			else
			{
				continue;
			}
			yield return new Reference
			{
				holderAsset = holderAsset,
				holderPath = holderPath,
				holderType = holder.GetType().FullName,
				holderIndex = holderIndex,
				property = property.propertyPath,
				targetAsset = targetAsset,
				targetPath = target.path,
				targetKind = target.kind,
				instancePath = instancePath,
				instanceIndices = instanceIndices,
			};
		}
	}

	private static SerializedProperty HolderProperty(GameObject[] roots, Reference reference, out SerializedObject serialized)
	{
		serialized = null;
		UnityEngine.Object holder;
		if (reference.holderAsset.EndsWith(".asset", StringComparison.Ordinal))
		{
			holder = AssetDatabase.LoadAllAssetsAtPath(reference.holderAsset).FirstOrDefault(o => o.GetType().FullName == reference.holderType);
		}
		else
		{
			GameObject owner = Find(roots, reference.holderPath);
			if (owner == null)
			{
				return null;
			}
			Component[] candidates = owner.GetComponents<Component>().Where(c => c != null && c.GetType().FullName == reference.holderType).ToArray();
			holder = reference.holderIndex < candidates.Length ? candidates[reference.holderIndex] : null;
		}
		if (holder == null)
		{
			return null;
		}
		serialized = new SerializedObject(holder);
		return serialized.FindProperty(reference.property);
	}

	// The converted object a reference now points at: the TextMeshPro for a
	// TextMesh, the RectTransform for a Transform. Within the same prefab or
	// scene it is the object there; in a prefab instance, the instance's own
	// object; otherwise the one in the target prefab asset.
	private static UnityEngine.Object Target(GameObject[] roots, Reference reference)
	{
		GameObject owner;
		if (reference.holderAsset == reference.targetAsset)
		{
			owner = Find(roots, reference.targetPath);
		}
		else if (IsInstanceReference(reference))
		{
			owner = Find(roots, reference.instanceIndices);
			if (owner != null && PathOf(owner.transform) != reference.instancePath)
			{
				owner = null;
			}
		}
		else
		{
			var asset = AssetDatabase.LoadAssetAtPath<GameObject>(reference.targetAsset);
			owner = asset != null ? Find(asset, reference.targetPath) : null;
		}
		if (owner == null)
		{
			return null;
		}
		return reference.targetKind == "TextMesh" ? owner.GetComponent<TextMeshPro>() : (UnityEngine.Object)owner.transform;
	}

	private static bool IsInstanceReference(Reference reference)
	{
		return reference.instanceIndices != null && reference.instanceIndices.Length > 0;
	}

	// Why the object a reference points at is not the converted one it was
	// captured for, or null when it is: the right component, at the captured
	// place in the holder, and in a prefab instance, the instance of the
	// converted text in the target prefab.
	private static string Mismatch(GameObject[] roots, Reference reference, UnityEngine.Object actual)
	{
		if (actual == null)
		{
			return "points at nothing";
		}
		if (reference.targetKind == "TextMesh" ? !(actual is TextMeshPro) : !(actual is Transform))
		{
			return "points at a " + actual.GetType().Name;
		}
		Transform transform = actual is Transform t ? t : ((Component)actual).transform;
		bool inHolder = !EditorUtility.IsPersistent(actual) && roots.Contains(transform.root.gameObject);
		if (reference.holderAsset == reference.targetAsset)
		{
			return inHolder && PathOf(transform) == reference.targetPath ? null : "points at " + PathOf(transform) + " outside the holder";
		}
		if (IsInstanceReference(reference))
		{
			int[] indices = IndicesOf(transform);
			if (!inHolder || PathOf(transform) != reference.instancePath || !indices.SequenceEqual(reference.instanceIndices))
			{
				return "points at " + PathOf(transform) + " [" + string.Join(",", indices) + "], not at the instance's text [" + string.Join(",", reference.instanceIndices) + "]";
			}
			UnityEngine.Object source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(actual);
			Transform sourceTransform = source is Transform s ? s : (source as Component)?.transform;
			return source != null && AssetDatabase.GetAssetPath(source) == reference.targetAsset && PathOf(sourceTransform) == reference.targetPath
				? null
				: "the instance's text does not come from " + reference.targetAsset + ": " + reference.targetPath;
		}
		return EditorUtility.IsPersistent(actual) && AssetDatabase.GetAssetPath(actual) == reference.targetAsset && PathOf(transform) == reference.targetPath
			? null
			: "points at " + PathOf(transform) + ", not into " + reference.targetAsset;
	}

	private static UnityEngine.Object Rebind(GameObject[] roots, Reference reference)
	{
		SerializedProperty property = HolderProperty(roots, reference, out SerializedObject serialized);
		UnityEngine.Object target = Target(roots, reference);
		if (property == null || target == null)
		{
			throw new InvalidOperationException("Cannot rebind " + reference);
		}
		property.objectReferenceValue = target;
		serialized.ApplyModifiedPropertiesWithoutUndo();
		if (property.objectReferenceValue != target)
		{
			throw new InvalidOperationException("The field does not take the converted component: " + reference);
		}
		return serialized.targetObject;
	}
}
