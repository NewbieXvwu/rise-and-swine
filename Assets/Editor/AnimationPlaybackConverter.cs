using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Converter for the animation migration. It replaces legacy
/// <see cref="Animation" /> components with <see cref="AnimationPlayback" />,
/// keeps the clip order and per-clip legacy wrap mode and length, and rewires
/// the AnimationHandler fields that point at the converted components.
///
/// A batch names the clips it owns. Only components whose every clip is in
/// that set are converted, so a scene that shares assets with a later batch
/// keeps its other legacy owners and their clips untouched.
/// </summary>
public static class AnimationPlaybackConverter
{
	private static readonly Dictionary<string, string> s_AssetText = new Dictionary<string, string>();

	// Purely visual background waves. Every owner of both clips is listed:
	// the three resources prefabs and the six menu/selector scenes that carry
	// a baked copy. No code reads these components.
	private static readonly string[] OceanAssets =
	{
		"Assets/Resources/environment/background/background_jungle_01_set.prefab",
		"Assets/Resources/environment/background/background_forest_01_set 1.prefab",
		"Assets/Resources/environment/background/background_mm_01_set.prefab",
		"Assets/Scene/Scenes/UI/MainMenu.unity",
		"Assets/Scene/Scenes/UI/LevelSelection/Episode1LevelSelection.unity",
		"Assets/Scene/Scenes/UI/LevelSelection/Episode2LevelSelection.unity",
		"Assets/Scene/Scenes/UI/LevelSelection/Episode6LevelSelection.unity",
		"Assets/Scene/Scenes/UI/LevelSelection/RaceLevelSelection.unity",
		"Assets/Scene/Scenes/UI/LevelSelection/SandboxLevelSelection.unity",
	};

	private static readonly string[] OceanClips = { "OceanAnimation", "OceanFoamAnimation" };

	// UI loading spinners. These are the current owners of the clip; the
	// inventory in docs/plans still lists prefabs that no longer exist.
	private static readonly string[] LoadingIndicatorAssets =
	{
		"Assets/Prefab/DailyChallengeDialog.prefab",
		"Assets/Prefab/InGameLevelCompleteMenu.prefab",
		"Assets/Prefab/LeaderboardDialog.prefab",
		"Assets/Prefab/Loader.prefab",
		"Assets/Prefab/SeasonEndDialog.prefab",
		"Assets/Prefab/Shop.prefab",
		"Assets/Scene/Scenes/UI/CakeRaceMenu.unity",
	};

	private static readonly string[] LoadingIndicatorClips = { "LoadingIndicatorRoll" };

	// The six Halloween/Indy masks and hats that fly away from a pig. Their
	// clip is only used by these prefabs, so the whole group moves together.
	private static readonly string[] MaskAssets =
	{
		"Assets/Prefab/DemonMask.prefab",
		"Assets/Prefab/DraculaMask.prefab",
		"Assets/Prefab/IndyHat.prefab",
		"Assets/Prefab/JasonMask.prefab",
		"Assets/Prefab/LecterMask.prefab",
		"Assets/Prefab/MummyMask.prefab",
	};

	private static readonly string[] MaskClips = { "HalloweenMaskFlyAway" };

	// Components that still call the legacy Animation API on themselves or a
	// child. A batch must port them to AnimationPlayback before it may convert
	// that owner; otherwise the old code throws after the component is gone.
	private static readonly HashSet<string> LegacyAnimationConsumers = new HashSet<string>(StringComparer.Ordinal)
	{
		"AchievementPopup",
		"AnimationStateRestore",
		"ButtonAnimation",
		"ButtonLock",
		"ButtonPulse",
		"CompactEpisodeSelector",
		"CreditsScroller",
		"DailyChallengeButton",
		"DessertsCounter",
		"DisableAfterAnimation",
		"Effector",
		"LeaderboardCupInfo",
		"LevelComplete",
		"LevelManager",
		"LevelSelector",
		"MainMenu",
		"PartBox",
		"PartButtonLock",
		"PigMechanic",
		"PlayOnEnable",
		"RandomAnimPlay",
		"RewardPigRescuePopup",
		"RewardView",
		"SchematicButton",
		"StarsCounter",
		"ToolboxButton",
		"Tooltip",
		"TutorialBook",
		"UnavailablePartButton",
	};

	private static readonly string[] PilotAssets =
	{
		"Assets/Prefab/Bird_Blue.prefab",
		"Assets/Prefab/Bird_Red.prefab",
		"Assets/Prefab/Bird_Yellow.prefab",
		"Assets/Prefab/CrossPromotionOverlay.prefab",
		"Assets/Scene/Scenes/UI/StarLevelTransition.unity",
	};

	[MenuItem("Tools/Rise and Swine/Animation/Convert Ocean Backgrounds")]
	public static void ConvertOceanBackgroundsMenu()
	{
		ConvertOceanBackgrounds();
	}

	public static ConversionReport[] ConvertOceanBackgrounds()
	{
		return ConvertBatch("Ocean backgrounds", OceanAssets, OceanClips);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Loading Indicators")]
	public static void ConvertLoadingIndicatorsMenu()
	{
		ConvertLoadingIndicators();
	}

	public static ConversionReport[] ConvertLoadingIndicators()
	{
		return ConvertBatch("Loading indicators", LoadingIndicatorAssets, LoadingIndicatorClips);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Mask Animations")]
	public static void ConvertMaskAnimationsMenu()
	{
		ConvertMaskAnimations();
	}

	public static ConversionReport[] ConvertMaskAnimations()
	{
		return ConvertBatch("Mask animations", MaskAssets, MaskClips);
	}

	public static ConversionReport[] ConvertBatch(string label, string[] assets, string[] clipNames)
	{
		s_AssetText.Clear();
		var batch = new HashSet<string>(assets);
		ConversionContext context = BuildContext(batch, clipNames);
		var reports = new List<ConversionReport>(assets.Length);
		try
		{
			foreach (string path in assets)
			{
				if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
				{
					reports.Add(ConvertPrefabWithContext(path, context));
				}
				else if (path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
				{
					reports.Add(ConvertSceneWithContext(path, context));
				}
				else
				{
					throw new ArgumentException($"Not a prefab or scene: {path}", nameof(assets));
				}
			}
		}
		catch (Exception exception)
		{
			var saved = new List<string>();
			foreach (ConversionReport report in reports)
			{
				if (report.Converted > 0)
				{
					saved.Add(report.Path);
				}
			}
			string paths = saved.Count == 0
				? string.Empty
				: " Already saved (no clip legacy flag changed): " + string.Join(", ", saved) + ". Run `git checkout -- " + string.Join(" ", saved) + "` before retrying.";
			Debug.LogError($"{label} conversion stopped; no clip legacy flag was changed: {exception.Message}{paths}");
			throw;
		}
		// The clips are flipped only after every owner has been saved. A failed
		// save above therefore leaves the original clips legacy for the old
		// components that are still in the assets.
		ApplyClipChanges(context);
		var summary = new StringBuilder(label + " conversion\n");
		foreach (ConversionReport report in reports)
		{
			summary.AppendLine(report.ToString());
		}
		Debug.Log(summary.ToString());
		return reports.ToArray();
	}

	[MenuItem("Tools/Rise and Swine/Animation/Convert Pilot Assets")]
	public static void ConvertPilot()
	{
		ConvertBatch("AnimationPlayback pilot", PilotAssets, null);
	}

	[MenuItem("Tools/Rise and Swine/Animation/Validate Pilot Assets")]
	public static void ValidatePilot()
	{
		ValidateAsset("Assets/Prefab/Bird_Blue.prefab");
		ValidateAsset("Assets/Prefab/Bird_Red.prefab");
		ValidateAsset("Assets/Prefab/Bird_Yellow.prefab");
		ValidateAsset("Assets/Prefab/CrossPromotionOverlay.prefab");
		ValidateAsset("Assets/Scene/Scenes/UI/StarLevelTransition.unity");
	}

	public static ConversionReport ConvertPrefab(string path)
	{
		return ConvertBatch("Single prefab", new[] { path }, null)[0];
	}

	public static ConversionReport ConvertScene(string path)
	{
		return ConvertBatch("Single scene", new[] { path }, null)[0];
	}

	private static ConversionContext BuildContext(ISet<string> batch, IEnumerable<string> clipNames = null)
	{
		var context = new ConversionContext
		{
			Batch = batch,
		};
		if (clipNames != null)
		{
			context.OwnedClips = new HashSet<string>(clipNames, StringComparer.Ordinal);
		}
		// Decide every owner before any legacy flag is changed. A clip used by
		// an owner we are not converting must stay legacy for that owner.
		foreach (string path in batch)
		{
			CollectSkippedClips(path, context);
		}
		// A previous run may have saved owners before failing. Their playback
		// clips are already referenced by on-disk assets, so flip them in this
		// run even though no legacy component still names them.
		CollectLegacyReferences(context);
		foreach (AnimationClip clip in context.AlreadyConvertedClips)
		{
			if (!clip || context.ClipMap.ContainsKey(clip))
			{
				continue;
			}
			context.RecordedWrap[clip] = (PlaybackWrapMode)clip.wrapMode;
			context.RecordedLength[clip] = clip.length;
			context.ClipMap.Add(clip, clip);
		}
		return context;
	}

	private static bool IsOwned(Animation animation, ConversionContext context)
	{
		if (context.OwnedClips == null)
		{
			return true;
		}
		bool sawClip = false;
		foreach (AnimationClip clip in ReadClips(animation))
		{
			if (!clip)
			{
				continue;
			}
			sawClip = true;
			if (!context.OwnedClips.Contains(clip.name))
			{
				return false;
			}
		}
		AnimationClip defaultClip = animation.clip;
		if (defaultClip)
		{
			sawClip = true;
			if (!context.OwnedClips.Contains(defaultClip.name))
			{
				return false;
			}
		}
		return sawClip;
	}

	private static void CollectSkippedClips(string path, ConversionContext context)
	{
		if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
		{
			GameObject root = PrefabUtility.LoadPrefabContents(path);
			try
			{
				CollectSkippedClips(root, context);
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
			return;
		}
		if (!path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
		{
			return;
		}
		Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
		try
		{
			foreach (GameObject root in scene.GetRootGameObjects())
			{
				CollectSkippedClips(root, context);
			}
		}
		finally
		{
			EditorSceneManager.CloseScene(scene, true);
		}
	}

	private static void CollectSkippedClips(GameObject root, ConversionContext context)
	{
		foreach (AnimationPlayback playback in root.GetComponentsInChildren<AnimationPlayback>(true))
		{
			using (var serialized = new SerializedObject(playback))
			{
				SerializedProperty clips = serialized.FindProperty("m_Clips");
				for (int i = 0; i < clips.arraySize; i++)
				{
					AnimationClip clip = clips.GetArrayElementAtIndex(i).objectReferenceValue as AnimationClip;
					if (clip)
					{
						context.AlreadyConvertedClips.Add(clip);
					}
				}
			}
		}
		foreach (Animation animation in root.GetComponentsInChildren<Animation>(true))
		{
			if (!IsSkipped(animation) && IsOwned(animation, context) && LegacyConsumer(animation.transform) == null)
			{
				continue;
			}
			foreach (AnimationClip clip in ReadClips(animation))
			{
				if (clip)
				{
					context.SkippedClips.Add(clip);
				}
			}
		}
	}

	private sealed class LegacyReference
	{
		public string AssetPath;

		public string TypeName;

		public string PropertyPath;

		public bool IsHandlerAnimation;
	}

	private static string AnimationKey(string assetPath, Animation animation)
	{
		int index = 0;
		foreach (Animation candidate in animation.transform.root.GetComponentsInChildren<Animation>(true))
		{
			if (candidate.transform == animation.transform)
			{
				if (candidate == animation)
				{
					break;
				}
				index++;
			}
		}
		return assetPath + "|" + PathOf(animation.transform) + "|" + index;
	}

	private static void CollectLegacyReferences(ConversionContext context)
	{
		foreach (string path in AssetDatabase.GetAllAssetPaths())
		{
			if (!path.StartsWith("Assets/", StringComparison.Ordinal))
			{
				continue;
			}
			if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
			{
				GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				if (root)
				{
					ScanLegacyReferences(root, path, context);
				}
			}
			else if (path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
			{
				Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
				try
				{
					foreach (GameObject root in scene.GetRootGameObjects())
					{
						ScanLegacyReferences(root, path, context);
					}
				}
				finally
				{
					EditorSceneManager.CloseScene(scene, true);
				}
			}
		}
	}

	private static void ScanLegacyReferences(GameObject root, string assetPath, ConversionContext context)
	{
		foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (!behaviour)
			{
				continue;
			}
			using (var serialized = new SerializedObject(behaviour))
			{
				SerializedProperty property = serialized.GetIterator();
				while (property.NextVisible(true))
				{
					if (property.propertyType != SerializedPropertyType.ObjectReference || !(property.objectReferenceValue is Animation animation))
					{
						continue;
					}
					string targetPath = AssetDatabase.GetAssetPath(animation);
					if (string.IsNullOrEmpty(targetPath))
					{
						continue;
					}
					string key = AnimationKey(targetPath, animation);
					if (!context.LegacyReferences.TryGetValue(key, out List<LegacyReference> references))
					{
						references = new List<LegacyReference>();
						context.LegacyReferences.Add(key, references);
					}
					references.Add(new LegacyReference
					{
						AssetPath = assetPath,
						TypeName = behaviour.GetType().Name,
						PropertyPath = property.propertyPath,
						IsHandlerAnimation = behaviour is AnimationHandler && property.propertyPath.EndsWith(".animation", StringComparison.Ordinal),
					});
				}
			}
		}
	}

	private static string ReferenceBlocker(string assetPath, Animation animation, ConversionContext context)
	{
		if (!context.LegacyReferences.TryGetValue(AnimationKey(assetPath, animation), out List<LegacyReference> references))
		{
			return null;
		}
		foreach (LegacyReference reference in references)
		{
			if (reference.IsHandlerAnimation && context.Batch.Contains(reference.AssetPath))
			{
				continue;
			}
			return $"{reference.AssetPath}:{reference.TypeName}.{reference.PropertyPath}";
		}
		return null;
	}

	private static string LegacyConsumer(Transform transform)
	{
		for (Transform current = transform; current; current = current.parent)
		{
			foreach (MonoBehaviour behaviour in current.GetComponents<MonoBehaviour>())
			{
				if (behaviour && LegacyAnimationConsumers.Contains(behaviour.GetType().Name))
				{
					return behaviour.GetType().Name;
				}
			}
		}
		return null;
	}

	private static bool IsSkipped(Animation animation)
	{
		if (animation.gameObject.GetComponent<AnimationPlayback>())
		{
			return true;
		}
		Animator animator = animation.gameObject.GetComponent<Animator>();
		return animator && (animator.runtimeAnimatorController || animator.avatar);
	}

	private static ConversionReport ConvertPrefabWithContext(string path, ConversionContext context)
	{
		var report = new ConversionReport(path);
		GameObject root = PrefabUtility.LoadPrefabContents(path);
		try
		{
			ConvertRoot(root, path, context, report);
			if (report.Converted > 0)
			{
				GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
				if (!saved)
				{
					throw new InvalidOperationException($"Could not save prefab {path}.");
				}
				AssetDatabase.SaveAssets();
			}
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(root);
		}
		return report;
	}

	private static ConversionReport ConvertSceneWithContext(string path, ConversionContext context)
	{
		var report = new ConversionReport(path);
		Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
		foreach (GameObject root in scene.GetRootGameObjects())
		{
			ConvertRoot(root, path, context, report);
		}
		if (report.Converted > 0)
		{
			EditorSceneManager.MarkSceneDirty(scene);
			if (!EditorSceneManager.SaveScene(scene))
			{
				throw new InvalidOperationException($"Could not save scene {path}.");
			}
			AssetDatabase.SaveAssets();
		}
		return report;
	}

	private static void ConvertRoot(GameObject root, string assetPath, ConversionContext context, ConversionReport report)
	{
		Animation[] animations = root.GetComponentsInChildren<Animation>(true);
		if (animations.Length == 0)
		{
			return;
		}

		var converted = new HashSet<Animation>();
		foreach (Animation animation in animations)
		{
			if (IsSkipped(animation))
			{
				report.Skipped.Add($"{PathOf(animation.transform)} is not converted");
				foreach (AnimationClip clip in ReadClips(animation))
				{
					if (clip)
					{
						context.SkippedClips.Add(clip);
					}
				}
				continue;
			}
			if (!IsOwned(animation, context))
			{
				report.Skipped.Add($"{PathOf(animation.transform)} is outside this batch");
				continue;
			}
			string referenceBlocker = ReferenceBlocker(assetPath, animation, context);
			if (referenceBlocker != null)
			{
				report.Skipped.Add($"{PathOf(animation.transform)} has a serialized reference from {referenceBlocker}");
				Debug.LogWarning($"Not converting {PathOf(animation.transform)} in {assetPath}: serialized reference from {referenceBlocker} still has type Animation. Rebind it to AnimationPlayback first.", animation);
				foreach (AnimationClip clip in ReadClips(animation))
				{
					if (clip)
					{
						context.SkippedClips.Add(clip);
					}
				}
				continue;
			}
			string consumer = LegacyConsumer(animation.transform);
			if (consumer != null)
			{
				report.Skipped.Add($"{PathOf(animation.transform)} still calls Animation from {consumer}");
				Debug.LogWarning($"Not converting {PathOf(animation.transform)} in {assetPath}: {consumer} still calls UnityEngine.Animation. Port that code path first.", animation);
				foreach (AnimationClip clip in ReadClips(animation))
				{
					if (clip)
					{
						context.SkippedClips.Add(clip);
					}
				}
				continue;
			}
			converted.Add(animation);
		}
		if (converted.Count == 0)
		{
			return;
		}

		foreach (Animation animation in converted)
		{
			List<AnimationClip> clips = ReadClips(animation);
			foreach (AnimationClip clip in clips)
			{
				ResolveClip(clip, assetPath, context, report);
			}
			ResolveClip(animation.clip, assetPath, context, report);
		}

		foreach (Animation animation in converted)
		{
			List<AnimationClip> clips = ReadClips(animation);
			AnimationClip defaultClip = animation.clip;
			var mapped = new List<AnimationClip>(clips.Count);
			foreach (AnimationClip clip in clips)
			{
				mapped.Add(clip && context.ClipMap.TryGetValue(clip, out AnimationClip replacement) ? replacement : clip);
			}
			AnimationClip mappedDefault = defaultClip && context.ClipMap.TryGetValue(defaultClip, out AnimationClip defaultReplacement)
				? defaultReplacement
				: defaultClip;

			AnimationPlayback playback = animation.gameObject.AddComponent<AnimationPlayback>();
			playback.enabled = animation.enabled;
			using (var serialized = new SerializedObject(playback))
			{
				serialized.FindProperty("m_Clip").objectReferenceValue = mappedDefault;
				SerializedProperty clipArray = serialized.FindProperty("m_Clips");
				SerializedProperty nameArray = serialized.FindProperty("m_ClipNames");
				SerializedProperty wrapArray = serialized.FindProperty("m_ClipWrapModes");
				clipArray.arraySize = mapped.Count;
				nameArray.arraySize = mapped.Count;
				wrapArray.arraySize = mapped.Count;
				for (int i = 0; i < mapped.Count; i++)
				{
					AnimationClip clip = mapped[i];
					clipArray.GetArrayElementAtIndex(i).objectReferenceValue = clip;
					nameArray.GetArrayElementAtIndex(i).stringValue = clip ? clip.name : string.Empty;
					AnimationClip original = clips[i];
					wrapArray.GetArrayElementAtIndex(i).intValue = original && context.RecordedWrap.TryGetValue(original, out PlaybackWrapMode wrap)
						? (int)wrap
						: 0;
				}
				serialized.FindProperty("m_PlayAutomatically").boolValue = animation.playAutomatically;
				serialized.FindProperty("m_WrapMode").intValue = (int)animation.wrapMode;
				serialized.FindProperty("m_Clock").intValue = (int)animation.updateMode;
				serialized.FindProperty("m_Culling").intValue = animation.cullingType == AnimationCullingType.AlwaysAnimate ? 0 : 1;
				serialized.FindProperty("m_AnimatePhysics").boolValue = animation.animatePhysics;
				WriteMaterialCurves(serialized, clips, mapped);
				serialized.ApplyModifiedPropertiesWithoutUndo();
			}

			RewireAnimationHandlers(root, animation, playback, report);
			RebindNullPlaybackFields(root, playback, report);
			report.RemainingReferences += CountRemainingReferences(root, animation);
			UnityEngine.Object.DestroyImmediate(animation, true);
			report.Converted++;
			report.Components.Add($"{PathOf(playback.transform)}: {mapped.Count} clip(s)");
		}
	}

	// A Playables graph does not sample the legacy Material bindings that a mask
	// fade uses. Copy those curves onto the component so the runtime adapter can
	// evaluate them on the same clock and with the same weights.
	private static void WriteMaterialCurves(SerializedObject serialized, List<AnimationClip> originals, List<AnimationClip> mapped)
	{
		var entries = new List<MaterialCurveData>();
		for (int i = 0; i < originals.Count; i++)
		{
			AnimationClip original = originals[i];
			if (!original)
			{
				continue;
			}
			foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(original))
			{
				string property;
				if (typeof(Renderer).IsAssignableFrom(binding.type))
				{
					if (binding.propertyName == "m_Enabled")
					{
						property = "m_Enabled";
					}
					else if (binding.propertyName.StartsWith("material.", StringComparison.Ordinal))
					{
						property = binding.propertyName.Substring("material.".Length);
					}
					else
					{
						continue;
					}
				}
				else if (binding.type == typeof(Material))
				{
					property = binding.propertyName;
				}
				else
				{
					continue;
				}
				AnimationCurve curve = AnimationUtility.GetEditorCurve(original, binding);
				if (curve != null)
				{
					entries.Add(new MaterialCurveData
					{
						Clip = mapped[i] ? mapped[i].name : original.name,
						Path = binding.path,
						Property = property,
						Curve = curve,
					});
				}
			}
		}
		SerializedProperty curves = serialized.FindProperty("m_MaterialCurves");
		curves.arraySize = entries.Count;
		for (int i = 0; i < entries.Count; i++)
		{
			SerializedProperty entry = curves.GetArrayElementAtIndex(i);
			entry.FindPropertyRelative("clip").stringValue = entries[i].Clip;
			entry.FindPropertyRelative("path").stringValue = entries[i].Path;
			entry.FindPropertyRelative("property").stringValue = entries[i].Property;
			entry.FindPropertyRelative("curve").animationCurveValue = entries[i].Curve;
		}
	}

	private sealed class MaterialCurveData
	{
		public string Clip;

		public string Path;

		public string Property;

		public AnimationCurve Curve;
	}

	private static List<AnimationClip> ReadClips(Animation animation)
	{
		var clips = new List<AnimationClip>();
		using (var serialized = new SerializedObject(animation))
		{
			SerializedProperty animations = serialized.FindProperty("m_Animations");
			if (animations == null)
			{
				return clips;
			}
			for (int i = 0; i < animations.arraySize; i++)
			{
				clips.Add(animations.GetArrayElementAtIndex(i).objectReferenceValue as AnimationClip);
			}
		}
		return clips;
	}

	private static AnimationClip ResolveClip(AnimationClip clip, string assetPath, ConversionContext context, ConversionReport report)
	{
		if (!clip)
		{
			return null;
		}
		if (context.ClipMap.TryGetValue(clip, out AnimationClip mapped))
		{
			return mapped;
		}
		// Read the legacy values before the flag changes: wrapMode is a
		// legacy-only setting and the curve-derived length is replaced by
		// AnimationClipSettings.stopTime for a non-legacy clip.
		if (!context.RecordedWrap.ContainsKey(clip))
		{
			context.RecordedWrap.Add(clip, (PlaybackWrapMode)clip.wrapMode);
			context.RecordedLength.Add(clip, clip.length);
		}
		bool shared = context.SkippedClips.Contains(clip) || CountExternalReferences(clip, assetPath, context.Batch) > 0;
		AnimationClip resolved = shared ? IsolatedCopy(clip, report) : clip;
		context.ClipMap.Add(clip, resolved);
		return resolved;
	}

	// Runs only after every prefab/scene in the batch saved successfully. The
	// legacy flag is global on the clip, so flipping it before the owners are
	// on disk would break the old components if a later save failed.
	private static void ApplyClipChanges(ConversionContext context)
	{
		var flipped = new HashSet<AnimationClip>();
		foreach (KeyValuePair<AnimationClip, AnimationClip> entry in context.ClipMap)
		{
			AnimationClip clip = entry.Value;
			if (!clip || !flipped.Add(clip) || !clip.legacy)
			{
				continue;
			}
			float legacyLength = context.RecordedLength[entry.Key];
			clip.legacy = false;
			AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
			settings.startTime = 0f;
			settings.stopTime = legacyLength;
			AnimationUtility.SetAnimationClipSettings(clip, settings);
			ClearEditorCurveCache(clip);
			EditorUtility.SetDirty(clip);
		}
		AssetDatabase.SaveAssets();
	}

	// AnimationUtility.GetCurveBindings populates an editor-only mirror of the
	// curves (m_EditorCurves) that Unity then writes into the .anim file. It is
	// not runtime data; clear it so the cutover diff stays the legacy flag, the
	// settings and the bindings instead of hundreds of duplicated keyframes.
	private static void ClearEditorCurveCache(AnimationClip clip)
	{
		using (var serialized = new SerializedObject(clip))
		{
			SerializedProperty curves = serialized.FindProperty("m_EditorCurves");
			if (curves != null)
			{
				curves.arraySize = 0;
			}
			SerializedProperty euler = serialized.FindProperty("m_EulerEditorCurves");
			if (euler != null)
			{
				euler.arraySize = 0;
			}
			serialized.ApplyModifiedPropertiesWithoutUndo();
		}
	}

	private static AnimationClip IsolatedCopy(AnimationClip clip, ConversionReport report)
	{
		string source = AssetDatabase.GetAssetPath(clip);
		string folder = "Assets/AnimationClip/Playback";
		if (!AssetDatabase.IsValidFolder(folder))
		{
			AssetDatabase.CreateFolder("Assets/AnimationClip", "Playback");
		}
		string copyPath = folder + "/" + Path.GetFileNameWithoutExtension(source) + "_Playback.anim";
		if (!File.Exists(copyPath))
		{
			if (!AssetDatabase.CopyAsset(source, copyPath))
			{
				throw new InvalidOperationException($"Could not copy {source} to {copyPath}");
			}
			report.ClipsCopied.Add(copyPath);
		}
		return AssetDatabase.LoadAssetAtPath<AnimationClip>(copyPath);
	}

	private static int CountExternalReferences(AnimationClip clip, string assetPath, ISet<string> batch)
	{
		string clipPath = AssetDatabase.GetAssetPath(clip);
		if (string.IsNullOrEmpty(clipPath))
		{
			return 0;
		}
		string guid = AssetDatabase.AssetPathToGUID(clipPath);
		if (string.IsNullOrEmpty(guid))
		{
			return 0;
		}
		string needle = "guid: " + guid;
		int count = 0;
		foreach (string path in AssetDatabase.GetAllAssetPaths())
		{
			if (!path.StartsWith("Assets/", StringComparison.Ordinal) || path == assetPath)
			{
				continue;
			}
			if (batch != null && batch.Contains(path))
			{
				continue;
			}
			if (!path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			if (AssetText(path).IndexOf(needle, StringComparison.Ordinal) >= 0)
			{
				count++;
			}
		}
		return count;
	}

	private static string AssetText(string path)
	{
		if (!s_AssetText.TryGetValue(path, out string text))
		{
			text = File.ReadAllText(path);
			s_AssetText.Add(path, text);
		}
		return text;
	}

	private static void RewireAnimationHandlers(GameObject root, Animation animation, AnimationPlayback playback, ConversionReport report)
	{
		foreach (AnimationHandler handler in root.GetComponentsInChildren<AnimationHandler>(true))
		{
			using (var serialized = new SerializedObject(handler))
			{
				SerializedProperty states = serialized.FindProperty("m_states");
				bool changed = false;
				for (int i = 0; i < states.arraySize; i++)
				{
					SerializedProperty animations = states.GetArrayElementAtIndex(i).FindPropertyRelative("animations");
					for (int j = 0; j < animations.arraySize; j++)
					{
						SerializedProperty info = animations.GetArrayElementAtIndex(j);
						if (info.FindPropertyRelative("animation").objectReferenceValue == animation)
						{
							info.FindPropertyRelative("playback").objectReferenceValue = playback;
							info.FindPropertyRelative("animation").objectReferenceValue = null;
							changed = true;
						}
					}
				}
				if (changed)
				{
					serialized.ApplyModifiedPropertiesWithoutUndo();
					report.ReferencesRewired++;
				}
			}
		}
	}

	private static void RebindNullPlaybackFields(GameObject root, AnimationPlayback playback, ConversionReport report)
	{
		if (root.GetComponentsInChildren<AnimationPlayback>(true).Length != 1)
		{
			return;
		}
		foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (!behaviour)
			{
				continue;
			}
			using (var serialized = new SerializedObject(behaviour))
			{
				SerializedProperty property = serialized.GetIterator();
				bool changed = false;
				while (property.NextVisible(true))
				{
					if (property.propertyType != SerializedPropertyType.ObjectReference
						|| property.objectReferenceValue != null
						|| property.type.IndexOf("AnimationPlayback", StringComparison.Ordinal) < 0
						|| property.name.IndexOf("animation", StringComparison.OrdinalIgnoreCase) < 0)
					{
						continue;
					}
					property.objectReferenceValue = playback;
					changed = true;
				}
				if (changed)
				{
					serialized.ApplyModifiedPropertiesWithoutUndo();
					report.ReferencesRewired++;
				}
			}
		}
	}

	private static int CountRemainingReferences(GameObject root, Animation animation)
	{
		int remaining = 0;
		foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (!behaviour || behaviour is AnimationHandler)
			{
				continue;
			}
			using (var serialized = new SerializedObject(behaviour))
			{
				SerializedProperty property = serialized.GetIterator();
				while (property.NextVisible(true))
				{
					if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == animation)
					{
						Debug.LogWarning($"AnimationPlayback conversion left a reference in {behaviour.GetType().Name}.{property.propertyPath}", behaviour);
						remaining++;
					}
				}
			}
		}
		return remaining;
	}

	private static void ValidateAsset(string path)
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
		if (prefab)
		{
			int animations = prefab.GetComponentsInChildren<Animation>(true).Length;
			int playbacks = prefab.GetComponentsInChildren<AnimationPlayback>(true).Length;
			Debug.Log($"{path}: Animation={animations} AnimationPlayback={playbacks}");
			return;
		}
		Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
		int sceneAnimations = 0;
		int scenePlaybacks = 0;
		foreach (GameObject root in scene.GetRootGameObjects())
		{
			sceneAnimations += root.GetComponentsInChildren<Animation>(true).Length;
			scenePlaybacks += root.GetComponentsInChildren<AnimationPlayback>(true).Length;
		}
		Debug.Log($"{path}: Animation={sceneAnimations} AnimationPlayback={scenePlaybacks}");
	}

	private static string PathOf(Transform transform)
	{
		var parts = new List<string>();
		while (transform)
		{
			parts.Add(transform.name);
			transform = transform.parent;
		}
		parts.Reverse();
		return string.Join("/", parts);
	}

	private sealed class ConversionContext
	{
		public ISet<string> Batch;

		public ISet<string> OwnedClips;

		public readonly HashSet<AnimationClip> AlreadyConvertedClips = new HashSet<AnimationClip>();

		public readonly Dictionary<string, List<LegacyReference>> LegacyReferences = new Dictionary<string, List<LegacyReference>>();

		public readonly HashSet<AnimationClip> SkippedClips = new HashSet<AnimationClip>();

		public readonly Dictionary<AnimationClip, AnimationClip> ClipMap = new Dictionary<AnimationClip, AnimationClip>();

		public readonly Dictionary<AnimationClip, PlaybackWrapMode> RecordedWrap = new Dictionary<AnimationClip, PlaybackWrapMode>();

		public readonly Dictionary<AnimationClip, float> RecordedLength = new Dictionary<AnimationClip, float>();
	}

	public sealed class ConversionReport
	{
		public ConversionReport(string path)
		{
			Path = path;
		}

		public string Path { get; }

		public int Converted;

		public int ReferencesRewired;

		public int RemainingReferences;

		public readonly List<string> Components = new List<string>();

		public readonly List<string> ClipsCopied = new List<string>();

		public readonly List<string> Skipped = new List<string>();

		public override string ToString()
		{
			var text = new StringBuilder();
			text.AppendLine($"{Path}: {Converted} component(s), {ReferencesRewired} reference(s), {RemainingReferences} remaining");
			foreach (string component in Components)
			{
				text.AppendLine($"  {component}");
			}
			foreach (string copy in ClipsCopied)
			{
				text.AppendLine($"  copied clip {copy}");
			}
			foreach (string skipped in Skipped)
			{
				text.AppendLine($"  skipped {skipped}");
			}
			return text.ToString();
		}
	}
}
