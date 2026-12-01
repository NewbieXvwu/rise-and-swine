using System;
using System.Collections.Generic;
using System.IO;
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
			RemoveSkeleton(animation.gameObject);
			CopyChildren(donor.transform, animation, layer, sortingLayer, sortingOrder);
			SpineCompactPlayback playback = animation.GetComponent<SpineCompactPlayback>();
			if (playback == null) playback = animation.gameObject.AddComponent<SpineCompactPlayback>();
			SpineCompactPlayback donorPlayback = donor.GetComponent<SpineCompactPlayback>();
			playback.Configure(donorPlayback.Clip, string.IsNullOrEmpty(clip) ? donorPlayback.ClipName : clip, false);
			if (!string.IsNullOrEmpty(clip)) playback.PlayClip(clip, loop);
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

	private static void CopyChildren(Transform source, Transform parent, int layer, int sortingLayer, int sortingOrder)
	{
		for (int i = 0; i < source.childCount; i++)
		{
			Transform child = source.GetChild(i);
			Transform target = parent.Find(child.name);
			if (target == null)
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
			CopyChildren(child, target, layer, sortingLayer, sortingOrder);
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
		renderer.sortingOrder = sortingOrder;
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
