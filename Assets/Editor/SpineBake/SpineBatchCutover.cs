using System;
using System.Collections.Generic;
using Spine.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Bakes the batch 1 rigs and cuts every SkeletonAnimation that uses them over
// to SpineCompactPlayback in place. The source configuration is copied as it
// was: the initial animation and its loop flag (an empty one stays empty), the
// component time scale, the real-time clock of a RealtimeSkeletonAnimation and
// the data asset's default mix. The source MeshFilter and MeshRenderer stay on
// the skeleton with their sorting, enabled state and file IDs: the player
// draws the whole skeleton into that renderer, as SkeletonRenderer did.
// Nothing is sampled here: the bones keep the setup pose and Awake applies the
// initial animation, as SkeletonAnimation.Initialize did. A rerun after a
// rebake finds the players it made by their clip and refreshes them by path.
public static class SpineBatchCutover
{
	private sealed class Rig
	{
		public string Name;
		public string Data;
		public string[] Prefabs;
		public string[] Scenes;
	}

	private sealed class SourceConfig
	{
		public string AnimationName;
		public bool Loop;
		public float TimeScale;
		public bool Realtime;
	}

	private static readonly Rig[] Rigs =
	{
		new Rig { Name = "CakeBar", Data = "Assets/ScriptableObject/CakeBar_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameFlightMenu.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "EpicWow", Data = "Assets/ScriptableObject/EpicWow_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/LootCratePopup.prefab", "Assets/Prefab/Wow.prefab", "Assets/Prefab/InGameLevelCompleteMenu.prefab", "Assets/Prefab/Slot.prefab" }, Scenes = new[] { "Assets/Scene/Scenes/UI/CakeRaceMenu.unity", "Assets/Scene/Scenes/UI/KingPigFeed.unity" } },
		new Rig { Name = "JackPotStar", Data = "Assets/ScriptableObject/JackPotStar_SkeletonData.asset", Prefabs = Array.Empty<string>(), Scenes = new[] { "Assets/Scene/Scenes/UI/MainMenu.unity" } },
		new Rig { Name = "Loot_Box_Scrap", Data = "Assets/ScriptableObject/Loot_Box_Scrap_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/LootRewardCommon.prefab", "Assets/Prefab/LootRewardEpic.prefab", "Assets/Prefab/LootRewardLegendary.prefab", "Assets/Prefab/LootRewardRare.prefab", "Assets/Prefab/LootRewardBackface.prefab" }, Scenes = Array.Empty<string>() },
	};


	private static readonly Rig[] Batch2 =
	{
		new Rig { Name = "FieldOfDreams", Data = "Assets/ScriptableObject/FieldOfDreams_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonFODSandbox.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "FindTheSkulls", Data = "Assets/ScriptableObject/FindTheSkulls_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonSkullSandbox.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "LittlePigAdventure", Data = "Assets/ScriptableObject/LittlePigAdventure_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonLPASandbox.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "RiseAndSwine", Data = "Assets/ScriptableObject/RiseAndSwine_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonForest.prefab" }, Scenes = Array.Empty<string>() },
	};
	[MenuItem("Tools/Rise and Swine/Spine Bake/Batch 1")]
	public static void BakeAndCutOver()
	{
		foreach (Rig rig in Rigs)
		{
			SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.Data);
			if (data == null) throw new InvalidOperationException("Missing " + rig.Data);
			if (data.fromAnimation.Length > 0) throw new InvalidOperationException(rig.Name + " has per-pair mixes; the cutover only carries the default mix.");
			var options = new SpineBakeOptions
			{
				OutputFolder = "Assets/SpineBaked/Batch1/" + rig.Name,
				SkinName = "default",
				DefaultAnimation = string.Empty,
				PrefabName = rig.Name + "_Baked",
			};
			SpineBakeResult result = SpineCompactBaker.BakeRig(data, options);
			foreach (string prefab in rig.Prefabs) CutPrefab(rig, data, result.PrefabPath, prefab);
			foreach (string scene in rig.Scenes) CutScene(rig, data, result.PrefabPath, scene);
			Debug.Log("Batch 1: " + rig.Name + " baked " + result.RendererCount + " renderers");
		}
		AssetDatabase.SaveAssets();
	}

	private static readonly Rig[] Batch3 =
	{
		new Rig { Name = "TuskTilDawn", Data = "Assets/ScriptableObject/TuskTilDawn_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonHalloween.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "BarrelPig", Data = "Assets/ScriptableObject/BarrelPig_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/SeasonEndDialog.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "TV_Balloon", Data = "Assets/ScriptableObject/TV_Balloon_SkeletonData.asset", Prefabs = Array.Empty<string>(), Scenes = new[] { "Assets/Scene/Scenes/UI/CakeRaceMenu.unity", "Assets/Scene/Scenes/UI/MainMenu.unity" } },
	};

	[MenuItem("Tools/Rise and Swine/Spine Bake/Batch 2")]
	public static void BakeAndCutOverBatch2()
	{
		foreach (Rig rig in Batch2)
		{
			SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.Data);
			if (data == null) throw new InvalidOperationException("Missing " + rig.Data);
			var options = new SpineBakeOptions
			{
				OutputFolder = "Assets/SpineBaked/Batch2/" + rig.Name,
				SkinName = "default",
				DefaultAnimation = string.Empty,
				PrefabName = rig.Name + "_Baked",
			};
			SpineBakeResult result = SpineCompactBaker.BakeRig(data, options);
			foreach (string prefab in rig.Prefabs) CutPrefab(rig, data, result.PrefabPath, prefab);
			Debug.Log("Batch 2: " + rig.Name + " baked " + result.RendererCount + " renderers");
		}
		AssetDatabase.SaveAssets();
	}

	private static readonly Rig[] Batch5 =
	{
		new Rig { Name = "CakeRace_MenuButton", Data = "Assets/ScriptableObject/CakeRace_MenuButton_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/CakeRaceLocked.prefab" }, Scenes = new[] { "Assets/Scene/Scenes/UI/MainMenu.unity" } },
		new Rig { Name = "Judge_Pig", Data = "Assets/ScriptableObject/Judge_Pig_SkeletonData.asset", Prefabs = Array.Empty<string>(), Scenes = Array.Empty<string>() },
		new Rig { Name = "FindTheStatues", Data = "Assets/ScriptableObject/FindTheStatues_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonStatueSandbox.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "EndScreen_Score", Data = "Assets/ScriptableObject/EndScreen_Score_SkeletonData.asset", Prefabs = Array.Empty<string>(), Scenes = Array.Empty<string>() },
	};

	private static readonly Rig[] Batch4 =
	{
		new Rig { Name = "EndScreen_Banner", Data = "Assets/ScriptableObject/EndScreen_Banner_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameCakeRaceCompleteMenu.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "Level_Up_Wheel_Prize", Data = "Assets/ScriptableObject/Level_Up_Wheel_Prize_SkeletonData.asset", Prefabs = Array.Empty<string>(), Scenes = new[] { "Assets/Scene/Scenes/UI/MainMenu.unity" } },
	};

	[MenuItem("Tools/Rise and Swine/Spine Bake/Batch 3")]
	public static void BakeAndCutOverBatch3()
	{
		foreach (Rig rig in Batch3)
		{
			SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.Data);
			if (data == null) throw new InvalidOperationException("Missing " + rig.Data);
			var options = new SpineBakeOptions
			{
				OutputFolder = "Assets/SpineBaked/Batch3/" + rig.Name,
				SkinName = "default",
				DefaultAnimation = string.Empty,
				PrefabName = rig.Name + "_Baked",
			};
			SpineBakeResult result = SpineCompactBaker.BakeRig(data, options);
			foreach (string prefab in rig.Prefabs) CutPrefab(rig, data, result.PrefabPath, prefab);
			foreach (string scene in rig.Scenes) CutScene(rig, data, result.PrefabPath, scene);
			Debug.Log("Batch 3: " + rig.Name + " baked " + result.RendererCount + " renderers");
		}
		AssetDatabase.SaveAssets();
	}

	[MenuItem("Tools/Rise and Swine/Spine Bake/Batch 4")]
	public static void BakeAndCutOverBatch4()
	{
		foreach (Rig rig in Batch4)
		{
			SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.Data);
			if (data == null) throw new InvalidOperationException("Missing " + rig.Data);
			var options = new SpineBakeOptions
			{
				OutputFolder = "Assets/SpineBaked/Batch4/" + rig.Name,
				SkinName = "default",
				DefaultAnimation = string.Empty,
				PrefabName = rig.Name + "_Baked",
			};
			SpineBakeResult result = SpineCompactBaker.BakeRig(data, options);
			foreach (string prefab in rig.Prefabs) CutPrefab(rig, data, result.PrefabPath, prefab);
			foreach (string scene in rig.Scenes) CutScene(rig, data, result.PrefabPath, scene);
			Debug.Log("Batch 4: " + rig.Name + " baked " + result.RendererCount + " renderers");
		}
		AssetDatabase.SaveAssets();
	}

	[MenuItem("Tools/Rise and Swine/Spine Bake/Batch 5")]
	public static void BakeAndCutOverBatch5()
	{
		foreach (Rig rig in Batch5)
		{
			SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.Data);
			if (data == null) throw new InvalidOperationException("Missing " + rig.Data);
			var options = new SpineBakeOptions
			{
				OutputFolder = "Assets/SpineBaked/Batch5/" + rig.Name,
				SkinName = "default",
				DefaultAnimation = string.Empty,
				PrefabName = rig.Name + "_Baked",
			};
			SpineBakeResult result = SpineCompactBaker.BakeRig(data, options);
			foreach (string prefab in rig.Prefabs) CutPrefab(rig, data, result.PrefabPath, prefab);
			foreach (string scene in rig.Scenes) CutScene(rig, data, result.PrefabPath, scene);
			Debug.Log("Batch 5: " + rig.Name + " baked " + result.RendererCount + " renderers");
		}
		AssetDatabase.SaveAssets();
	}

	private static void CutPrefab(Rig rig, SkeletonDataAsset data, string donorPath, string prefabPath)
	{
		GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
		GameObject donor = PrefabUtility.LoadPrefabContents(donorPath);
		try
		{
			int count = CutHierarchy(root.transform, data, donor);
			if (count == 0) throw new InvalidOperationException(rig.Name + ": no SkeletonAnimation or baked player in " + prefabPath);
			PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(donor);
			PrefabUtility.UnloadPrefabContents(root);
		}
	}

	private static void CutScene(Rig rig, SkeletonDataAsset data, string donorPath, string scenePath)
	{
		UnityEngine.SceneManagement.Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
		GameObject donor = PrefabUtility.LoadPrefabContents(donorPath);
		try
		{
			int count = 0;
			foreach (GameObject root in scene.GetRootGameObjects())
			{
				count += CutHierarchy(root.transform, data, donor);
			}
			if (count == 0) throw new InvalidOperationException(rig.Name + ": no SkeletonAnimation or baked player in " + scenePath);
			EditorSceneManager.MarkSceneDirty(scene);
			EditorSceneManager.SaveScene(scene);
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(donor);
		}
	}

	private static int CutHierarchy(Transform root, SkeletonDataAsset data, GameObject donor)
	{
		SpineCompactPlayback donorPlayback = donor.GetComponent<SpineCompactPlayback>();
		var cuts = new List<(Transform Target, SourceConfig Config, Dictionary<string, Transform> Bones)>();
		foreach (SkeletonAnimation animation in root.GetComponentsInChildren<SkeletonAnimation>(true))
		{
			if (animation.skeletonDataAsset == data)
			{
				cuts.Add((animation.transform, ReadSource(animation), SourceBones(animation)));
			}
		}
		foreach (SpineCompactPlayback playback in root.GetComponentsInChildren<SpineCompactPlayback>(true))
		{
			if (playback.Clip == donorPlayback.Clip)
			{
				cuts.Add((playback.transform, ReadBaked(playback), BakedBones(playback.transform, donor.transform)));
			}
		}
		foreach (var cut in cuts)
		{
			RemoveSkeleton(cut.Target.gameObject);
			CopyBoneChildren(donor.transform, cut.Target, cut.Bones, cut.Target.gameObject.layer);
			CopyOverrides(donor.transform, cut.Target);
			SpineCompactPlayback playback = cut.Target.GetComponent<SpineCompactPlayback>();
			if (playback == null) playback = cut.Target.gameObject.AddComponent<SpineCompactPlayback>();
			playback.Configure(donorPlayback.Clip, cut.Config.AnimationName, cut.Config.Loop);
			playback.TimeScale = cut.Config.TimeScale;
			playback.SetTimeSource(cut.Config.Realtime ? SpineCompactPlayback.TimeSource.RealTime : SpineCompactPlayback.TimeSource.Scaled);
			playback.SetDefaultMix(data.defaultMix);
			// The Edit-mode preview mesh is never saved; the asset keeps none.
			cut.Target.GetComponent<MeshFilter>().sharedMesh = null;
			AssignPlaybackFields(cut.Target.root, playback);
		}
		return cuts.Count;
	}

	/// <summary>The serialized SkeletonAnimation configuration, not its runtime state.</summary>
	private static SourceConfig ReadSource(SkeletonAnimation animation)
	{
		var serialized = new SerializedObject(animation);
		return new SourceConfig
		{
			AnimationName = serialized.FindProperty("_animationName").stringValue ?? string.Empty,
			Loop = serialized.FindProperty("loop").boolValue,
			TimeScale = serialized.FindProperty("timeScale").floatValue,
			Realtime = animation is RealtimeSkeletonAnimation,
		};
	}

	private static SourceConfig ReadBaked(SpineCompactPlayback playback)
	{
		return new SourceConfig
		{
			AnimationName = playback.AnimationName ?? string.Empty,
			Loop = playback.Loop,
			TimeScale = playback.TimeScale,
			Realtime = playback.CurrentTimeSource == SpineCompactPlayback.TimeSource.RealTime,
		};
	}

	/// <summary>The SkeletonUtility follower of each bone; it becomes that bone, so socket children follow.</summary>
	private static Dictionary<string, Transform> SourceBones(SkeletonAnimation animation)
	{
		var bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
		foreach (SkeletonUtilityBone bone in animation.GetComponentsInChildren<SkeletonUtilityBone>(true))
		{
			if (bone.mode == SkeletonUtilityBone.Mode.Follow && (!bone.position || !bone.rotation || !bone.scale))
			{
				throw new InvalidOperationException(bone.name + " is not a full follower; baked bones cannot stand in for it.");
			}
			if (!string.IsNullOrEmpty(bone.boneName) && !bones.ContainsKey(bone.boneName))
			{
				bones[bone.boneName] = bone.transform;
			}
		}
		return bones;
	}

	/// <summary>On a rerun, the bones a previous cut made, by their name under the player.</summary>
	private static Dictionary<string, Transform> BakedBones(Transform player, Transform donor)
	{
		var bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
		var names = new HashSet<string>(StringComparer.Ordinal);
		foreach (Transform bone in donor.GetComponentsInChildren<Transform>(true))
		{
			if (bone != donor && bone.GetComponent<SpineBakedRenderer>() == null) names.Add(bone.name);
		}
		foreach (Transform candidate in player.GetComponentsInChildren<Transform>(true))
		{
			if (candidate != player && names.Contains(candidate.name) && candidate.GetComponent<SpineBakedRenderer>() == null && !bones.ContainsKey(candidate.name))
			{
				bones[candidate.name] = candidate;
			}
		}
		return bones;
	}

	private static void CopyOverrides(Transform donor, Transform target)
	{
		foreach (SkeletonUtilityBone source in donor.GetComponentsInChildren<SkeletonUtilityBone>(true))
		{
			if (source.mode != SkeletonUtilityBone.Mode.Override) continue;
			Transform bone = FindRelative(target, donor, source.transform);
			if (bone == null) continue;
			SpineCompactBoneOverride over = bone.GetComponent<SpineCompactBoneOverride>();
			if (over == null) over = bone.gameObject.AddComponent<SpineCompactBoneOverride>();
			over.Position = source.position;
			over.Rotation = source.rotation;
			over.Scale = source.scale;
			over.Alpha = source.overrideAlpha;
			over.FlipX = source.flipX;
			over.ParentReference = source.parentReference != null ? FindRelative(target, donor, source.parentReference) : null;
		}
	}

	private static Transform FindRelative(Transform targetRoot, Transform sourceRoot, Transform source)
	{
		string path = AnimationUtility.CalculateTransformPath(source, sourceRoot);
		return string.IsNullOrEmpty(path) ? targetRoot : targetRoot.Find(path);
	}

	private static void RemoveSkeleton(GameObject owner)
	{
		foreach (SkeletonUtilityBone bone in owner.GetComponentsInChildren<SkeletonUtilityBone>(true)) UnityEngine.Object.DestroyImmediate(bone);
		foreach (SkeletonUtility utility in owner.GetComponentsInChildren<SkeletonUtility>(true)) UnityEngine.Object.DestroyImmediate(utility);
		SkeletonAnimation animation = owner.GetComponent<SkeletonAnimation>();
		if (animation != null) UnityEngine.Object.DestroyImmediate(animation);
		SkeletonRenderer renderer = owner.GetComponent<SkeletonRenderer>();
		if (renderer != null) UnityEngine.Object.DestroyImmediate(renderer);
	}

	private static void CopyBoneChildren(Transform source, Transform parent, Dictionary<string, Transform> bones, int layer)
	{
		for (int i = 0; i < source.childCount; i++)
		{
			Transform child = source.GetChild(i);
			bool isRenderer = child.GetComponent<SpineBakedRenderer>() != null;
			Transform target = null;
			if (!isRenderer && bones.TryGetValue(child.name, out Transform bone))
			{
				target = bone;
				target.SetParent(parent, false);
			}
			else
			{
				Transform existing = parent.Find(child.name);
				if (existing != null && (existing.GetComponent<SpineBakedRenderer>() != null) == isRenderer)
				{
					target = existing;
				}
			}
			if (target == null)
			{
				target = new GameObject(child.name).transform;
				target.SetParent(parent, false);
			}
			target.localPosition = child.localPosition;
			target.localRotation = child.localRotation;
			target.localScale = child.localScale;
			target.gameObject.layer = layer;
			CopyRenderer(child.gameObject, target.gameObject);
			CopyBoneChildren(child, target, bones, layer);
		}
	}

	private static void AssignPlaybackFields(Transform root, SpineCompactPlayback playback)
	{
		foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (behaviour is CakeRaceComplete) Assign(behaviour, "bannerAnimation", playback);
			else if (behaviour is AnimatedButton) Assign(behaviour, "skeletonAnimation", playback);
			else if (behaviour is LootWheelRewardingRoutine) Assign(behaviour, "rewardAnimation", playback);
			else if (behaviour is LootCrateOpenDialog) Assign(behaviour, "closeBtnAnimation", playback);
			else if (behaviour is LootCrateSlot) Assign(behaviour, "skeletonAnimation", playback);
			else if (behaviour is DoubleRewardButton) Assign(behaviour, "sklAnimation", playback);
			else if (behaviour is LevelComplete) Assign(behaviour, "doubleRewardAnimation", playback);
			else if (behaviour is CakeRaceHUD) Assign(behaviour, "cakeBarAnimation", playback);
			else if (behaviour is KingsFavoriteBubble) Assign(behaviour, "anim", playback);
		}
	}

	/// <summary>
	/// Points a consumer field at the player. The field held the source
	/// SkeletonAnimation, which its new type no longer accepts, so it reads as
	/// empty (or as the source component); a field that already points at
	/// another player is kept. Each consumer root has one skeleton of a rig.
	/// </summary>
	private static void Assign(MonoBehaviour behaviour, string fieldName, SpineCompactPlayback playback)
	{
		var serialized = new SerializedObject(behaviour);
		SerializedProperty property;
		switch (fieldName)
		{
			case "bannerAnimation": property = serialized.FindProperty("bannerAnimation"); break;
			case "rewardAnimation": property = serialized.FindProperty("rewardAnimation"); break;
			case "closeBtnAnimation": property = serialized.FindProperty("closeBtnAnimation"); break;
			case "skeletonAnimation": property = serialized.FindProperty("skeletonAnimation"); break;
			case "sklAnimation": property = serialized.FindProperty("sklAnimation"); break;
			case "doubleRewardAnimation": property = serialized.FindProperty("doubleRewardAnimation"); break;
			case "cakeBarAnimation": property = serialized.FindProperty("cakeBarAnimation"); break;
			case "anim": property = serialized.FindProperty("anim"); break;
			default: return;
		}
		if (property == null)
		{
			throw new InvalidOperationException(behaviour.GetType().Name + "." + fieldName + " is not serialized.");
		}
		UnityEngine.Object current = property.objectReferenceValue;
		if (current == null || current is Component component && component.gameObject == playback.gameObject && !(current is SpineCompactPlayback))
		{
			property.objectReferenceValue = playback;
			serialized.ApplyModifiedPropertiesWithoutUndo();
		}
	}

	private static void CopyRenderer(GameObject source, GameObject target)
	{
		SpineBakedRenderer sourceBaked = source.GetComponent<SpineBakedRenderer>();
		if (sourceBaked == null) return;
		SpineBakedRenderer baked = target.GetComponent<SpineBakedRenderer>();
		if (baked == null) baked = target.AddComponent<SpineBakedRenderer>();
		EditorUtility.CopySerialized(sourceBaked, baked);
	}
}
