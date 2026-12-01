using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Spine.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SpineBatchCutover
{
	private sealed class Rig
	{
		public string Name;
		public string Data;
		public string[] Prefabs;
		public string[] Scenes;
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
			var options = new SpineBakeOptions
			{
				OutputFolder = "Assets/SpineBaked/Batch1/" + rig.Name,
				SkinName = "default",
				Loop = true,
				DefaultAnimation = string.Empty,
				PrefabName = rig.Name + "_Baked",
				AutoPlay = false,
				AddSortingGroup = false,
			};
			SpineBakeResult result = SpineCompactBaker.BakeRig(data, options);
			foreach (string prefab in rig.Prefabs) CutPrefab(rig, data, result.PrefabPath, prefab);
			foreach (string scene in rig.Scenes) CutScene(rig, data, result.PrefabPath, scene);
			Debug.Log("Batch 1: " + rig.Name + " baked " + result.RendererCount + " renderers");
		}
		AssetDatabase.SaveAssets();
	}

	public static void CutJackPot()
	{
		Rig rig = Rigs[2];
		SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.Data);
		var options = new SpineBakeOptions { OutputFolder = "Assets/SpineBaked/Batch1/JackPotStar", SkinName = "default", Loop = true, DefaultAnimation = string.Empty, PrefabName = "JackPotStar_Baked", AutoPlay = false, AddSortingGroup = false };
		SpineBakeResult result = SpineCompactBaker.BakeRig(data, options);
		CutScene(rig, data, result.PrefabPath, rig.Scenes[0]);
	}
	private static void CutPrefab(Rig rig, SkeletonDataAsset data, string donorPath, string prefabPath)
	{
		GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
		GameObject donor = PrefabUtility.LoadPrefabContents(donorPath);
		try
		{
			int count = CutHierarchy(root.transform, data, donor);
			if (count == 0) throw new InvalidOperationException(rig.Name + ": no SkeletonAnimation in " + prefabPath);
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
			if (count == 0) throw new InvalidOperationException(rig.Name + ": no SkeletonAnimation in " + scenePath);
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
		var sources = new List<SkeletonAnimation>();
		foreach (SkeletonAnimation animation in root.GetComponentsInChildren<SkeletonAnimation>(true))
		{
			if (animation.skeletonDataAsset == data) sources.Add(animation);
		}
		foreach (SkeletonAnimation source in sources)
		{
			Transform animation = source.transform;
			Renderer oldRenderer = source.GetComponent<Renderer>();
			int layer = animation.gameObject.layer;
			int sortingLayer = oldRenderer != null ? oldRenderer.sortingLayerID : 0;
			int sortingOrder = oldRenderer != null ? oldRenderer.sortingOrder : 0;
			string clip = source.AnimationName;
			bool loop = source.loop;
			bool realtime = source is RealtimeSkeletonAnimation;
			RemoveSkeleton(animation.gameObject);
			CopyBones(donor.transform, animation, layer, sortingLayer, sortingOrder);
			SpineCompactPlayback playback = animation.GetComponent<SpineCompactPlayback>();
			if (playback == null) playback = animation.gameObject.AddComponent<SpineCompactPlayback>();
			SpineCompactPlayback donorPlayback = donor.GetComponent<SpineCompactPlayback>();
			string defaultClip = string.IsNullOrEmpty(clip) ? donorPlayback.ClipName : clip;
			playback.Configure(donorPlayback.Clip, defaultClip, string.IsNullOrEmpty(clip));
			playback.SetTimeSource(realtime ? SpineCompactPlayback.TimeSource.RealTime : SpineCompactPlayback.TimeSource.Scaled);
			playback.SetDefaultMix(data.defaultMix);
			if (!string.IsNullOrEmpty(clip)) playback.PlayClip(clip, loop);
			else playback.Play(defaultClip);
			AssignPlaybackFields(animation.root, playback);
		}
		return sources.Count;
	}

	private static void RemoveSkeleton(GameObject owner)
	{
		foreach (SkeletonUtilityBone bone in owner.GetComponentsInChildren<SkeletonUtilityBone>(true)) UnityEngine.Object.DestroyImmediate(bone);
		foreach (SkeletonUtility utility in owner.GetComponentsInChildren<SkeletonUtility>(true)) UnityEngine.Object.DestroyImmediate(utility);
		SkeletonAnimation animation = owner.GetComponent<SkeletonAnimation>();
		if (animation != null) UnityEngine.Object.DestroyImmediate(animation);
		SkeletonRenderer renderer = owner.GetComponent<SkeletonRenderer>();
		if (renderer != null) UnityEngine.Object.DestroyImmediate(renderer);
		MeshFilter filter = owner.GetComponent<MeshFilter>();
		if (filter != null) UnityEngine.Object.DestroyImmediate(filter);
		MeshRenderer mesh = owner.GetComponent<MeshRenderer>();
		if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
	}

	private static void CopyBones(Transform donor, Transform animation, int layer, int sortingLayer, int sortingOrder)
	{
		var existing = new Dictionary<string, Transform>(StringComparer.Ordinal);
		foreach (Transform candidate in animation.GetComponentsInChildren<Transform>(true))
		{
			if (candidate == animation) continue;
			if (!existing.ContainsKey(candidate.name)) existing[candidate.name] = candidate;
		}
		var used = new HashSet<Transform>();
		CopyBoneChildren(donor, animation, existing, used, layer, sortingLayer, sortingOrder);
	}

	private static void CopyBoneChildren(Transform source, Transform parent, Dictionary<string, Transform> existing, HashSet<Transform> used, int layer, int sortingLayer, int sortingOrder)
	{
		for (int i = 0; i < source.childCount; i++)
		{
			Transform child = source.GetChild(i);
			Transform target = null;
			if (existing.TryGetValue(child.name, out Transform found) && !used.Contains(found))
			{
				target = found;
				used.Add(target);
				target.SetParent(parent, false);
			}
			else
			{
				var go = new GameObject(child.name);
				target = go.transform;
				target.SetParent(parent, false);
			}
			target.localPosition = child.localPosition;
			target.localRotation = child.localRotation;
			target.localScale = child.localScale;
			target.gameObject.layer = layer;
			CopyRenderer(child.gameObject, target.gameObject, sortingLayer, sortingOrder);
			CopyBoneChildren(child, target, existing, used, layer, sortingLayer, sortingOrder);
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
			else if (behaviour is LootRewardElement) Assign(behaviour, "skeletonAnimation", playback);
			else if (behaviour is LootWheel)
			{
				Assign(behaviour, "epicStarAnim", playback);
				Assign(behaviour, "rareStarAnim", playback);
				Assign(behaviour, "commonStarAnim", playback);
			}
		}
	}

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
			case "epicStarAnim": property = serialized.FindProperty("epicStarAnim"); break;
			case "rareStarAnim": property = serialized.FindProperty("rareStarAnim"); break;
			case "commonStarAnim": property = serialized.FindProperty("commonStarAnim"); break;
			default: return;
		}
		if (property != null && property.objectReferenceValue == null)
		{
			property.objectReferenceValue = playback;
			serialized.ApplyModifiedPropertiesWithoutUndo();
		}
	}

	private static void CopyRenderer(GameObject source, GameObject target, int sortingLayer, int sortingOrder)
	{
		MeshFilter sourceFilter = source.GetComponent<MeshFilter>();
		if (sourceFilter != null)
		{
			MeshFilter filter = target.GetComponent<MeshFilter>();
			if (filter == null) filter = target.AddComponent<MeshFilter>();
			filter.sharedMesh = sourceFilter.sharedMesh;
		}
		MeshRenderer sourceRenderer = source.GetComponent<MeshRenderer>();
		if (sourceRenderer == null) return;
		MeshRenderer renderer = target.GetComponent<MeshRenderer>();
		if (renderer == null) renderer = target.AddComponent<MeshRenderer>();
		renderer.sharedMaterials = sourceRenderer.sharedMaterials;
		renderer.sortingLayerID = sortingLayer;
		SpineBakedRenderer sourceBakedForOrder = source.GetComponent<SpineBakedRenderer>();
		renderer.sortingOrder = sortingOrder + (sourceBakedForOrder != null ? sourceBakedForOrder.SlotIndex : 0);
		renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		renderer.receiveShadows = false;
		SpineBakedRenderer sourceBaked = source.GetComponent<SpineBakedRenderer>();
		if (sourceBaked != null)
		{
			SpineBakedRenderer baked = target.GetComponent<SpineBakedRenderer>();
			if (baked == null) baked = target.AddComponent<SpineBakedRenderer>();
			baked.SlotIndex = sourceBaked.SlotIndex;
			baked.SlotName = sourceBaked.SlotName;
			baked.AttachmentName = sourceBaked.AttachmentName;
			baked.MeshIndex = sourceBaked.MeshIndex;
			baked.SetupEnabled = sourceBaked.SetupEnabled;
			baked.SetupColor = sourceBaked.SetupColor;
			baked.Color = sourceBaked.Color;
			baked.AnimateColor = sourceBaked.AnimateColor;
			renderer.enabled = sourceBaked.SetupEnabled;
		}
	}
}
