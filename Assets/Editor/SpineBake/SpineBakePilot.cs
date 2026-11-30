using System;
using System.Collections.Generic;
using System.IO;
using Spine.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the two pilot assets and the E6 comparison scene. The original
/// prefab and the MainMenu wheel stay untouched; every output lives under
/// Assets/SpineBaked and can be regenerated with this menu item.
/// </summary>
public static class SpineBakePilot
{
	private const string Root = "Assets/SpineBaked";

	private const string ElPorkadoFolder = Root + "/ElPorkado";

	private const string WheelFolder = Root + "/Wheel_Parent";

	private const string PilotFolder = Root + "/Pilot";

	[MenuItem("Tools/Rise and Swine/Spine Bake/Bake Pilot Assets")]
	public static void BakeAll()
	{
		if (AssetDatabase.IsValidFolder(Root))
		{
			AssetDatabase.DeleteAsset(Root);
		}
		AssetDatabase.Refresh();
		EnsureFolder(ElPorkadoFolder);
		EnsureFolder(WheelFolder);
		EnsureFolder(PilotFolder);
		BakeElPorkado();
		BuildOriginalWheel();
		BuildWheel();
		BuildBakedTile();
		BuildScene();
		AssetDatabase.SaveAssets();
		Debug.Log("Spine bake pilot assets written under " + Root + ".");
	}

	[MenuItem("Tools/Rise and Swine/Spine Bake/Build Pilot Scene")]
	public static void BuildSceneOnly()
	{
		BuildScene();
		AssetDatabase.SaveAssets();
	}

	private static void BakeElPorkado()
	{
		SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/ElPorkado_SkeletonData.asset");
		var options = new SpineBakeOptions
		{
			OutputFolder = ElPorkadoFolder,
			SampleRate = 60f,
			SkinName = "default",
			Loop = true,
			DefaultAnimation = "ElPorkado_Idle",
			PrefabName = "ElPorkado_Baked",
			AutoPlay = true,
			SortingLayerId = 0,
			SortingOrder = 0,
				AddSortingGroup = false,
		};
		SpineBakeResult result = SpineBaker.BakeVisual(data, options);
		Debug.Log("ElPorkado bake: " + result);
	}

	private static void BuildOriginalWheel()
	{
		Scene scene = EditorSceneManager.OpenScene("Assets/Scene/Scenes/UI/MainMenu.unity", OpenSceneMode.Additive);
		try
		{
			GameObject source = FindWheelSource(scene);
			if (source == null)
			{
				throw new InvalidOperationException("The loot wheel popup was not found in MainMenu.");
			}
			GameObject copy = Object.Instantiate(source);
			copy.name = "LootWheel_Original";
			WriteManifest(copy);
			PrefabUtility.SaveAsPrefabAsset(copy, WheelFolder + "/LootWheel_Original.prefab");
			Object.DestroyImmediate(copy);
		}
		finally
		{
			EditorSceneManager.CloseScene(scene, true);
		}
	}

	private static void BuildWheel()
	{
		Scene scene = EditorSceneManager.OpenScene("Assets/Scene/Scenes/UI/MainMenu.unity", OpenSceneMode.Additive);
		try
		{
			GameObject source = FindWheelSource(scene);
			if (source == null)
			{
				throw new InvalidOperationException("The loot wheel popup was not found in MainMenu.");
			}
			GameObject copy = Object.Instantiate(source);
			copy.name = "LootWheel_Baked";
			copy.transform.SetParent(null);
			foreach (MonoBehaviour behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
			{
				if (behaviour is LootWheelPopup || behaviour is LootWheel)
				{
					Object.DestroyImmediate(behaviour);
				}
			}
			SkeletonAnimation rootAnimation = copy.GetComponent<SkeletonAnimation>();
			if (rootAnimation != null)
			{
				Object.DestroyImmediate(rootAnimation);
			}
			SkeletonUtility utility = copy.GetComponent<SkeletonUtility>();
			if (utility != null)
			{
				Object.DestroyImmediate(utility);
			}
			foreach (SkeletonUtilityBone bone in copy.GetComponentsInChildren<SkeletonUtilityBone>(true))
			{
				Object.DestroyImmediate(bone);
			}
			MeshFilter filter = copy.GetComponent<MeshFilter>();
			if (filter != null)
			{
				Object.DestroyImmediate(filter);
			}
			MeshRenderer renderer = copy.GetComponent<MeshRenderer>();
			if (renderer != null)
			{
				Object.DestroyImmediate(renderer);
			}
			Transform rootBone = copy.transform.Find("SkeletonUtility-Root/root");
			Transform shakeBone = rootBone != null ? rootBone.Find("BN_Shake") : null;
			if (rootBone == null || shakeBone == null)
			{
				throw new InvalidOperationException("The wheel bone followers were not found.");
			}
			var boneMap = new Dictionary<string, Transform>
			{
				{ "root", rootBone },
				{ "BN_Shake", shakeBone },
			};
			SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/Wheel_Parent_SkeletonData.asset");
			var options = new SpineBakeOptions
			{
				OutputFolder = WheelFolder,
				SampleRate = 60f,
				SkinName = "default",
				Loop = false,
				DefaultAnimation = null,
				PrefabName = "LootWheel_Baked",
				AutoPlay = false,
				SortingLayerId = 0,
				SortingOrder = 0,
			};
			SpineBakeResult result = SpineBaker.BakeOnto(copy, data, options, boneMap);
			Debug.Log("Wheel bake: " + result);
			Object.DestroyImmediate(copy);
		}
		finally
		{
			EditorSceneManager.CloseScene(scene, true);
		}
	}

	private static GameObject FindWheelSource(Scene scene)
	{
		SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/Wheel_Parent_SkeletonData.asset");
		foreach (GameObject root in scene.GetRootGameObjects())
		{
			foreach (LootWheelPopup popup in root.GetComponentsInChildren<LootWheelPopup>(true))
			{
				SkeletonAnimation animation = popup.GetComponent<SkeletonAnimation>();
				if (animation != null && animation.skeletonDataAsset == data)
				{
					return popup.gameObject;
				}
			}
		}
		return null;
	}

	private static void BuildBakedTile()
	{
		GameObject tile = PrefabUtility.LoadPrefabContents("Assets/Prefab/EpisodeButtonMM.prefab");
		try
		{
			Transform animation = tile.transform.Find("EpisodeAnimation");
			if (animation == null)
			{
				throw new InvalidOperationException("EpisodeAnimation was not found in EpisodeButtonMM.");
			}
			Transform parent = animation.parent;
			Vector3 position = animation.localPosition;
			Quaternion rotation = animation.localRotation;
			Vector3 scale = animation.localScale;
			Object.DestroyImmediate(animation.gameObject);
			GameObject baked = AssetDatabase.LoadAssetAtPath<GameObject>(ElPorkadoFolder + "/ElPorkado_Baked.prefab");
			GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(baked, parent);
			instance.transform.localPosition = position;
			instance.transform.localRotation = rotation;
			instance.transform.localScale = scale;
			UnityEngine.Rendering.SortingGroup group = instance.GetComponent<UnityEngine.Rendering.SortingGroup>();
			if (group != null)
			{
				group.sortingOrder = 1;
			}
			foreach (MonoBehaviour behaviour in tile.GetComponents<MonoBehaviour>())
			{
				if (behaviour is EpisodeButton || behaviour is AnimatedButton)
				{
					Object.DestroyImmediate(behaviour);
				}
			}
			PrefabUtility.SaveAsPrefabAsset(tile, ElPorkadoFolder + "/EpisodeButtonMM_Baked.prefab");
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(tile);
		}
	}

	private static void BuildScene()
	{
		EnsureFolder(PilotFolder);
		Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
		var original = new GameObject("Original");
		var baked = new GameObject("Baked");
		GameObject tileOriginal = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/EpisodeButtonMM.prefab"), original.transform);
		tileOriginal.name = "Tile";
		GameObject tileBaked = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ElPorkadoFolder + "/EpisodeButtonMM_Baked.prefab"), baked.transform);
		tileBaked.name = "Tile";
		GameObject wheelOriginal = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(WheelFolder + "/LootWheel_Original.prefab"), original.transform);
		wheelOriginal.name = "Wheel";
		wheelOriginal.transform.localPosition = new Vector3(0f, -12f, 0f);
		GameObject wheelBaked = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(WheelFolder + "/LootWheel_Baked.prefab"), baked.transform);
		wheelBaked.name = "Wheel";
		wheelBaked.transform.localPosition = new Vector3(0f, -12f, 0f);
		var cameraObject = new GameObject("PilotCamera");
		Camera camera = cameraObject.AddComponent<Camera>();
		cameraObject.AddComponent<UniversalAdditionalCameraData>();
		camera.orthographic = true;
		camera.orthographicSize = 6f;
		camera.clearFlags = CameraClearFlags.SolidColor;
		camera.backgroundColor = new Color(0.08f, 0.09f, 0.11f, 1f);
		cameraObject.transform.position = new Vector3(0f, 0f, -10f);
		EditorSceneManager.SaveScene(scene, PilotFolder + "/SpineBakePilot.unity");
		EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
	}

	private static void WriteManifest(GameObject root)
	{
		var manifest = new SpineBakeWheelManifest { rootPath = root.name };
		Rigidbody rigidbody = root.GetComponentInChildren<Rigidbody>(true);
		if (rigidbody != null)
		{
			manifest.rigidbody = new SpineBakeRigidbodyRecord
			{
				path = AnimationUtility.CalculateTransformPath(rigidbody.transform, root.transform),
				m_IsKinematic = rigidbody.isKinematic,
				m_Interpolation = (int)rigidbody.interpolation,
				m_Mass = rigidbody.mass,
				m_Drag = rigidbody.linearDamping,
				m_AngularDrag = rigidbody.angularDamping,
				m_UseGravity = rigidbody.useGravity,
				m_Constraints = (int)rigidbody.constraints,
				m_CollisionDetectionMode = (int)rigidbody.collisionDetectionMode,
			};
		}
		Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
		manifest.colliders = new SpineBakeColliderRecord[colliders.Length];
		for (int i = 0; i < colliders.Length; i++)
		{
			Collider collider = colliders[i];
			BoxCollider box = collider as BoxCollider;
			manifest.colliders[i] = new SpineBakeColliderRecord
			{
				path = AnimationUtility.CalculateTransformPath(collider.transform, root.transform),
				type = collider.GetType().Name,
				center = box != null ? box.center : Vector3.zero,
				size = box != null ? box.size : Vector3.zero,
				isTrigger = collider.isTrigger,
				enabled = collider.enabled,
			};
		}
		Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
		manifest.transforms = new SpineBakeTransformRecord[transforms.Length];
		for (int i = 0; i < transforms.Length; i++)
		{
			Transform transform = transforms[i];
			manifest.transforms[i] = new SpineBakeTransformRecord
			{
				path = AnimationUtility.CalculateTransformPath(transform, root.transform),
				localPosition = transform.localPosition,
				localRotation = transform.localRotation,
				localScale = transform.localScale,
			};
		}
		File.WriteAllText(WheelFolder + "/Wheel_Parent_BakeManifest.json", JsonUtility.ToJson(manifest, true));
		AssetDatabase.ImportAsset(WheelFolder + "/Wheel_Parent_BakeManifest.json");
	}

	private static void EnsureFolder(string path)
	{
		if (AssetDatabase.IsValidFolder(path))
		{
			return;
		}
		string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
		string name = Path.GetFileName(path);
		if (!string.IsNullOrEmpty(parent))
		{
			EnsureFolder(parent);
		}
		AssetDatabase.CreateFolder(parent, name);
	}
}

[Serializable]
public sealed class SpineBakeWheelManifest
{
	public string rootPath;

	public SpineBakeRigidbodyRecord rigidbody;

	public SpineBakeColliderRecord[] colliders;

	public SpineBakeTransformRecord[] transforms;
}

[Serializable]
public sealed class SpineBakeRigidbodyRecord
{
	public string path;

	public bool m_IsKinematic;

	public int m_Interpolation;

	public float m_Mass;

	public float m_Drag;

	public float m_AngularDrag;

	public bool m_UseGravity;

	public int m_Constraints;

	public int m_CollisionDetectionMode;
}

[Serializable]
public sealed class SpineBakeColliderRecord
{
	public string path;

	public string type;

	public Vector3 center;

	public Vector3 size;

	public bool isTrigger;

	public bool enabled;
}

[Serializable]
public sealed class SpineBakeTransformRecord
{
	public string path;

	public Vector3 localPosition;

	public Quaternion localRotation;

	public Vector3 localScale;
}
