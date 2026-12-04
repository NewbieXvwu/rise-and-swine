using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore;

// Replaces legacy TextMesh components with TextMeshPro ones that look and lay
// out the same, one area of the game at a time (Areas), in two steps around
// the code change that retypes the fields pointing at them:
//
//   1. With the old field types compiled:
//      unity command script eval 'return WorldTextConverter.CaptureReferences("<area>");' --project-path <project>
//      records every serialized reference to the area's texts and their
//      transforms, in the asset itself and in every asset that depends on it,
//      to Library/WorldText/<area>.json. Once a field is retyped Unity can no
//      longer read a reference to a TextMesh from it.
//   2. With the new field types:
//      unity command script eval 'return WorldTextConverter.Convert("<area>");' --project-path <project>
//      replaces every TextMesh of the area's assets and points the recorded
//      references at the new components, then checks every one of them
//      (Verify).
//
// For each text: the TextMesh goes and a TextMeshPro takes its place in the
// component list, on the same GameObject and MeshRenderer, so the renderer's
// sorting layer and order, enabled state and every reference to the renderer
// and the GameObject stay as they were. Unity turns the Transform into a
// RectTransform; its local position, rotation and scale are restored, and its
// rect is a point at the pivot, which is where the legacy text was anchored.
// WorldTextLayout carries the TextMesh anchor, alignment and offsetZ. Size and
// line spacing are converted exactly (fontSize = font size x characterSize).
// The material becomes a preset of the world text font asset with the legacy
// material's colour, depth test and render queue (see PresetMaterial).
//
// Texts and the objects holding references are found by their sibling
// indices from the root, not by name: many siblings share a name (the credits
// lines, the list rows). The name path is kept for reports and checked too.
public static class WorldTextConverter
{
	public const string PresetFolder = "Assets/Material/WorldText";

	private const string CaptureFolder = "Library/WorldText";

	private static readonly string[] HeaderProperties = { "m_GameObject", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset" };

	// The world text areas, in the order of docs/plans/animation-and-text.md
	// (T1, then T2). Each converts every TextMesh in its assets. The pilot's
	// prefabs had only the pilot texts; its other texts belong to later areas.
	// Every asset that has a TextMesh belongs to exactly one area (checked by
	// WorldTextLayoutTests.EveryTextMeshHasOneArea); Converted says whether the
	// area has been through Convert yet, so the "no TextMesh is left" test only
	// looks at the converted ones.
	public static readonly (string Name, string[] Assets, bool Converted)[] Areas =
	{
		("pilot", new[]
		{
			"Assets/Prefab/PartButton.prefab",
			"Assets/Prefab/DessertButton.prefab",
			"Assets/Prefab/PartUnavailableButton.prefab",
			"Assets/Resources/ui/tooltip.prefab",
		}, true),
		// The main menu and what it opens or shows on every screen: its
		// dialogs, the loot wheel, the resource bar and its buttons, the
		// about page, notifications and confirmations, the asset loading
		// messages, the cheats panel and the one cutscene with text.
		("menus", new[]
		{
			"Assets/Scene/Scenes/UI/MainMenu.unity",
			"Assets/SpineBaked/Wheel_Parent/LootWheel_Baked.prefab",
			"Assets/Prefab/RegularRewardBG.prefab",
			"Assets/Prefab/RewardPopup.prefab",
			"Assets/Prefab/GenericText.prefab",
			"Assets/Prefab/ResourceBar.prefab",
			"Assets/Prefab/SnoutButton.prefab",
			"Assets/Prefab/ScrapButton.prefab",
			"Assets/Prefab/StarCountInfo.prefab",
			"Assets/Resources/ui/notificationpopup.prefab",
			"Assets/Resources/ui/confirmationpopup.prefab",
			"Assets/Resources/ui/aboutpage.prefab",
			"Assets/Resources/ui/tutorialpage.prefab",
			"Assets/Resources/ui/amazon/dailyreward.prefab",
			"Assets/Resources/ui/amazon/dailyrewardday.prefab",
			"Assets/Resources/splashes/sequences/assetdownloadcontainer.prefab",
			"Assets/Resources/prefabs/assetloaderrortext.prefab",
			"Assets/Resources/prefabs/assetloadcriticalerrortext.prefab",
			"Assets/Scene/Scenes/UI/CheatsPanel.unity",
			"Assets/Scene/Scenes/Cutscenes/Episode5_Mid.unity",
		}, true),
		// The episode selection's buttons, the sandbox and race level
		// selections, the level and joker buttons the episode level
		// selections make, and the unlock dialogs of locked buttons.
		("levels", new[]
		{
			"Assets/Prefab/EpisodeButtonFODSandbox.prefab",
			"Assets/Prefab/EpisodeButtonForest.prefab",
			"Assets/Prefab/EpisodeButtonForestSandbox.prefab",
			"Assets/Prefab/EpisodeButtonHalloween.prefab",
			"Assets/Prefab/EpisodeButtonJungle.prefab",
			"Assets/Prefab/EpisodeButtonJungleSandbox.prefab",
			"Assets/Prefab/EpisodeButtonLPASandbox.prefab",
			"Assets/Prefab/EpisodeButtonMM.prefab",
			"Assets/Prefab/EpisodeButtonMMSandbox.prefab",
			"Assets/Prefab/EpisodeButtonNight.prefab",
			"Assets/Prefab/EpisodeButtonNightSandbox.prefab",
			"Assets/Prefab/EpisodeButtonPlateau.prefab",
			"Assets/Prefab/EpisodeButtonPlateauSandbox.prefab",
			"Assets/Prefab/EpisodeButtonRace.prefab",
			"Assets/Prefab/EpisodeButtonSkullSandbox.prefab",
			"Assets/Prefab/EpisodeButtonStatueSandbox.prefab",
			"Assets/Scene/Scenes/UI/LevelSelection/SandboxLevelSelection.unity",
			"Assets/Scene/Scenes/UI/LevelSelection/RaceLevelSelection.unity",
			"Assets/Prefab/LevelButton.prefab",
			"Assets/Prefab/LevelJokerButton.prefab",
			"Assets/Prefab/LevelJokerButtonHalloween.prefab",
			"Assets/Prefab/LevelJokerButtonMM.prefab",
			"Assets/Prefab/SandboxUnlock.prefab",
			"Assets/Prefab/SpecialSandboxUnlock.prefab",
			"Assets/Prefab/LPASandboxUnlock.prefab",
			"Assets/Prefab/RoadHogsUnlockDialog.prefab",
		}, true),
		// The in-level screens (HUD, build menu, preview, pause, results,
		// mechanic gift), King Pig's feeding, the workshop and the popups
		// they open, and the episode loot crate the pause menu shares.
		("ingame", new[]
		{
			"Assets/Prefab/InGameGUI.prefab",
			"Assets/Prefab/InGameBuildMenu.prefab",
			"Assets/Prefab/InGameFlightMenu.prefab",
			"Assets/Prefab/InGamePreviewMenu.prefab",
			"Assets/Prefab/InGamePauseMenu.prefab",
			"Assets/Prefab/InGameLevelCompleteMenu.prefab",
			"Assets/Prefab/InGameMechanicGiftScreen.prefab",
			"Assets/Prefab/EpisodeLootCrate.prefab",
			"Assets/Prefab/UnlockRoadHogsPartsDialog.prefab",
			"Assets/Prefab/SkullPopup.prefab",
			"Assets/Prefab/StatuePopup.prefab",
			"Assets/Scene/Scenes/UI/KingPigFeed.unity",
			"Assets/Scene/Scenes/UI/Workshop.unity",
			"Assets/Prefab/PartListing.prefab",
			"Assets/Prefab/WorkshopIntroduction.prefab",
			"Assets/Prefab/GetMoreScrapPopup.prefab",
		}, true),
		// The shop's pages and the confirmations it opens, the daily
		// challenge dialog, and the loot crate screens: the crate slots the
		// cake race menu makes, the dialogs they open, and the crate opening
		// dialog with its reward rows.
		("shop", new[]
		{
			"Assets/Prefab/Shop.prefab",
			"Assets/Prefab/PurchaseLootcrateConfirmation.prefab",
			"Assets/Prefab/PurchaseProductConfirmation.prefab",
			"Assets/Prefab/DailyChallengeDialog.prefab",
			"Assets/Prefab/Slot.prefab",
			"Assets/Prefab/UnlockLootCrateSlot.prefab",
			"Assets/Prefab/NoFreeSlotsPopup.prefab",
			"Assets/Prefab/LootCratePopup.prefab",
			"Assets/Prefab/LootReward.prefab",
			"Assets/Prefab/KingsFavoritePopup.prefab",
		}, true),
		// The cake race menu and its results, the leaderboard with its entry
		// rows and the season end dialog.
		("cakerace", new[]
		{
			"Assets/Scene/Scenes/UI/CakeRaceMenu.unity",
			"Assets/Prefab/InGameCakeRaceCompleteMenu.prefab",
			"Assets/Prefab/CakeRaceLocked.prefab",
			"Assets/Prefab/CakeRaceUnlocked.prefab",
			"Assets/Prefab/CakeRaceReplayEntry.prefab",
			"Assets/Prefab/LeaderboardDialog.prefab",
			"Assets/Prefab/LeaderboardEntry.prefab",
			"Assets/Prefab/SingleLeaderboardEntry.prefab",
			"Assets/Prefab/SeasonEndDialog.prefab",
		}, true),
		// The credits: the menu prefab and the line template its clusters clone.
		("credits", new[]
		{
			"Assets/Prefab/CreditsMenu.prefab",
			"Assets/Prefab/CreditsLabelText.prefab",
		}, true),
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
		public int[] holderIndices;
		public string holderType;
		public int holderIndex;
		public string property;
		public string targetAsset;
		public string targetPath;
		public int[] targetIndices;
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

	public static string CaptureReferences(string area)
	{
		return CaptureReferences(AreaAssets(area), CapturePath(area));
	}

	public static string CaptureReferences(string[] assets, string capturePath)
	{
		var capture = new Capture();
		Dictionary<string, List<string>> dependents = Dependents(assets);
		foreach (string asset in assets)
		{
			foreach (string holder in new[] { asset }.Concat(dependents[asset]))
			{
				capture.references.AddRange(FindReferences(holder, asset));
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

	public static string Convert(string area)
	{
		return Convert(AreaAssets(area), CapturePath(area), PresetFolder);
	}

	public static string Convert(string[] assets, string capturePath, string presetFolder)
	{
		if (!File.Exists(capturePath))
		{
			throw new InvalidOperationException("Run CaptureReferences first, with the old field types compiled.");
		}
		var capture = JsonUtility.FromJson<Capture>(File.ReadAllText(capturePath));
		var report = new StringBuilder("World text conversion\n");
		foreach (string asset in assets)
		{
			Edit(asset, roots =>
			{
				var touched = new List<UnityEngine.Object>();
				// Parents first, so that a shadow's position is restored under
				// its parent's final transform.
				foreach (GameObject owner in TextsIn(roots).Select(text => text.gameObject).OrderBy(owner => IndicesOf(owner.transform).Length).ToList())
				{
					report.AppendLine("  " + asset + ": " + ConvertText(owner, presetFolder));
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
		report.Append(Verify(assets, capturePath));
		return report.ToString();
	}

	// Every converted area.
	public static string Verify()
	{
		var report = new StringBuilder();
		foreach ((string name, string[] assets, bool converted) in Areas)
		{
			if (converted)
			{
				report.Append(name + ": " + Verify(assets, CapturePath(name)));
			}
		}
		return report.ToString();
	}

	public static string Verify(string area)
	{
		return Verify(AreaAssets(area), CapturePath(area));
	}

	// No TextMesh is left in the assets, every text has its layout, every
	// animation curve on a text still resolves, and every captured reference
	// points at the converted component. A reference is checked from the
	// object it points at (Mismatch), not by resolving the capture again the
	// way Rebind does. Without a capture (another checkout) the references are
	// not checked, and the report says so.
	public static string Verify(string[] assets, string capturePath)
	{
		var problems = new List<string>();
		bool captured = File.Exists(capturePath);
		var capture = captured ? JsonUtility.FromJson<Capture>(File.ReadAllText(capturePath)) : new Capture();
		int texts = 0;
		foreach (string asset in assets)
		{
			Edit(asset, roots =>
			{
				foreach (TextMesh legacy in TextsIn(roots))
				{
					problems.Add(asset + ": " + PathOf(legacy.transform) + " is still a TextMesh");
				}
				var owners = new HashSet<GameObject>();
				foreach (TextMeshPro text in roots.SelectMany(root => root.GetComponentsInChildren<TextMeshPro>(true)))
				{
					texts++;
					owners.Add(text.gameObject);
					if (text.GetComponent(LayoutType) == null)
					{
						problems.Add(asset + ": " + PathOf(text.transform) + " has no WorldTextLayout");
					}
				}
				problems.AddRange(BrokenCurves(asset, roots, owners));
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
		if (problems.Count != 0)
		{
			return "Problems:\n  " + string.Join("\n  ", problems) + "\n";
		}
		return "Verified: " + texts + " texts are TextMeshPro, " + (captured ? "and all " + capture.references.Count + " references point at them.\n" : "references not checked (no capture in this Library).\n");
	}

	// Curves of the asset's animations that animate a text's object and no
	// longer resolve, or that animate its renderer's material colour, which
	// TextMeshPro does not draw with (its colour is the face colour).
	private static IEnumerable<string> BrokenCurves(string asset, GameObject[] roots, HashSet<GameObject> texts)
	{
		foreach (GameObject root in roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Select(t => t.gameObject))
		{
			var clips = new List<AnimationClip>();
			if (root.GetComponent<Animation>() != null)
			{
				clips.AddRange(AnimationUtility.GetAnimationClips(root).Where(clip => clip != null));
			}
			Animator animator = root.GetComponent<Animator>();
			if (animator != null && animator.runtimeAnimatorController != null)
			{
				clips.AddRange(animator.runtimeAnimatorController.animationClips.Where(clip => clip != null));
			}
			foreach (AnimationClip clip in clips.Distinct())
			{
				foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip).Concat(AnimationUtility.GetObjectReferenceCurveBindings(clip)))
				{
					Transform target = root.transform.Find(binding.path);
					if (target == null || !texts.Contains(target.gameObject))
					{
						continue;
					}
					string where = asset + ": " + PathOf(root.transform) + ": " + clip.name + " animates " + binding.type.Name + "." + binding.propertyName + " at \"" + binding.path + "\"";
					if (AnimationUtility.GetAnimatedObject(root, binding) == null)
					{
						yield return where + ", which no longer resolves";
					}
					else if (typeof(Renderer).IsAssignableFrom(binding.type) && binding.propertyName.StartsWith("material.", StringComparison.Ordinal))
					{
						yield return where + ", a material property TextMeshPro does not draw with";
					}
				}
			}
		}
	}

	private static string[] AreaAssets(string area)
	{
		foreach ((string name, string[] assets, _) in Areas)
		{
			if (name == area)
			{
				return assets;
			}
		}
		throw new ArgumentException("No world text area " + area);
	}

	private static string CapturePath(string area)
	{
		return CaptureFolder + "/" + area + ".json";
	}

	// The TextMesh components a prefab or scene owns (not those of a nested
	// prefab instance, which its own prefab converts).
	private static List<TextMesh> TextsIn(GameObject[] roots)
	{
		return roots.SelectMany(root => root.GetComponentsInChildren<TextMesh>(true))
			.Where(text => !PrefabUtility.IsPartOfPrefabInstance(text) || PrefabUtility.IsAddedComponentOverride(text))
			.ToList();
	}

	private static Type LayoutType
	{
		get { return Type.GetType("WorldTextLayout, Assembly-CSharp", true); }
	}

	// Removes the legacy TextMeshLocaleShader the earlier conversions left on
	// converted texts; the preset material carries the depth behaviour now.
	public static string RemoveLegacyLocaleShaders()
	{
		Type shaderType = Type.GetType("TextMeshLocaleShader, Assembly-CSharp");
		if (shaderType == null)
		{
			throw new InvalidOperationException("No TextMeshLocaleShader in Assembly-CSharp");
		}
		int removed = 0;
		foreach (var area in Areas)
		{
			if (!area.Converted)
			{
				continue;
			}
			foreach (string asset in area.Assets)
			{
				var removedComponents = asset.EndsWith(".unity", StringComparison.Ordinal) ? new HashSet<string>() : null;
				Edit(asset, roots =>
				{
					var touched = new List<UnityEngine.Object>();
					foreach (GameObject root in roots)
					{
						foreach (Component component in root.GetComponentsInChildren(shaderType, true))
						{
							// Prefab instances store added and removed components in a separate override list.
							if (component.GetComponent<TMP_Text>() == null ||
								(removedComponents != null && PrefabUtility.IsPartOfPrefabInstance(component)))
							{
								continue;
							}
							touched.Add(component.gameObject);
							removedComponents?.Add(GlobalObjectId.GetGlobalObjectIdSlow(component).targetObjectId.ToString());
							UnityEngine.Object.DestroyImmediate(component, true);
						}
					}
					removed += touched.Count;
					return touched.Count > 0 ? touched : null;
				}, removedComponents);
			}
		}
		return "removed " + removed;
	}

	private static string ConvertText(GameObject owner, string presetFolder)
	{
		string path = PathOf(owner.transform);
		var legacy = owner.GetComponent<TextMesh>();
		if (legacy.fontStyle != FontStyle.Normal || legacy.fontSize != 0)
		{
			throw new InvalidOperationException(path + " uses fontStyle or fontSize, which world text does not convert");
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
		float offsetZ = legacy.offsetZ;
		bool richText = legacy.richText;
		Color color = legacy.color;
		Font font = legacy.font;

		UnityEngine.Object.DestroyImmediate(legacy, true);
		// The legacy component replaced the text's material shader after every
		// localization update; on TMP it would hand the SDF atlas to the old
		// bitmap shader. The converted text's depth behaviour lives in the
		// preset instead.
		Type localeShaderType = Type.GetType("TextMeshLocaleShader, Assembly-CSharp");
		Component localeShader = localeShaderType != null ? owner.GetComponent(localeShaderType) : null;
		if (localeShader != null)
		{
			UnityEngine.Object.DestroyImmediate(localeShader, true);
		}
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
		serializedLayout.FindProperty("offsetZ").floatValue = offsetZ;
		serializedLayout.ApplyModifiedPropertiesWithoutUndo();

		// Where the TextMesh was (after the component that preceded it),
		// followed by its layout, so scripts on the object keep their order
		// relative to the text component.
		MoveAfter(tmp, previous is Transform ? owner.transform : previous);
		MoveAfter(layout, tmp);
		return path + ": " + fontAsset.name + ", " + tmp.fontSharedMaterial.name + ", " + anchor + "/" + alignment + ", font size " + tmp.fontSize + (offsetZ != 0f ? ", offsetZ " + offsetZ : string.Empty);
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

	// The world text font asset made from the same font file. The dynamic
	// player-name twins sit in the same folder and have fallbacks of their own,
	// so the static asset is the one that is not a twin.
	public static TMP_FontAsset FontAsset(Font font)
	{
		byte[] bytes = File.ReadAllBytes(AssetDatabase.GetAssetPath(font));
		foreach (string guid in AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { WorldTextFontBuilder.FontFolder }))
		{
			var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
			if (asset.name.EndsWith(WorldTextFontFallbacks.PlayerNameSuffix, StringComparison.Ordinal))
			{
				continue;
			}
			string name = asset.name.Substring(0, asset.name.Length - " SDF".Length);
			Font source = Resources.Load<Font>("Localization/Fonts/" + name);
			if (source != null && File.ReadAllBytes(AssetDatabase.GetAssetPath(source)).SequenceEqual(bytes) && asset.atlasPopulationMode == AtlasPopulationMode.Static)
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
			// Also depth-tested and blind to vertex colour; it writes depth too,
			// which the TextMeshPro shader does not. Only the Amazon daily
			// reward's two texts use it, and the game never shows them.
			case "_Custom/Unlit_Alpha8Bit_Color":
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
	private static void Edit(string asset, Func<GameObject[], List<UnityEngine.Object>> edit, HashSet<string> removedComponents = null)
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
				if (removedComponents != null)
				{
					File.WriteAllText(asset, RemoveSceneComponents(original, removedComponents));
					AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport);
				}
				else
				{
					EditorSceneManager.MarkSceneDirty(scene);
					EditorSceneManager.SaveScene(scene);
					KeepOnly(asset, original, touched);
				}
				// The edit destroyed components in the in-memory scene; the
				// file was rewritten from the original YAML. Discard the
				// in-memory scene without saving before reopening it, so the
				// Editor is not left dirty and a later save cannot overwrite
				// the rewritten file with the layout changes.
				EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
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

	// Opening a scene can run layout code. Start with the original documents
	// and remove only the selected components and their owner-list entries.
	private static string RemoveSceneComponents(string original, HashSet<string> removedComponents)
	{
		Dictionary<string, string> documents = YamlDocuments(original, out List<string> order);
		var merged = new StringBuilder(documents[string.Empty]);
		foreach (string id in order)
		{
			if (removedComponents.Contains(id))
			{
				continue;
			}
			string document = documents[id];
			if (document.StartsWith("--- !u!1 ", StringComparison.Ordinal))
			{
				document = Regex.Replace(document, @"(?m)^  - component: \{fileID: (-?\d+)\}\r?\n",
					match => removedComponents.Contains(match.Groups[1].Value) ? string.Empty : match.Value);
			}
			merged.Append(document);
		}
		return merged.ToString();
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

	// The object at the indices, when its name path is the recorded one; by
	// the path alone for a capture without indices (the pilot's).
	private static GameObject Find(GameObject[] roots, int[] indices, string path)
	{
		if (indices == null || indices.Length == 0)
		{
			return Find(roots, path);
		}
		GameObject found = Find(roots, indices);
		return found != null && PathOf(found.transform) == path ? found : null;
	}

	// For each asset, the assets that may hold a reference into it: those
	// that depend on it.
	private static Dictionary<string, List<string>> Dependents(string[] assets)
	{
		var dependents = assets.ToDictionary(asset => asset, asset => new List<string>());
		foreach (string path in AssetDatabase.GetAllAssetPaths())
		{
			if (!path.StartsWith("Assets/", StringComparison.Ordinal) || !(path.EndsWith(".prefab") || path.EndsWith(".unity") || path.EndsWith(".asset")))
			{
				continue;
			}
			foreach (string dependency in AssetDatabase.GetDependencies(path, false))
			{
				if (dependency != path && dependents.TryGetValue(dependency, out List<string> list))
				{
					list.Add(path);
				}
			}
		}
		return dependents;
	}

	private static IEnumerable<Reference> FindReferences(string holderAsset, string targetAsset)
	{
		var found = new List<Reference>();
		if (holderAsset.EndsWith(".asset", StringComparison.Ordinal))
		{
			foreach (UnityEngine.Object holder in AssetDatabase.LoadAllAssetsAtPath(holderAsset))
			{
				found.AddRange(FindReferences(holder, holderAsset, string.Empty, null, 0, targetAsset, null));
			}
			return found;
		}
		Edit(holderAsset, roots =>
		{
			found.AddRange(FindReferences(roots, holderAsset, targetAsset));
			return null;
		});
		return found;
	}

	private static List<Reference> FindReferences(GameObject[] roots, string holderAsset, string targetAsset)
	{
		var found = new List<Reference>();
		// The texts themselves when they are in this hierarchy.
		var local = new Dictionary<UnityEngine.Object, string>();
		if (holderAsset == targetAsset)
		{
			foreach (TextMesh text in TextsIn(roots))
			{
				local[text] = "TextMesh";
				local[text.transform] = "Transform";
			}
		}
		foreach (Component component in roots.SelectMany(root => root.GetComponentsInChildren<Component>(true)))
		{
			if (component == null || component is Transform)
			{
				continue;
			}
			int index = Array.IndexOf(component.GetComponents(component.GetType()), component);
			found.AddRange(FindReferences(component, holderAsset, PathOf(component.transform), IndicesOf(component.transform), index, targetAsset, local));
		}
		return found;
	}

	private static IEnumerable<Reference> FindReferences(UnityEngine.Object holder, string holderAsset, string holderPath, int[] holderIndices, int holderIndex, string targetAsset, Dictionary<UnityEngine.Object, string> local)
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
			string kind;
			Transform target;
			string instancePath = null;
			int[] instanceIndices = null;
			if (local != null && local.TryGetValue(value, out kind))
			{
				target = value is Transform t ? t : ((Component)value).transform;
			}
			else if (value is TextMesh || value is Transform)
			{
				// A reference into the target asset, directly or through a
				// prefab instance of it, to one of its texts.
				UnityEngine.Object source = PrefabUtility.IsPartOfPrefabInstance(value) ? PrefabUtility.GetCorrespondingObjectFromOriginalSource(value) : value;
				if (AssetDatabase.GetAssetPath(source) != targetAsset)
				{
					continue;
				}
				target = source is Transform t ? t : ((Component)source).transform;
				if (target.GetComponent<TextMesh>() == null)
				{
					continue;
				}
				kind = value is TextMesh ? "TextMesh" : "Transform";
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
				holderIndices = holderIndices,
				holderType = holder.GetType().FullName,
				holderIndex = holderIndex,
				property = property.propertyPath,
				targetAsset = targetAsset,
				targetPath = PathOf(target),
				targetIndices = IndicesOf(target),
				targetKind = kind,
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
			GameObject owner = Find(roots, reference.holderIndices, reference.holderPath);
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
			owner = Find(roots, reference.targetIndices, reference.targetPath);
		}
		else if (IsInstanceReference(reference))
		{
			owner = Find(roots, reference.instanceIndices, reference.instancePath);
		}
		else
		{
			var asset = AssetDatabase.LoadAssetAtPath<GameObject>(reference.targetAsset);
			owner = asset != null ? Find(new[] { asset }, reference.targetIndices, reference.targetPath) : null;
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

	private static bool SameIndices(int[] recorded, Transform transform)
	{
		return recorded == null || recorded.Length == 0 || IndicesOf(transform).SequenceEqual(recorded);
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
		string at = PathOf(transform) + " [" + string.Join(",", IndicesOf(transform)) + "]";
		if (reference.holderAsset == reference.targetAsset)
		{
			return inHolder && PathOf(transform) == reference.targetPath && SameIndices(reference.targetIndices, transform) ? null : "points at " + at + ", not at the captured text";
		}
		if (IsInstanceReference(reference))
		{
			if (!inHolder || PathOf(transform) != reference.instancePath || !SameIndices(reference.instanceIndices, transform))
			{
				return "points at " + at + ", not at the instance's text [" + string.Join(",", reference.instanceIndices) + "]";
			}
			UnityEngine.Object source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(actual);
			Component sourceComponent = source as Component;
			Transform sourceTransform = source is Transform s ? s : sourceComponent != null ? sourceComponent.transform : null;
			return source != null && AssetDatabase.GetAssetPath(source) == reference.targetAsset && PathOf(sourceTransform) == reference.targetPath && SameIndices(reference.targetIndices, sourceTransform)
				? null
				: "the instance's text does not come from " + reference.targetAsset + ": " + reference.targetPath;
		}
		return EditorUtility.IsPersistent(actual) && AssetDatabase.GetAssetPath(actual) == reference.targetAsset && PathOf(transform) == reference.targetPath && SameIndices(reference.targetIndices, transform)
			? null
			: "points at " + at + ", not into " + reference.targetAsset;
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
