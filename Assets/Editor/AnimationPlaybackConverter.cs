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
/// Minimal pilot converter for the animation migration. It replaces legacy
/// <see cref="Animation" /> components with <see cref="AnimationPlayback" />,
/// keeps the clip order and per-clip legacy wrap mode, and rewires the
/// AnimationHandler fields that point at the converted components.
/// </summary>
public static class AnimationPlaybackConverter
{
	private static readonly Dictionary<string, string> s_AssetText = new Dictionary<string, string>();

	[MenuItem("Tools/Rise and Swine/Animation/Convert Pilot Assets")]
	public static void ConvertPilot()
	{
		var batch = new HashSet<string>
		{
			"Assets/Prefab/Bird_Blue.prefab",
			"Assets/Prefab/Bird_Red.prefab",
			"Assets/Prefab/Bird_Yellow.prefab",
			"Assets/Prefab/CrossPromotionOverlay.prefab",
			"Assets/Scene/Scenes/UI/StarLevelTransition.unity",
		};
		var reports = new List<ConversionReport>
		{
			ConvertPrefab("Assets/Prefab/Bird_Blue.prefab", batch),
			ConvertPrefab("Assets/Prefab/Bird_Red.prefab", batch),
			ConvertPrefab("Assets/Prefab/Bird_Yellow.prefab", batch),
			ConvertPrefab("Assets/Prefab/CrossPromotionOverlay.prefab", batch),
			ConvertScene("Assets/Scene/Scenes/UI/StarLevelTransition.unity", batch),
		};
		var summary = new StringBuilder("AnimationPlayback pilot conversion\n");
		foreach (ConversionReport report in reports)
		{
			summary.AppendLine(report.ToString());
		}
		Debug.Log(summary.ToString());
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
		return ConvertPrefab(path, null);
	}

	public static ConversionReport ConvertPrefab(string path, ISet<string> batch)
	{
		var report = new ConversionReport(path);
		GameObject root = PrefabUtility.LoadPrefabContents(path);
		try
		{
			ConvertRoot(root, path, batch, report);
			if (report.Converted > 0)
			{
				PrefabUtility.SaveAsPrefabAsset(root, path);
				AssetDatabase.SaveAssets();
			}
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(root);
		}
		return report;
	}

	public static ConversionReport ConvertScene(string path)
	{
		return ConvertScene(path, null);
	}

	public static ConversionReport ConvertScene(string path, ISet<string> batch)
	{
		var report = new ConversionReport(path);
		Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
		foreach (GameObject root in scene.GetRootGameObjects())
		{
			ConvertRoot(root, path, batch, report);
		}
		if (report.Converted > 0)
		{
			EditorSceneManager.MarkSceneDirty(scene);
			EditorSceneManager.SaveScene(scene);
			AssetDatabase.SaveAssets();
		}
		return report;
	}

	private static void ConvertRoot(GameObject root, string assetPath, ISet<string> batch, ConversionReport report)
	{
		Animation[] animations = root.GetComponentsInChildren<Animation>(true);
		if (animations.Length == 0)
		{
			return;
		}

		var converted = new HashSet<Animation>();
		var clipMap = new Dictionary<AnimationClip, AnimationClip>();
		foreach (Animation animation in animations)
		{
			if (animation.gameObject.GetComponent<AnimationPlayback>())
			{
				report.Skipped.Add($"{PathOf(animation.transform)} already has AnimationPlayback");
				continue;
			}
			Animator animator = animation.gameObject.GetComponent<Animator>();
			if (animator && (animator.runtimeAnimatorController || animator.avatar))
			{
				report.Skipped.Add($"{PathOf(animation.transform)} has an Animator with a controller or avatar");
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
			for (int i = 0; i < clips.Count; i++)
			{
				AnimationClip clip = clips[i];
				if (!clip || clipMap.ContainsKey(clip))
				{
					continue;
				}
				clipMap.Add(clip, ResolveClip(clip, assetPath, batch, report));
			}
		}

		foreach (Animation animation in converted)
		{
			List<AnimationClip> clips = ReadClips(animation);
			AnimationClip defaultClip = animation.clip;
			var mapped = new List<AnimationClip>(clips.Count);
			foreach (AnimationClip clip in clips)
			{
				mapped.Add(clip && clipMap.TryGetValue(clip, out AnimationClip replacement) ? replacement : clip);
			}
			AnimationClip mappedDefault = defaultClip && clipMap.TryGetValue(defaultClip, out AnimationClip defaultReplacement)
				? defaultReplacement
				: defaultClip;

			AnimationPlayback playback = animation.gameObject.AddComponent<AnimationPlayback>();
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
					wrapArray.GetArrayElementAtIndex(i).intValue = clip ? (int)clip.wrapMode : 0;
				}
				serialized.FindProperty("m_PlayAutomatically").boolValue = animation.playAutomatically;
				serialized.FindProperty("m_WrapMode").intValue = (int)animation.wrapMode;
				serialized.FindProperty("m_Clock").intValue = (int)animation.updateMode;
				serialized.FindProperty("m_Culling").intValue = animation.cullingType == AnimationCullingType.AlwaysAnimate ? 0 : 1;
				serialized.FindProperty("m_AnimatePhysics").boolValue = animation.animatePhysics;
				serialized.ApplyModifiedPropertiesWithoutUndo();
			}

			RewireAnimationHandlers(root, animation, playback, report);
			report.RemainingReferences += CountRemainingReferences(root, animation);
			UnityEngine.Object.DestroyImmediate(animation, true);
			report.Converted++;
			report.Components.Add($"{PathOf(playback.transform)}: {mapped.Count} clip(s)");
		}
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

	private static AnimationClip ResolveClip(AnimationClip clip, string assetPath, ISet<string> batch, ConversionReport report)
	{
		if (!clip)
		{
			return null;
		}
		int external = CountExternalReferences(clip, assetPath, batch);
		AnimationClip resolved = clip;
		if (external > 0)
		{
			resolved = IsolatedCopy(clip, report);
		}
		if (resolved.legacy)
		{
			// A legacy clip derives its length from its curves. A non-legacy
			// clip uses AnimationClipSettings.stopTime, which is 1 second for
			// several of the shipped clips, so carry the legacy length over
			// before the flag changes.
			float legacyLength = resolved.length;
			resolved.legacy = false;
			AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(resolved);
			settings.startTime = 0f;
			settings.stopTime = legacyLength;
			AnimationUtility.SetAnimationClipSettings(resolved, settings);
			EditorUtility.SetDirty(resolved);
		}
		return resolved;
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
