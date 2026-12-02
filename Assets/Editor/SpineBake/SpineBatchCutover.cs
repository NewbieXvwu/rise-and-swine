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
		public string SkinName;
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
				SkinName = string.IsNullOrEmpty(rig.SkinName) ? "default" : rig.SkinName,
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

	[MenuItem("Tools/Rise and Swine/Spine Bake/Batch 8 IK")]
	public static void BakeAndCutOverBatch8Ik()
	{
		foreach (Rig rig in Batch8Ik)
		{
			SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.Data);
			if (data == null) throw new InvalidOperationException("Missing " + rig.Data);
			if (data.fromAnimation.Length > 0) throw new InvalidOperationException(rig.Name + " has per-pair mixes; the cutover only carries the default mix.");
			var options = new SpineBakeOptions
			{
				OutputFolder = "Assets/SpineBaked/Batch8/" + rig.Name,
				SkinName = string.IsNullOrEmpty(rig.SkinName) ? "default" : rig.SkinName,
				DefaultAnimation = string.Empty,
				PrefabName = rig.Name + "_Baked",
			};
			SpineBakeResult result = SpineCompactBaker.BakeRig(data, options);
			foreach (string prefab in rig.Prefabs) CutPrefab(rig, data, result.PrefabPath, prefab);
			foreach (string scene in rig.Scenes) CutScene(rig, data, result.PrefabPath, scene);
			Debug.Log("Batch 8 IK: " + rig.Name + " baked " + result.RendererCount + " renderers");
		}
		AssetDatabase.SaveAssets();
	}

	[MenuItem("Tools/Rise and Swine/Spine Bake/Batch 7 Constraints")]
	public static void BakeAndCutOverBatch7Constraints()
	{
		foreach (Rig rig in Batch7Constraints)
		{
			SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.Data);
			if (data == null) throw new InvalidOperationException("Missing " + rig.Data);
			if (data.fromAnimation.Length > 0) throw new InvalidOperationException(rig.Name + " has per-pair mixes; the cutover only carries the default mix.");
			var options = new SpineBakeOptions
			{
				OutputFolder = "Assets/SpineBaked/Batch7/" + rig.Name,
				SkinName = string.IsNullOrEmpty(rig.SkinName) ? "default" : rig.SkinName,
				DefaultAnimation = string.Empty,
				PrefabName = rig.Name + "_Baked",
			};
			SpineBakeResult result = SpineCompactBaker.BakeRig(data, options);
			foreach (string prefab in rig.Prefabs) CutPrefab(rig, data, result.PrefabPath, prefab);
			foreach (string scene in rig.Scenes) CutScene(rig, data, result.PrefabPath, scene);
			Debug.Log("Batch 7 constraints: " + rig.Name + " baked " + result.RendererCount + " renderers");
		}
		AssetDatabase.SaveAssets();
	}

	[MenuItem("Tools/Rise and Swine/Spine Bake/Batch 7")]
	public static void BakeAndCutOverBatch7()
	{
		foreach (Rig rig in Batch7)
		{
			SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.Data);
			if (data == null) throw new InvalidOperationException("Missing " + rig.Data);
			if (data.fromAnimation.Length > 0) throw new InvalidOperationException(rig.Name + " has per-pair mixes; the cutover only carries the default mix.");
			var options = new SpineBakeOptions
			{
				OutputFolder = "Assets/SpineBaked/Batch7/" + rig.Name,
				SkinName = string.IsNullOrEmpty(rig.SkinName) ? "default" : rig.SkinName,
				DefaultAnimation = string.Empty,
				PrefabName = rig.Name + "_Baked",
			};
			SpineBakeResult result = SpineCompactBaker.BakeRig(data, options);
			foreach (string prefab in rig.Prefabs) CutPrefab(rig, data, result.PrefabPath, prefab);
			foreach (string scene in rig.Scenes) CutScene(rig, data, result.PrefabPath, scene);
			Debug.Log("Batch 7: " + rig.Name + " baked " + result.RendererCount + " renderers");
		}
		AssetDatabase.SaveAssets();
	}

	[MenuItem("Tools/Rise and Swine/Spine Bake/Batch 6")]
	public static void BakeAndCutOverBatch6()
	{
		foreach (Rig rig in Batch6)
		{
			SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.Data);
			if (data == null) throw new InvalidOperationException("Missing " + rig.Data);
			if (data.fromAnimation.Length > 0) throw new InvalidOperationException(rig.Name + " has per-pair mixes; the cutover only carries the default mix.");
			var options = new SpineBakeOptions
			{
				OutputFolder = "Assets/SpineBaked/Batch6/" + rig.Name,
				SkinName = string.IsNullOrEmpty(rig.SkinName) ? "default" : rig.SkinName,
				DefaultAnimation = string.Empty,
				PrefabName = rig.Name + "_Baked",
			};
			SpineBakeResult result = SpineCompactBaker.BakeRig(data, options);
			foreach (string prefab in rig.Prefabs) CutPrefab(rig, data, result.PrefabPath, prefab);
			foreach (string scene in rig.Scenes) CutScene(rig, data, result.PrefabPath, scene);
			Debug.Log("Batch 6: " + rig.Name + " baked " + result.RendererCount + " renderers");
		}
		AssetDatabase.SaveAssets();
	}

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
				SkinName = string.IsNullOrEmpty(rig.SkinName) ? "default" : rig.SkinName,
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
		new Rig { Name = "Judge_Pig", Data = "Assets/ScriptableObject/Judge_Pig_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameCakeRaceCompleteMenu.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "FindTheStatues", Data = "Assets/ScriptableObject/FindTheStatues_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonStatueSandbox.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "EndScreen_Score", Data = "Assets/ScriptableObject/EndScreen_Score_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameCakeRaceCompleteMenu.prefab" }, Scenes = Array.Empty<string>() },
	};

	private static readonly Rig[] Batch8Ik =
	{
		new Rig { Name = "Craft_Machine", Data = "Assets/ScriptableObject/Craft_Machine_SkeletonData.asset", Prefabs = Array.Empty<string>(), Scenes = new[] { "Assets/Scene/Scenes/UI/Workshop.unity" }, SkinName = "Normal" },
		new Rig { Name = "Crafting_Curtain", Data = "Assets/ScriptableObject/Crafting_Curtain_SkeletonData.asset", Prefabs = Array.Empty<string>(), Scenes = new[] { "Assets/Scene/Scenes/UI/Workshop.unity" } },
	};

	private static readonly Rig[] Batch7Constraints =
	{
		new Rig { Name = "RoadHogs", Data = "Assets/ScriptableObject/RoadHogs_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonRace.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "GroundHogDay", Data = "Assets/ScriptableObject/GroundHogDay_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonJungle.prefab" }, Scenes = Array.Empty<string>() },
	};

	private static readonly Rig[] Batch7 =
	{
		new Rig { Name = "Bomb", Data = "Assets/ScriptableObject/Bomb_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameFlightMenu.prefab" }, Scenes = Array.Empty<string>() },
	};

	private static readonly Rig[] Batch6 =
	{
		new Rig { Name = "Cake", Data = "Assets/ScriptableObject/Cake_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameFlightMenu.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "FlightInTheNight", Data = "Assets/ScriptableObject/FlightInTheNight_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonNight.prefab" }, Scenes = Array.Empty<string>() },
		new Rig { Name = "Hidden_Loot", Data = "Assets/ScriptableObject/Hidden_Loot_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGamePauseMenu.prefab", "Assets/Prefab/EpisodeLootCrate.prefab" }, Scenes = Array.Empty<string>() },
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
				SkinName = string.IsNullOrEmpty(rig.SkinName) ? "default" : rig.SkinName,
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
				SkinName = string.IsNullOrEmpty(rig.SkinName) ? "default" : rig.SkinName,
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
				SkinName = string.IsNullOrEmpty(rig.SkinName) ? "default" : rig.SkinName,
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

	private sealed class CutTarget
	{
		public Transform Target;
		public SourceConfig Config;
		public Dictionary<string, Transform> Bones;
		public List<OverrideInfo> Overrides;
		public List<FieldReference> Fields;
	}

	private sealed class OverrideInfo
	{
		public string BoneName;
		public Transform Driver;
		public bool Position;
		public bool Rotation;
		public bool Scale;
		public float Alpha;
		public Transform ParentReference;
		public bool FlipX;
	}

	private sealed class FieldReference
	{
		public MonoBehaviour Behaviour;
		public string Path;
		public GameObject Owner;
	}

	/// <summary>
	/// Cuts every source skeleton of <paramref name="data"/> in place. A prefab
	/// may hold several rigs (the cake-race end screen has the banner, the judge
	/// and the score): each target is the GameObject that owns its SkeletonAnimation,
	/// and a rerun finds the player that carries this rig's clip. A player of
	/// another rig is never a target, so converting one rig leaves the others alone.
	/// </summary>
	private static int CutHierarchy(Transform root, SkeletonDataAsset data, GameObject donor)
	{
		SpineCompactPlayback donorPlayback = donor.GetComponent<SpineCompactPlayback>();
		if (donorPlayback == null || donorPlayback.Clip == null)
		{
			throw new InvalidOperationException(donor.name + " is not a baked player with a clip.");
		}
		var existing = new Dictionary<SpineCompactPlayback, TextAsset>();
		foreach (SpineCompactPlayback playback in root.GetComponentsInChildren<SpineCompactPlayback>(true))
		{
			existing[playback] = playback.Clip;
		}
		var cuts = new List<CutTarget>();
		foreach (SkeletonAnimation animation in root.GetComponentsInChildren<SkeletonAnimation>(true))
		{
			if (animation.skeletonDataAsset != data) continue;
			cuts.Add(new CutTarget
			{
				Target = animation.transform,
				Config = ReadSource(animation),
				Bones = SourceBones(animation),
				Overrides = SourceOverrides(animation),
				Fields = SourceFields(root, animation.transform),
			});
		}
		foreach (SpineCompactPlayback playback in root.GetComponentsInChildren<SpineCompactPlayback>(true))
		{
			if (playback.Clip != donorPlayback.Clip) continue;
			if (cuts.Exists(cut => cut.Target == playback.transform)) continue;
			cuts.Add(new CutTarget
			{
				Target = playback.transform,
				Config = ReadBaked(playback),
				Bones = BakedBones(playback.transform, donor.transform),
				Overrides = new List<OverrideInfo>(),
				Fields = SourceFields(root, playback.transform),
			});
		}
		foreach (CutTarget cut in cuts)
		{
			// An Override-only follower can name a bone that has no Follow
			// follower (TankFill_Bottom in the workshop); the donor still has
			// that bone, so include it before the hierarchy is copied.
			foreach (OverrideInfo over in cut.Overrides)
			{
				if (!cut.Bones.ContainsKey(over.BoneName))
				{
					Transform sourceBone = FindChild(donor.transform, over.BoneName);
					if (sourceBone != null) cut.Bones[over.BoneName] = sourceBone;
				}
			}
			RemoveSkeleton(cut.Target.gameObject);
			CopyBoneChildren(donor.transform, cut.Target, cut.Bones, cut.Target.gameObject.layer);
			CopyOverrides(cut);
			SpineCompactPlayback playback = cut.Target.GetComponent<SpineCompactPlayback>();
			if (playback == null) playback = cut.Target.gameObject.AddComponent<SpineCompactPlayback>();
			playback.Configure(donorPlayback.Clip, cut.Config.AnimationName, cut.Config.Loop);
			playback.TimeScale = cut.Config.TimeScale;
			playback.SetTimeSource(cut.Config.Realtime ? SpineCompactPlayback.TimeSource.RealTime : SpineCompactPlayback.TimeSource.Scaled);
			playback.SetDefaultMix(data.defaultMix);
			// The Edit-mode preview mesh is never saved; the asset keeps none.
			cut.Target.GetComponent<MeshFilter>().sharedMesh = null;
			AssignPlaybackFields(cut.Target.root, playback, cut.Fields);
		}
		foreach (var pair in existing)
		{
			if (pair.Key == null) continue;
			if (cuts.Exists(cut => cut.Target == pair.Key.transform)) continue;
			if (pair.Key.Clip != pair.Value)
			{
				throw new InvalidOperationException(pair.Key.name + " changed its clip while converting " + data.name + ".");
			}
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
			if (bone.mode != SkeletonUtilityBone.Mode.Follow) continue;
			if (!bone.position || !bone.rotation || !bone.scale)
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

	/// <summary>The Override followers read a driver Transform; the baked bone carries that data.</summary>
	private static List<OverrideInfo> SourceOverrides(SkeletonAnimation animation)
	{
		var overrides = new List<OverrideInfo>();
		foreach (SkeletonUtilityBone bone in animation.GetComponentsInChildren<SkeletonUtilityBone>(true))
		{
			if (bone.mode != SkeletonUtilityBone.Mode.Override) continue;
			if (string.IsNullOrEmpty(bone.boneName))
			{
				throw new InvalidOperationException(bone.name + " is an Override follower without a bone name.");
			}
			overrides.Add(new OverrideInfo
			{
				BoneName = bone.boneName,
				Driver = bone.transform,
				Position = bone.position,
				Rotation = bone.rotation,
				Scale = bone.scale,
				Alpha = bone.overrideAlpha,
				ParentReference = bone.parentReference,
				FlipX = bone.flipX,
			});
		}
		return overrides;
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

	private static void CopyOverrides(CutTarget cut)
	{
		foreach (OverrideInfo source in cut.Overrides)
		{
			if (!cut.Bones.TryGetValue(source.BoneName, out Transform bone))
			{
				throw new InvalidOperationException("Override " + source.BoneName + ": no source follower became a baked bone.");
			}
			if (source.Driver == null)
			{
				throw new InvalidOperationException("Override " + source.BoneName + ": the driver Transform is missing.");
			}
			SpineCompactBoneOverride over = bone.GetComponent<SpineCompactBoneOverride>();
			if (over == null) over = bone.gameObject.AddComponent<SpineCompactBoneOverride>();
			over.Source = source.Driver;
			over.Position = source.Position;
			over.Rotation = source.Rotation;
			over.Scale = source.Scale;
			over.Alpha = source.Alpha;
			over.FlipX = source.FlipX;
			over.ParentReference = source.ParentReference;
		}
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

	private static Transform FindChild(Transform root, string name)
	{
		if (root.name == name) return root;
		for (int i = 0; i < root.childCount; i++)
		{
			Transform found = FindChild(root.GetChild(i), name);
			if (found != null) return found;
		}
		return null;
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

	/// <summary>
	/// Every serialized object reference on the prefab that points at a skeleton
	/// component on this target's GameObject. The data is captured before the
	/// source components are removed; the field types may already be the compact
	/// ones, so a reference that no longer binds is recovered by its raw ID.
	/// </summary>
	private static List<FieldReference> SourceFields(Transform root, Transform target)
	{
		var fields = new List<FieldReference>();
		foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (behaviour == null) continue;
			var serialized = new SerializedObject(behaviour);
			SerializedProperty property = serialized.GetIterator();
			bool enterChildren = true;
			while (property.NextVisible(enterChildren))
			{
				enterChildren = false;
				if (property.propertyType != SerializedPropertyType.ObjectReference || property.propertyPath == "m_Script") continue;
				UnityEngine.Object value = property.objectReferenceValue;
				EntityId entityId = property.objectReferenceEntityIdValue;
				if (value == null && entityId.IsValid())
				{
					value = EditorUtility.EntityIdToObject(entityId);
				}
				if (!(value is Component component) || component.gameObject != target.gameObject) continue;
				if (!(component is SkeletonRenderer) && !(component is SkeletonUtility)) continue;
				fields.Add(new FieldReference { Behaviour = behaviour, Path = property.propertyPath, Owner = component.gameObject });
			}
		}
		return fields;
	}

	/// <summary>
	/// Points the consumer fields that held this target's source skeleton at its
	/// player and leaves every other field (another rig's player, a MeshRenderer,
	/// the score slider Transform) exactly as it was. CakeRaceComplete holds one
	/// field per rig, so its field is also matched by the player's clip when the
	/// serialized reference no longer binds.
	/// </summary>
	private static void AssignPlaybackFields(Transform root, SpineCompactPlayback playback, List<FieldReference> fields)
	{
		foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (behaviour == null) continue;
			var wanted = new HashSet<string>(StringComparer.Ordinal);
			foreach (FieldReference field in fields)
			{
				if (field.Behaviour == behaviour && field.Owner == playback.gameObject) wanted.Add(field.Path);
			}
			if (wanted.Count == 0) continue;
			var serialized = new SerializedObject(behaviour);
			SerializedProperty property = serialized.GetIterator();
			bool enterChildren = true;
			bool changed = false;
			while (property.NextVisible(enterChildren))
			{
				enterChildren = false;
				if (!wanted.Contains(property.propertyPath)) continue;
				property.objectReferenceValue = playback;
				changed = true;
			}
			if (changed) serialized.ApplyModifiedPropertiesWithoutUndo();
		}
		AssignCakeRaceCompleteFields(root, playback, fields);
		AssignSingleSkeletonFields(root, playback);
	}

	/// <summary>
	/// The older single-skeleton consumers keep their field name per type. When
	/// no source skeleton is left in the prefab this field can only mean this
	/// player; with another rig still in the prefab the reference is ambiguous
	/// and stays as it is.
	/// </summary>
	private static void AssignSingleSkeletonFields(Transform root, SpineCompactPlayback playback)
	{
		if (root.GetComponentsInChildren<SkeletonAnimation>(true).Length > 0) return;
		foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (behaviour is AnimatedButton) AssignIfEmpty(behaviour, new SerializedObject(behaviour).FindProperty("skeletonAnimation"), playback);
			else if (behaviour is LootWheelRewardingRoutine) AssignIfEmpty(behaviour, new SerializedObject(behaviour).FindProperty("rewardAnimation"), playback);
			else if (behaviour is LootCrateOpenDialog) AssignIfEmpty(behaviour, new SerializedObject(behaviour).FindProperty("closeBtnAnimation"), playback);
			else if (behaviour is LootCrateSlot) AssignIfEmpty(behaviour, new SerializedObject(behaviour).FindProperty("skeletonAnimation"), playback);
			else if (behaviour is DoubleRewardButton) AssignIfEmpty(behaviour, new SerializedObject(behaviour).FindProperty("sklAnimation"), playback);
			else if (behaviour is LevelComplete) AssignIfEmpty(behaviour, new SerializedObject(behaviour).FindProperty("doubleRewardAnimation"), playback);
			else if (behaviour is CakeRaceHUD)
			{
				AssignIfEmpty(behaviour, new SerializedObject(behaviour).FindProperty("cakeBarAnimation"), playback);
				AssignIfEmpty(behaviour, new SerializedObject(behaviour).FindProperty("timeBombAnimation"), playback);
			}
			else if (behaviour is KingsFavoriteBubble) AssignIfEmpty(behaviour, new SerializedObject(behaviour).FindProperty("anim"), playback);
			else if (behaviour is DailyChallengeButton) AssignIfEmpty(behaviour, new SerializedObject(behaviour).FindProperty("anim"), playback);
		}
	}

	private static void AssignIfEmpty(MonoBehaviour behaviour, SerializedProperty property, SpineCompactPlayback playback)
	{
		if (property == null)
		{
			throw new InvalidOperationException(behaviour.GetType().Name + " has no expected animation field.");
		}
		if (property.objectReferenceValue != null) return;
		property.objectReferenceValue = playback;
		property.serializedObject.ApplyModifiedPropertiesWithoutUndo();
	}

	/// <summary>CakeRaceComplete names one animation per rig; match the field to the player's clip.</summary>
	private static void AssignCakeRaceCompleteFields(Transform root, SpineCompactPlayback playback, List<FieldReference> fields)
	{
		string clip = playback.Clip != null ? playback.Clip.name : string.Empty;
		foreach (CakeRaceComplete complete in root.GetComponentsInChildren<CakeRaceComplete>(true))
		{
			var serialized = new SerializedObject(complete);
			SerializedProperty property;
			if (clip.StartsWith("Judge_Pig_", StringComparison.Ordinal)) property = serialized.FindProperty("judgeAnimation");
			else if (clip.StartsWith("EndScreen_Score_", StringComparison.Ordinal)) property = serialized.FindProperty("scoreAnimation");
			else if (clip.StartsWith("EndScreen_Banner_", StringComparison.Ordinal)) property = serialized.FindProperty("bannerAnimation");
			else return;
			if (property == null)
			{
				throw new InvalidOperationException("CakeRaceComplete." + clip + " animation field is not serialized.");
			}
			bool claimed = fields.Exists(field => field.Behaviour == complete && field.Path == property.propertyPath && field.Owner == playback.gameObject);
			if (!claimed && property.objectReferenceValue == null)
			{
				property.objectReferenceValue = playback;
				serialized.ApplyModifiedPropertiesWithoutUndo();
			}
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
