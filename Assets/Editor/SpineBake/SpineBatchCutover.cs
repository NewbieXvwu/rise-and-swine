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
// the data asset's default mix; the slot renderers take the source
// MeshRenderer's sorting layer, sorting order and enabled state. Nothing is
// sampled here: the bones keep the setup pose and Awake applies the initial
// animation, as SkeletonAnimation.Initialize did. A rerun after a rebake finds
// the players it made by their clip and refreshes them by path.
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
		public int SortingLayer;
		public int SortingOrder;
		public bool Enabled;
	}

	private static readonly Rig[] Rigs =
	{
		new Rig { Name = "CakeBar", Data = "Assets/ScriptableObject/CakeBar_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameFlightMenu.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "EpicWow", Data = "Assets/ScriptableObject/EpicWow_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/LootCratePopup.prefab", "Assets/Prefab/Wow.prefab", "Assets/Prefab/InGameLevelCompleteMenu.prefab", "Assets/Prefab/Slot.prefab" }, Scenes = new[] { "Assets/Scene/Scenes/UI/CakeRaceMenu.unity", "Assets/Scene/Scenes/UI/KingPigFeed.unity" } },
		new Rig { Name = "JackPotStar", Data = "Assets/ScriptableObject/JackPotStar_SkeletonData.asset", Prefabs = Array.Empty<string>(), Scenes = new[] { "Assets/Scene/Scenes/UI/MainMenu.unity" } },
		new Rig { Name = "Loot_Box_Scrap", Data = "Assets/ScriptableObject/Loot_Box_Scrap_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/LootRewardCommon.prefab", "Assets/Prefab/LootRewardEpic.prefab", "Assets/Prefab/LootRewardLegendary.prefab", "Assets/Prefab/LootRewardRare.prefab", "Assets/Prefab/LootRewardBackface.prefab" }, Scenes = Array.Empty<string>() },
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

	private static void CutPrefab(Rig rig, SkeletonDataAsset data, string donorPath, string prefabPath)
	{
		GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
		GameObject donor = PrefabUtility.LoadPrefabContents(donorPath);
		try
		{
			int count = CutHierarchy(root.transform, data, donor);
			if (count == 0) throw new InvalidOperationException(rig.Name + ": no SkeletonAnimation or baked player in " + prefabPath);
			CheckDepthBand(prefabPath, new[] { root });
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
			CheckDepthBand(scenePath, scene.GetRootGameObjects());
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
			CopyBoneChildren(donor.transform, cut.Target, cut.Bones, cut.Target.gameObject.layer, cut.Config);
			SpineCompactPlayback playback = cut.Target.GetComponent<SpineCompactPlayback>();
			if (playback == null) playback = cut.Target.gameObject.AddComponent<SpineCompactPlayback>();
			playback.Configure(donorPlayback.Clip, cut.Config.AnimationName, cut.Config.Loop);
			playback.TimeScale = cut.Config.TimeScale;
			playback.SetTimeSource(cut.Config.Realtime ? SpineCompactPlayback.TimeSource.RealTime : SpineCompactPlayback.TimeSource.Scaled);
			playback.SetDefaultMix(data.defaultMix);
			AssignPlaybackFields(cut.Target.root, playback);
		}
		return cuts.Count;
	}

	/// <summary>The serialized SkeletonAnimation configuration, not its runtime state.</summary>
	private static SourceConfig ReadSource(SkeletonAnimation animation)
	{
		var serialized = new SerializedObject(animation);
		Renderer renderer = animation.GetComponent<Renderer>();
		return new SourceConfig
		{
			AnimationName = serialized.FindProperty("_animationName").stringValue ?? string.Empty,
			Loop = serialized.FindProperty("loop").boolValue,
			TimeScale = serialized.FindProperty("timeScale").floatValue,
			Realtime = animation is RealtimeSkeletonAnimation,
			SortingLayer = renderer != null ? renderer.sortingLayerID : 0,
			SortingOrder = renderer != null ? renderer.sortingOrder : 0,
			Enabled = renderer == null || renderer.enabled,
		};
	}

	private static SourceConfig ReadBaked(SpineCompactPlayback playback)
	{
		SpineBakedRenderer[] renderers = SpineCompactSkeleton.CollectOwnRenderers(playback.transform);
		MeshRenderer renderer = renderers.Length > 0 ? renderers[0].GetComponent<MeshRenderer>() : null;
		return new SourceConfig
		{
			AnimationName = playback.AnimationName ?? string.Empty,
			Loop = playback.Loop,
			TimeScale = playback.TimeScale,
			Realtime = playback.CurrentTimeSource == SpineCompactPlayback.TimeSource.RealTime,
			SortingLayer = renderer != null ? renderer.sortingLayerID : 0,
			SortingOrder = renderer != null ? renderer.sortingOrder : 0,
			Enabled = renderer == null || renderer.enabled,
		};
	}

	/// <summary>The SkeletonUtility follower of each bone; it becomes that bone, so socket children follow.</summary>
	private static Dictionary<string, Transform> SourceBones(SkeletonAnimation animation)
	{
		var bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
		foreach (SkeletonUtilityBone bone in animation.GetComponentsInChildren<SkeletonUtilityBone>(true))
		{
			if (bone.mode != SkeletonUtilityBone.Mode.Follow || !bone.position || !bone.rotation || !bone.scale)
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

	private static void RemoveSkeleton(GameObject owner)
	{
		foreach (SkeletonUtilityBone bone in owner.GetComponentsInChildren<SkeletonUtilityBone>(true)) UnityEngine.Object.DestroyImmediate(bone);
		foreach (SkeletonUtility utility in owner.GetComponentsInChildren<SkeletonUtility>(true)) UnityEngine.Object.DestroyImmediate(utility);
		SkeletonAnimation animation = owner.GetComponent<SkeletonAnimation>();
		if (animation != null) UnityEngine.Object.DestroyImmediate(animation);
		SkeletonRenderer renderer = owner.GetComponent<SkeletonRenderer>();
		if (renderer != null) UnityEngine.Object.DestroyImmediate(renderer);
		MeshRenderer mesh = owner.GetComponent<MeshRenderer>();
		if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
		MeshFilter filter = owner.GetComponent<MeshFilter>();
		if (filter != null) UnityEngine.Object.DestroyImmediate(filter);
	}

	private static void CopyBoneChildren(Transform source, Transform parent, Dictionary<string, Transform> bones, int layer, SourceConfig config)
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
			CopyRenderer(child.gameObject, target.gameObject, config);
			CopyBoneChildren(child, target, bones, layer, config);
		}
	}

	private static void AssignPlaybackFields(Transform root, SpineCompactPlayback playback)
	{
		foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (behaviour is LootCrateOpenDialog) Assign(behaviour, "closeBtnAnimation", playback);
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

	private static void CopyRenderer(GameObject source, GameObject target, SourceConfig config)
	{
		SpineBakedRenderer sourceBaked = source.GetComponent<SpineBakedRenderer>();
		if (sourceBaked == null) return;
		MeshFilter filter = target.GetComponent<MeshFilter>();
		if (filter == null) filter = target.AddComponent<MeshFilter>();
		filter.sharedMesh = null;
		MeshRenderer sourceRenderer = source.GetComponent<MeshRenderer>();
		MeshRenderer renderer = target.GetComponent<MeshRenderer>();
		if (renderer == null) renderer = target.AddComponent<MeshRenderer>();
		renderer.sharedMaterials = sourceRenderer.sharedMaterials;
		renderer.sortingLayerID = config.SortingLayer;
		renderer.sortingOrder = config.SortingOrder;
		renderer.enabled = config.Enabled;
		renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		renderer.receiveShadows = false;
		SpineBakedRenderer baked = target.GetComponent<SpineBakedRenderer>();
		if (baked == null) baked = target.AddComponent<SpineBakedRenderer>();
		EditorUtility.CopySerialized(sourceBaked, baked);
	}

	/// <summary>
	/// The draw-order depth band behind the root must not reach another
	/// renderer that sorts with the skeleton (same layer and order) at rest,
	/// or the band would change which of them is in front. The frontmost slot
	/// is at the root's depth, where the source mesh was.
	/// </summary>
	private static void CheckDepthBand(string path, GameObject[] roots)
	{
		var players = new List<SpineCompactPlayback>();
		var others = new List<Renderer>();
		foreach (GameObject root in roots)
		{
			players.AddRange(root.GetComponentsInChildren<SpineCompactPlayback>(true));
			foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
			{
				if (renderer.GetComponent<SpineBakedRenderer>() == null) others.Add(renderer);
			}
		}
		foreach (SpineCompactPlayback player in players)
		{
			SpineBakedRenderer[] slots = SpineCompactSkeleton.CollectOwnRenderers(player.transform);
			if (slots.Length == 0) continue;
			MeshRenderer first = slots[0].GetComponent<MeshRenderer>();
			int slotCount = 0;
			foreach (SpineBakedRenderer slot in slots) slotCount = Mathf.Max(slotCount, slot.SlotIndex + 1);
			float near = player.transform.position.z;
			float far = player.transform.TransformPoint(new Vector3(0f, 0f, SpineCompactSkeleton.DrawDepth(0, slotCount))).z;
			float low = Mathf.Min(near, far);
			float high = Mathf.Max(near, far);
			foreach (Renderer other in others)
			{
				if (other.sortingLayerID != first.sortingLayerID || other.sortingOrder != first.sortingOrder) continue;
				float z = other.transform.position.z;
				if (z > low && z < high)
				{
					throw new InvalidOperationException(path + ": " + other.name + " sorts at z " + z.ToString("R") + " inside the draw-order band of " + player.name + " [" + low.ToString("R") + ", " + high.ToString("R") + "]");
				}
			}
		}
	}
}
