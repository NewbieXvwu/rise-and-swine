using System;
using System.Collections.Generic;
using Spine;
using Spine.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// In-place cutover of the two pilot rigs. The source hierarchy, renderers that
// are not part of the skeleton, colliders, Rigidbody settings and serialized
// references stay on their original objects. Only the skeleton components are
// replaced and the generated attachment renderers are added underneath the
// existing bones.
public static class SpinePilotCutover
{
	private const string TilePrefab = "Assets/Prefab/EpisodeButtonMM.prefab";
	private const string TileBakedPrefab = "Assets/SpineBaked/ElPorkado/EpisodeButtonMM_Baked.prefab";
	private const string TileClip = "Assets/SpineBaked/ElPorkado/Clips/ElPorkado_Idle_Compact.bytes";
	private const string WheelScene = "Assets/Scene/Scenes/UI/MainMenu.unity";
	private const string WheelBakedPrefab = "Assets/SpineBaked/Wheel_Parent/LootWheel_Baked.prefab";
	private const string WheelClip = "Assets/SpineBaked/Wheel_Parent/Clips/Wheel_Parent_Compact.bytes";

	[MenuItem("Rise and Swine/Spine/Cut Over Pilot Rigs")]
	public static void CutOver()
	{
		CutOverTile();
		CutOverWheel();
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
	}

	private static void CutOverTile()
	{
		GameObject root = PrefabUtility.LoadPrefabContents(TilePrefab);
		GameObject donor = PrefabUtility.LoadPrefabContents(TileBakedPrefab);
		try
		{
			Transform animation = root.transform.Find("EpisodeAnimation");
			Transform donorRoot = donor.transform.Find("ElPorkado_Baked");
			if (animation == null || donorRoot == null)
			{
				throw new InvalidOperationException("Tile cutover paths are missing.");
			}
			Renderer oldRenderer = animation.GetComponent<Renderer>();
			int layer = animation.gameObject.layer;
			int sortingLayer = oldRenderer != null ? oldRenderer.sortingLayerID : 0;
			int sortingOrder = oldRenderer != null ? oldRenderer.sortingOrder : 0;
			RemoveSkeletonComponents(animation.gameObject);
			CopyChildren(donorRoot, animation, layer, sortingLayer, sortingOrder, null);
			SpineCompactPlayback playback = animation.GetComponent<SpineCompactPlayback>();
			if (playback == null)
			{
				playback = animation.gameObject.AddComponent<SpineCompactPlayback>();
			}
			playback.Configure(AssetDatabase.LoadAssetAtPath<TextAsset>(TileClip), "ElPorkado_Idle", true);
			PrefabUtility.SaveAsPrefabAsset(root, TilePrefab);
			Debug.Log("Spine pilot cutover: tile prefab updated.");
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(donor);
			PrefabUtility.UnloadPrefabContents(root);
		}
	}

	private static void CutOverWheel()
	{
		Scene scene = EditorSceneManager.OpenScene(WheelScene, OpenSceneMode.Single);
		GameObject root = null;
		foreach (GameObject candidate in scene.GetRootGameObjects())
		{
			if (candidate.name == "LootWheel")
			{
				root = candidate;
				break;
			}
		}
		if (root == null)
		{
			throw new InvalidOperationException("MainMenu has no LootWheel root.");
		}
		GameObject donor = PrefabUtility.LoadPrefabContents(WheelBakedPrefab);
		try
		{
			Renderer oldRenderer = root.GetComponent<Renderer>();
			int layer = root.layer;
			int sortingLayer = oldRenderer != null ? oldRenderer.sortingLayerID : 0;
			int sortingOrder = oldRenderer != null ? oldRenderer.sortingOrder : 0;
			Transform wheelUtility = root.transform.Find("SkeletonUtility-Root");
			RemoveSkeletonComponents(root, wheelUtility);
			CopyMissingHierarchy(donor.transform, root.transform, layer, sortingLayer, sortingOrder);
			SpineCompactPlayback playback = root.GetComponent<SpineCompactPlayback>();
			if (playback == null)
			{
				playback = root.AddComponent<SpineCompactPlayback>();
			}
			playback.Configure(AssetDatabase.LoadAssetAtPath<TextAsset>(WheelClip), "PopUp", false);
			RestoreSettingsButtonPositions(scene);
			EditorSceneManager.MarkSceneDirty(scene);
			EditorSceneManager.SaveScene(scene);
			Debug.Log("Spine pilot cutover: MainMenu wheel updated.");
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(donor);
		}
	}

	private static void RestoreSettingsButtonPositions(Scene scene)
	{
		foreach (GameObject root in scene.GetRootGameObjects())
		{
			foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
			{
				switch (transform.name)
				{
					case "FacebookButton":
						transform.localPosition = new Vector3(-4.5f, -1.5f, 0f);
						break;
					case "FilmButton":
						transform.localPosition = new Vector3(1.5f, -1.5f, 0f);
						break;
					case "TwitterButton":
						transform.localPosition = new Vector3(-1.5f, -1.5f, 0f);
						break;
				}
			}
		}
	}

	private static void RemoveSkeletonComponents(GameObject owner, Transform scope = null)
	{
		SkeletonUtility utility = owner.GetComponent<SkeletonUtility>();
		if (utility != null)
		{
			UnityEngine.Object.DestroyImmediate(utility);
		}
		SkeletonAnimation animation = owner.GetComponent<SkeletonAnimation>();
		if (animation != null)
		{
			UnityEngine.Object.DestroyImmediate(animation);
		}
		SkeletonRenderer rendererComponent = owner.GetComponent<SkeletonRenderer>();
		if (rendererComponent != null)
		{
			UnityEngine.Object.DestroyImmediate(rendererComponent);
		}
		var protectedRoots = new List<Transform>();
		foreach (SkeletonAnimation nested in owner.GetComponentsInChildren<SkeletonAnimation>(true))
		{
			if (nested != null && nested.gameObject != owner)
			{
				protectedRoots.Add(nested.transform);
			}
		}
		Transform searchRoot = scope != null ? scope : owner.transform;
		foreach (SkeletonUtilityBone follower in searchRoot.GetComponentsInChildren<SkeletonUtilityBone>(true))
		{
			bool isProtected = false;
			foreach (Transform protectedRoot in protectedRoots)
			{
				if (follower.transform == protectedRoot || follower.transform.IsChildOf(protectedRoot))
				{
					isProtected = true;
					break;
				}
			}
			if (!isProtected)
			{
				UnityEngine.Object.DestroyImmediate(follower);
			}
		}
		MeshFilter filter = owner.GetComponent<MeshFilter>();
		if (filter != null)
		{
			UnityEngine.Object.DestroyImmediate(filter);
		}
		MeshRenderer renderer = owner.GetComponent<MeshRenderer>();
		if (renderer != null)
		{
			UnityEngine.Object.DestroyImmediate(renderer);
		}
	}

	private static void CopyChildren(Transform source, Transform parent, int layer, int sortingLayer, int sortingOrder, Transform existingParent)
	{
		for (int i = 0; i < source.childCount; i++)
		{
			Transform child = source.GetChild(i);
			Transform target = existingParent != null ? existingParent.Find(child.name) : parent.Find(child.name);
			if (target == null)
			{
				var go = new GameObject(child.name);
				target = go.transform;
				target.SetParent(parent, false);
			}
			CopyTransform(child, target);
			target.gameObject.layer = layer;
			CopyRendererComponents(child.gameObject, target.gameObject, sortingLayer, sortingOrder);
			CopyChildren(child, target, layer, sortingLayer, sortingOrder, target);
		}
	}

	private static void CopyMissingHierarchy(Transform sourceRoot, Transform targetRoot, int layer, int sortingLayer, int sortingOrder)
	{
		var sourceByPath = new Dictionary<string, Transform>(StringComparer.Ordinal);
		var ordered = new List<Transform>();
		foreach (Transform transform in sourceRoot.GetComponentsInChildren<Transform>(true))
		{
			if (transform == sourceRoot)
			{
				continue;
			}
			string path = Path(transform, sourceRoot);
			sourceByPath[path] = transform;
			ordered.Add(transform);
		}
		ordered.Sort((a, b) => Path(a, sourceRoot).Length.CompareTo(Path(b, sourceRoot).Length));
		foreach (Transform source in ordered)
		{
			string path = Path(source, sourceRoot);
			Transform target = targetRoot.Find(path);
			bool created = target == null;
			if (created)
			{
				int slash = path.LastIndexOf('/');
				string parentPath = slash >= 0 ? path.Substring(0, slash) : string.Empty;
				Transform parent = string.IsNullOrEmpty(parentPath) ? targetRoot : targetRoot.Find(parentPath);
				if (parent == null)
				{
					continue;
				}
				var go = new GameObject(source.name);
				target = go.transform;
				target.SetParent(parent, false);
				CopyTransform(source, target);
				CopyRendererComponents(source.gameObject, target.gameObject, sortingLayer, sortingOrder);
			}
			if (created)
			{
				target.gameObject.layer = layer;
				foreach (Renderer renderer in target.GetComponents<Renderer>())
				{
					renderer.sortingLayerID = sortingLayer;
					renderer.sortingOrder = sortingOrder;
					renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
					renderer.receiveShadows = false;
				}
			}
			else if (source.GetComponent<SpineBakedRenderer>() != null || target.GetComponent<SpineBakedRenderer>() != null)
			{
				CopyRendererComponents(source.gameObject, target.gameObject, sortingLayer, sortingOrder);
			}
		}
	}

	private static string Path(Transform transform, Transform root)
	{
		string path = transform.name;
		for (Transform parent = transform.parent; parent != null && parent != root; parent = parent.parent)
		{
			path = parent.name + "/" + path;
		}
		return path;
	}

	private static void CopyTransform(Transform source, Transform target)
	{
		target.localPosition = source.localPosition;
		target.localRotation = source.localRotation;
		target.localScale = source.localScale;
	}

	private static void CopyRendererComponents(GameObject source, GameObject target, int sortingLayer, int sortingOrder)
	{
		MeshFilter sourceFilter = source.GetComponent<MeshFilter>();
		if (sourceFilter != null)
		{
			MeshFilter filter = target.GetComponent<MeshFilter>();
			if (filter == null)
			{
				filter = target.AddComponent<MeshFilter>();
			}
			filter.sharedMesh = sourceFilter.sharedMesh;
		}
		MeshRenderer sourceRenderer = source.GetComponent<MeshRenderer>();
		if (sourceRenderer == null)
		{
			return;
		}
		MeshRenderer renderer = target.GetComponent<MeshRenderer>();
		if (renderer == null)
		{
			renderer = target.AddComponent<MeshRenderer>();
		}
		renderer.sharedMaterials = sourceRenderer.sharedMaterials;
		renderer.sortingLayerID = sortingLayer;
		renderer.sortingOrder = sortingOrder;
		renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		renderer.receiveShadows = false;
		SpineBakedRenderer sourceBaked = source.GetComponent<SpineBakedRenderer>();
		if (sourceBaked != null)
		{
			SpineBakedRenderer baked = target.GetComponent<SpineBakedRenderer>();
			if (baked == null)
			{
				baked = target.AddComponent<SpineBakedRenderer>();
			}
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
