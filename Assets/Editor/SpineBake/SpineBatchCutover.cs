using System;
using System.Collections.Generic;
using Spine.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Bakes the converted rigs and cuts every SkeletonAnimation that uses them over
// to SpineCompactPlayback in place. The source configuration is copied as it
// was: the initial animation and its loop flag (an empty one stays empty), the
// initial skin, the component time scale, the real-time clock of a
// RealtimeSkeletonAnimation and the data asset's default mix. The source
// MeshFilter and MeshRenderer stay on the skeleton with their sorting, enabled
// state and file IDs: the player draws the whole skeleton into that renderer,
// as SkeletonRenderer did. Nothing is sampled here: the bones keep the setup
// pose and Awake applies the initial animation, as SkeletonAnimation.Initialize
// did. A rerun after a rebake finds the players it made by their clip and
// refreshes them by path, removing renderers the new bake no longer has.
//
// Every serialized reference in the prefab or scene (all of a scene's roots)
// to a replaced SkeletonAnimation or SkeletonRenderer is pointed at its player.
// The consumer field must already be typed SpineCompactPlayback; a reference
// that cannot hold the player, or that points at another removed component
// (SkeletonUtility, SkeletonUtilityBone), stops the cutover instead of being
// left null.
public static class SpineBatchCutover
{
	private const string WheelPilot = "Assets/SpineBaked/Wheel_Parent/LootWheel_Baked.prefab";

	private sealed class Rig
	{
		public string Name;
		public string Data;
		public string[] Prefabs = Array.Empty<string>();
		public string[] Scenes = Array.Empty<string>();
		/// <summary>The bake folder under Assets/SpineBaked.</summary>
		public string Folder;
		/// <summary>The donor prefab and clip name; "Name_Baked" when empty.</summary>
		public string PrefabName;
		public string BoneRootName;
		/// <summary>
		/// The source's initialSkinName when the source component is already
		/// gone; checked against the source when it is still there.
		/// </summary>
		public string InitialSkin;
	}

	private sealed class SourceConfig
	{
		public string AnimationName;
		public bool Loop;
		public float TimeScale;
		public bool Realtime;
		public string InitialSkin;
		public bool Enabled;
	}

	private static readonly Rig[] Rigs =
	{
		new Rig { Name = "ElPorkado", Data = "Assets/ScriptableObject/ElPorkado_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonMM.prefab" }, Folder = "ElPorkado", PrefabName = "ElPorkado_Idle" },
		new Rig { Name = "CakeBar", Data = "Assets/ScriptableObject/CakeBar_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameFlightMenu.prefab" }, Folder = "Batch1/CakeBar" },
		new Rig { Name = "EpicWow", Data = "Assets/ScriptableObject/EpicWow_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/LootCratePopup.prefab", "Assets/Prefab/Wow.prefab", "Assets/Prefab/InGameLevelCompleteMenu.prefab", "Assets/Prefab/Slot.prefab" }, Scenes = new[] { "Assets/Scene/Scenes/UI/CakeRaceMenu.unity", "Assets/Scene/Scenes/UI/KingPigFeed.unity" }, Folder = "Batch1/EpicWow" },
		new Rig { Name = "JackPotStar", Data = "Assets/ScriptableObject/JackPotStar_SkeletonData.asset", Prefabs = new[] { WheelPilot }, Scenes = new[] { "Assets/Scene/Scenes/UI/MainMenu.unity" }, Folder = "Batch1/JackPotStar" },
		new Rig { Name = "Loot_Box_Scrap", Data = "Assets/ScriptableObject/Loot_Box_Scrap_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/LootRewardCommon.prefab", "Assets/Prefab/LootRewardEpic.prefab", "Assets/Prefab/LootRewardLegendary.prefab", "Assets/Prefab/LootRewardRare.prefab", "Assets/Prefab/LootRewardBackface.prefab" }, Folder = "Batch1/Loot_Box_Scrap" },
		new Rig { Name = "FieldOfDreams", Data = "Assets/ScriptableObject/FieldOfDreams_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonFODSandbox.prefab" }, Folder = "Batch2/FieldOfDreams" },
		new Rig { Name = "FindTheSkulls", Data = "Assets/ScriptableObject/FindTheSkulls_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonSkullSandbox.prefab" }, Folder = "Batch2/FindTheSkulls" },
		new Rig { Name = "LittlePigAdventure", Data = "Assets/ScriptableObject/LittlePigAdventure_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonLPASandbox.prefab" }, Folder = "Batch2/LittlePigAdventure" },
		new Rig { Name = "RiseAndSwine", Data = "Assets/ScriptableObject/RiseAndSwine_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonForest.prefab" }, Folder = "Batch2/RiseAndSwine" },
		new Rig { Name = "TuskTilDawn", Data = "Assets/ScriptableObject/TuskTilDawn_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonHalloween.prefab" }, Folder = "Batch3/TuskTilDawn" },
		new Rig { Name = "BarrelPig", Data = "Assets/ScriptableObject/BarrelPig_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/SeasonEndDialog.prefab" }, Folder = "Batch3/BarrelPig" },
		new Rig { Name = "TV_Balloon", Data = "Assets/ScriptableObject/TV_Balloon_SkeletonData.asset", Scenes = new[] { "Assets/Scene/Scenes/UI/CakeRaceMenu.unity", "Assets/Scene/Scenes/UI/MainMenu.unity" }, Folder = "Batch3/TV_Balloon" },
		new Rig { Name = "EndScreen_Banner", Data = "Assets/ScriptableObject/EndScreen_Banner_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameCakeRaceCompleteMenu.prefab" }, Folder = "Batch4/EndScreen_Banner" },
		new Rig { Name = "Level_Up_Wheel_Prize", Data = "Assets/ScriptableObject/Level_Up_Wheel_Prize_SkeletonData.asset", Prefabs = new[] { "Assets/SpineBaked/Wheel_Parent/LootWheel_Baked.prefab" }, Scenes = new[] { "Assets/Scene/Scenes/UI/MainMenu.unity" }, Folder = "Batch4/Level_Up_Wheel_Prize" },
		new Rig { Name = "CakeRace_MenuButton", Data = "Assets/ScriptableObject/CakeRace_MenuButton_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/CakeRaceLocked.prefab" }, Scenes = new[] { "Assets/Scene/Scenes/UI/MainMenu.unity" }, Folder = "Batch5/CakeRace_MenuButton" },
		new Rig { Name = "Judge_Pig", Data = "Assets/ScriptableObject/Judge_Pig_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameCakeRaceCompleteMenu.prefab" }, Folder = "Batch5/Judge_Pig" },
		new Rig { Name = "FindTheStatues", Data = "Assets/ScriptableObject/FindTheStatues_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonStatueSandbox.prefab" }, Folder = "Batch5/FindTheStatues" },
		new Rig { Name = "EndScreen_Score", Data = "Assets/ScriptableObject/EndScreen_Score_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameCakeRaceCompleteMenu.prefab" }, Folder = "Batch5/EndScreen_Score" },
		new Rig { Name = "Cake", Data = "Assets/ScriptableObject/Cake_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameFlightMenu.prefab" }, Folder = "Batch6/Cake" },
		new Rig { Name = "FlightInTheNight", Data = "Assets/ScriptableObject/FlightInTheNight_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonNight.prefab" }, Folder = "Batch6/FlightInTheNight" },
		new Rig { Name = "Hidden_Loot", Data = "Assets/ScriptableObject/Hidden_Loot_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGamePauseMenu.prefab", "Assets/Prefab/EpisodeLootCrate.prefab" }, Folder = "Batch6/Hidden_Loot" },
		new Rig { Name = "Bomb", Data = "Assets/ScriptableObject/Bomb_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameFlightMenu.prefab" }, Folder = "Batch7/Bomb" },
		new Rig { Name = "RoadHogs", Data = "Assets/ScriptableObject/RoadHogs_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonRace.prefab" }, Folder = "Batch7/RoadHogs" },
		new Rig { Name = "GroundHogDay", Data = "Assets/ScriptableObject/GroundHogDay_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonJungle.prefab" }, Folder = "Batch7/GroundHogDay" },
		// Workshop.unity's machine had initialSkinName "Normal" before batch 8
		// removed its SkeletonAnimation; AlienCraftingMachineConverter switches
		// it to "Alien" at run time.
		new Rig { Name = "Craft_Machine", Data = "Assets/ScriptableObject/Craft_Machine_SkeletonData.asset", Scenes = new[] { "Assets/Scene/Scenes/UI/Workshop.unity" }, Folder = "Batch8/Craft_Machine", InitialSkin = "Normal" },
		new Rig { Name = "Crafting_Curtain", Data = "Assets/ScriptableObject/Crafting_Curtain_SkeletonData.asset", Scenes = new[] { "Assets/Scene/Scenes/UI/Workshop.unity" }, Folder = "Batch8/Crafting_Curtain" },
		new Rig { Name = "Loot_Box", Data = "Assets/ScriptableObject/Loot_Box_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/LootCrateAnimation.prefab", "Assets/Prefab/UnlockLootCrateSlot.prefab", "Assets/Prefab/SeasonEndDialog.prefab", "Assets/Prefab/NoFreeSlotsPopup.prefab" }, Folder = "Batch8/Loot_Box" },
		new Rig { Name = "EndScreen_Horn", Data = "Assets/ScriptableObject/EndScreen_Horn_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/InGameCakeRaceCompleteMenu.prefab", WheelPilot }, Scenes = new[] { "Assets/Scene/Scenes/UI/MainMenu.unity" }, Folder = "Batch8/EndScreen_Horn" },
		new Rig { Name = "WhenPigsFly", Data = "Assets/ScriptableObject/WhenPigsFly_SkeletonData.asset", Prefabs = new[] { "Assets/Prefab/EpisodeButtonPlateau.prefab" }, Folder = "Batch8/WhenPigsFly" },
		new Rig
		{
			Name = "Wheel_Parent", Data = "Assets/ScriptableObject/Wheel_Parent_SkeletonData.asset",
			Folder = "Wheel_Parent", PrefabName = "Wheel_Parent", BoneRootName = "SkeletonUtility-Root",
			Prefabs = new[]
			{
				"Assets/Prefab/CakeRaceLocked.prefab", "Assets/Prefab/CakeRaceUnlocked.prefab",
				"Assets/Prefab/GetMoreScrapPopup.prefab", "Assets/Prefab/KingsFavoritePopup.prefab",
				"Assets/Prefab/LPASandboxUnlock.prefab", "Assets/Prefab/LeaderboardDialog.prefab",
				"Assets/Prefab/NoFreeSlotsPopup.prefab", "Assets/Prefab/PurchaseLootcrateConfirmation.prefab",
				"Assets/Prefab/PurchaseProductConfirmation.prefab", "Assets/Prefab/RoadHogsUnlockDialog.prefab",
				"Assets/Prefab/SandboxUnlock.prefab", "Assets/Prefab/SeasonEndDialog.prefab",
				"Assets/Prefab/SpecialSandboxUnlock.prefab", "Assets/Prefab/UnlockLootCrateSlot.prefab",
				"Assets/Prefab/UnlockRoadHogsPartsDialog.prefab", "Assets/Prefab/WorkshopIntroduction.prefab",
				"Assets/Resources/ui/notificationpopup.prefab", WheelPilot,
			},
			Scenes = new[] { "Assets/Scene/Scenes/UI/MainMenu.unity" },
		},
	};

	/// <summary>Rebakes every converted rig and refreshes its consumers.</summary>
	[MenuItem("Tools/Rise and Swine/Spine Bake/Rebake All")]
	public static void BakeAndCutOverAll()
	{
		foreach (Rig rig in Rigs)
		{
			BakeAndCutOver(rig);
		}
		AssetDatabase.SaveAssets();
	}

	/// <summary>Rebakes one rig by name; the batch tools call it for a single rig.</summary>
	public static void BakeAndCutOver(string rigName)
	{
		Rig rig = Array.Find(Rigs, candidate => candidate.Name == rigName);
		if (rig == null) throw new ArgumentException("No converted rig named " + rigName, nameof(rigName));
		BakeAndCutOver(rig);
		AssetDatabase.SaveAssets();
	}

	[MenuItem("Tools/Rise and Swine/Spine Bake/Batch 8 Crates")]
	public static void BakeAndCutOverCrates()
	{
		BakeAndCutOver("Loot_Box");
		BakeAndCutOver("EndScreen_Horn");
		BakeAndCutOver("WhenPigsFly");
	}

	private static void BakeAndCutOver(Rig rig)
	{
		SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.Data);
		if (data == null) throw new InvalidOperationException("Missing " + rig.Data);
		if (data.fromAnimation.Length > 0) throw new InvalidOperationException(rig.Name + " has per-pair mixes; the cutover only carries the default mix.");
		var options = new SpineBakeOptions
		{
			OutputFolder = "Assets/SpineBaked/" + rig.Folder,
			DefaultAnimation = string.Empty,
			PrefabName = string.IsNullOrEmpty(rig.PrefabName) ? rig.Name + "_Baked" : rig.PrefabName,
			BoneRootName = rig.BoneRootName,
		};
		SpineBakeResult result = SpineCompactBaker.BakeRig(data, options);
		foreach (string prefab in rig.Prefabs) CutPrefab(rig, data, result.PrefabPath, prefab);
		foreach (string scene in rig.Scenes) CutScene(rig, data, result.PrefabPath, scene);
		Debug.Log("Spine cutover: " + rig.Name + " baked " + result.RendererCount + " renderers");
	}

	private static void CutPrefab(Rig rig, SkeletonDataAsset data, string donorPath, string prefabPath)
	{
		GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
		GameObject donor = PrefabUtility.LoadPrefabContents(donorPath);
		try
		{
			int count = CutHierarchy(rig, new[] { root.transform }, data, donor);
			if (count == 0) throw new InvalidOperationException(rig.Name + ": no SkeletonAnimation or baked player in " + prefabPath);
			PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool saved);
			if (!saved) throw new InvalidOperationException("Could not save " + prefabPath);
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
			GameObject[] roots = scene.GetRootGameObjects();
			var transforms = new Transform[roots.Length];
			for (int i = 0; i < roots.Length; i++) transforms[i] = roots[i].transform;
			int count = CutHierarchy(rig, transforms, data, donor);
			if (count == 0) throw new InvalidOperationException(rig.Name + ": no SkeletonAnimation or baked player in " + scenePath);
			EditorSceneManager.MarkSceneDirty(scene);
			if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + scenePath);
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
		public SkeletonRenderer Source;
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

	/// <summary>A serialized object reference to a component the cutover removes.</summary>
	private sealed class FieldReference
	{
		public Component Consumer;
		public string Path;
		/// <summary>The cut skeleton GameObject whose player the field must point at.</summary>
		public GameObject Owner;
	}

	/// <summary>
	/// Cuts every source skeleton of <paramref name="data"/> under the roots
	/// in place. A prefab may hold several rigs (the cake-race end screen has
	/// the banner, the judge and the score): each target is the GameObject that
	/// owns its SkeletonAnimation, and a rerun finds the player that carries
	/// this rig's clip. A player of another rig is never a target, so
	/// converting one rig leaves the others alone.
	/// </summary>
	private static int CutHierarchy(Rig rig, Transform[] roots, SkeletonDataAsset data, GameObject donor)
	{
		SpineCompactPlayback donorPlayback = donor.GetComponent<SpineCompactPlayback>();
		if (donorPlayback == null || donorPlayback.Clip == null)
		{
			throw new InvalidOperationException(donor.name + " is not a baked player with a clip.");
		}
		var existing = new Dictionary<SpineCompactPlayback, TextAsset>();
		var cuts = new List<CutTarget>();
		foreach (Transform root in roots)
		{
			foreach (SpineCompactPlayback playback in root.GetComponentsInChildren<SpineCompactPlayback>(true))
			{
				existing[playback] = playback.Clip;
			}
			foreach (SkeletonRenderer skeleton in root.GetComponentsInChildren<SkeletonRenderer>(true))
			{
				if (skeleton.skeletonDataAsset != data) continue;
				cuts.Add(new CutTarget
				{
					Target = skeleton.transform,
					Config = ReadSource(skeleton, rig),
					Bones = SourceBones(skeleton),
					Overrides = SourceOverrides(skeleton),
					Source = skeleton,
				});
			}
			foreach (SpineCompactPlayback playback in root.GetComponentsInChildren<SpineCompactPlayback>(true))
			{
				if (playback.Clip != donorPlayback.Clip) continue;
				if (cuts.Exists(cut => cut.Target == playback.transform)) continue;
				cuts.Add(new CutTarget
				{
					Target = playback.transform,
					Config = ReadBaked(playback, rig),
					Bones = BakedBones(playback.transform, donor.transform),
					Overrides = new List<OverrideInfo>(),
				});
			}
		}
		HashSet<Component> removed = RemovedComponents(cuts);
		var fields = new List<FieldReference>();
		if (rig.Name == "EndScreen_Horn")
		{
			foreach (Transform root in roots)
			{
				foreach (CakeRaceComplete screen in root.GetComponentsInChildren<CakeRaceComplete>(true))
				{
					BackfillHornFields(screen, cuts, fields);
				}
			}
		}
		fields.AddRange(RemovedReferences(roots, removed));
		var players = new Dictionary<GameObject, SpineCompactPlayback>();
		foreach (CutTarget cut in cuts)
		{
			var copied = new HashSet<Transform>();
			CopyBoneChildren(donor.transform, cut.Target, cut.Bones, cut.Target.gameObject.layer, copied);
			RemoveStaleRenderers(cut.Target, copied);
			CopyOverrides(cut);
			SpineCompactPlayback playback = cut.Target.GetComponent<SpineCompactPlayback>();
			if (playback == null) playback = cut.Target.gameObject.AddComponent<SpineCompactPlayback>();
			playback.Configure(donorPlayback.Clip, cut.Config.AnimationName, cut.Config.Loop);
			playback.TimeScale = cut.Config.TimeScale;
			playback.SetTimeSource(cut.Config.Realtime ? SpineCompactPlayback.TimeSource.RealTime : SpineCompactPlayback.TimeSource.Scaled);
			playback.SetDefaultMix(data.defaultMix);
			playback.InitialSkinName = cut.Config.InitialSkin;
			playback.enabled = cut.Config.Enabled;
			// The Edit-mode preview mesh is never saved; the asset keeps none.
			cut.Target.GetComponent<MeshFilter>().sharedMesh = null;
			players[cut.Target.gameObject] = playback;
		}
		AssignPlaybackFields(fields, players);
		if (rig.Name == "Loot_Box")
		{
			foreach (SpineCompactPlayback player in players.Values)
			{
				if (player.GetComponent<SpineCompactLootCrate>() == null) player.gameObject.AddComponent<SpineCompactLootCrate>();
			}
			foreach (Transform root in roots)
			{
				foreach (LeaderboardSeasonEndDialog dialog in root.GetComponentsInChildren<LeaderboardSeasonEndDialog>(true))
				{
					BackfillCrateField(dialog);
				}
				foreach (UnlockLootCrateSlotDialog dialog in root.GetComponentsInChildren<UnlockLootCrateSlotDialog>(true))
				{
					BackfillCrateField(dialog);
				}
			}
		}
		foreach (Component component in removed)
		{
			if (component is SkeletonUtilityBone) UnityEngine.Object.DestroyImmediate(component);
		}
		foreach (Component component in removed)
		{
			if (component is SkeletonUtility) UnityEngine.Object.DestroyImmediate(component);
		}
		foreach (CutTarget cut in cuts)
		{
			if (cut.Source != null) UnityEngine.Object.DestroyImmediate(cut.Source);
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

	private static void BackfillHornFields(CakeRaceComplete screen, List<CutTarget> cuts, List<FieldReference> fields)
	{
		using var serialized = new SerializedObject(screen);
		SerializedProperty legacy = serialized.FindProperty("hornAnimations");
		SerializedProperty compact = serialized.FindProperty("compactHornAnimations");
		SerializedProperty source = legacy.arraySize > 0 ? legacy : compact;
		if (source.arraySize != 6) throw new InvalidOperationException(screen.name + " must have six horn players.");
		compact.arraySize = source.arraySize;
		for (int i = 0; i < source.arraySize; i++)
		{
			// The original array played HornAnimation1 through HornAnimation6
			// in order, and subscribed to events on the first horn only.
			string name = "HornAnimation" + (i + 1);
			var player = source.GetArrayElementAtIndex(i).objectReferenceValue as Component;
			if (player == null || player.gameObject.name != name ||
			    !player.transform.IsChildOf(screen.transform) || !cuts.Exists(cut => cut.Target == player.transform))
			{
				throw new InvalidOperationException(screen.name + " expected " + name + " in horn slot " + i + ".");
			}
			fields.Add(new FieldReference
			{
				Consumer = screen,
				Path = compact.GetArrayElementAtIndex(i).propertyPath,
				Owner = player.gameObject,
			});
		}
		legacy.ClearArray();
		serialized.ApplyModifiedPropertiesWithoutUndo();
	}

	private static void BackfillCrateField(Component dialog)
	{
		using var serialized = new SerializedObject(dialog);
		SerializedProperty property = dialog is LeaderboardSeasonEndDialog
			? serialized.FindProperty("lootCrate")
			: serialized.FindProperty("skeletonAnimation");
		if (property != null && property.objectReferenceValue == null)
		{
			SpineCompactLootCrate[] markers = dialog.GetComponentsInChildren<SpineCompactLootCrate>(true);
			if (markers.Length == 1)
			{
				property.objectReferenceValue = markers[0].GetComponent<SpineCompactPlayback>();
				serialized.ApplyModifiedPropertiesWithoutUndo();
				serialized.Update();
			}
		}
		if (property?.objectReferenceValue is SpineCompactPlayback player && player != null && player.GetComponent<SpineCompactLootCrate>() != null) return;
		throw new InvalidOperationException(dialog.name + " has no unambiguous converted crate player.");
	}

	/// <summary>The serialized SkeletonAnimation configuration, not its runtime state.</summary>
	private static SourceConfig ReadSource(SkeletonRenderer skeleton, Rig rig)
	{
		string skin = skeleton.initialSkinName;
		if (!string.IsNullOrEmpty(rig.InitialSkin) && skin != rig.InitialSkin)
		{
			throw new InvalidOperationException(rig.Name + ": " + skeleton.name + " starts with skin '" + skin + "', the rig expects '" + rig.InitialSkin + "'.");
		}
		var animation = skeleton as SkeletonAnimation;
		return new SourceConfig
		{
			AnimationName = animation == null ? string.Empty : new SerializedObject(animation).FindProperty("_animationName").stringValue,
			Loop = animation != null && animation.loop,
			TimeScale = animation != null ? animation.timeScale : 1f,
			Realtime = animation is RealtimeSkeletonAnimation,
			InitialSkin = skin,
			Enabled = skeleton.enabled,
		};
	}

	private static SourceConfig ReadBaked(SpineCompactPlayback playback, Rig rig)
	{
		return new SourceConfig
		{
			AnimationName = playback.AnimationName ?? string.Empty,
			Loop = playback.Loop,
			TimeScale = playback.TimeScale,
			Realtime = playback.CurrentTimeSource == SpineCompactPlayback.TimeSource.RealTime,
			InitialSkin = !string.IsNullOrEmpty(rig.InitialSkin) && (string.IsNullOrEmpty(playback.InitialSkinName) || playback.InitialSkinName == "default") ? rig.InitialSkin : playback.InitialSkinName,
			Enabled = playback.enabled,
		};
	}

	/// <summary>The SkeletonUtility follower of each bone; it becomes that bone, so socket children follow.</summary>
	private static Dictionary<string, Transform> SourceBones(SkeletonRenderer skeleton)
	{
		var bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
		foreach (SkeletonUtilityBone bone in SourceFollowers(skeleton))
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
	private static List<OverrideInfo> SourceOverrides(SkeletonRenderer skeleton)
	{
		var overrides = new List<OverrideInfo>();
		foreach (SkeletonUtilityBone bone in SourceFollowers(skeleton))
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
		foreach (Transform bone in OwnDescendants(donor))
		{
			if (bone.GetComponent<SpineBakedRenderer>() == null) names.Add(bone.name);
		}
		foreach (Transform candidate in OwnDescendants(player))
		{
			if (names.Contains(candidate.name) && candidate.GetComponent<SpineBakedRenderer>() == null && !bones.ContainsKey(candidate.name))
			{
				bones[candidate.name] = candidate;
			}
		}
		return bones;
	}

	private static IEnumerable<Transform> OwnDescendants(Transform parent)
	{
		foreach (Transform child in parent)
		{
			if (child.GetComponent<SpineCompactPlayback>() != null) continue;
			yield return child;
			foreach (Transform descendant in OwnDescendants(child)) yield return descendant;
		}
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

	private static IEnumerable<SkeletonUtilityBone> SourceFollowers(SkeletonRenderer skeleton)
	{
		foreach (SkeletonUtilityBone bone in skeleton.GetComponentsInChildren<SkeletonUtilityBone>(true))
		{
			if (bone.GetComponentInParent<SkeletonRenderer>(true) == skeleton) yield return bone;
		}
	}

	private static void CopyBoneChildren(Transform source, Transform parent, Dictionary<string, Transform> bones, int layer, HashSet<Transform> copied)
	{
		for (int i = 0; i < source.childCount; i++)
		{
			Transform child = source.GetChild(i);
			if (child.GetComponent<SpineCompactPlayback>() != null) continue;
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
				if (existing != null && existing.GetComponent<SpineCompactPlayback>() == null &&
				    (existing.GetComponent<SpineBakedRenderer>() != null) == isRenderer)
				{
					target = existing;
				}
			}
			if (target == null)
			{
				target = new GameObject(child.name).transform;
				target.SetParent(parent, false);
				target.gameObject.layer = layer;
			}
			// An override-only follower has no source bone to reuse. Record the
			// donor bone's new counterpart so CopyOverrides can wire its driver.
			if (!isRenderer) bones[child.name] = target;
			target.localPosition = child.localPosition;
			target.localRotation = child.localRotation;
			target.localScale = child.localScale;
			copied.Add(target);
			CopyRenderer(child.gameObject, target.gameObject);
			CopyBoneChildren(child, target, bones, layer, copied);
		}
	}

	/// <summary>
	/// A rerun removes the player's slot renderers the new bake did not make
	/// (an attachment it no longer has, or one renamed with its skin), so no
	/// stale renderer can stand in for an attachment.
	/// </summary>
	private static void RemoveStaleRenderers(Transform player, HashSet<Transform> copied)
	{
		foreach (SpineBakedRenderer renderer in SpineCompactSkeleton.CollectOwnRenderers(player))
		{
			if (copied.Contains(renderer.transform)) continue;
			if (renderer.transform.childCount > 0)
			{
				throw new InvalidOperationException("Stale baked renderer " + renderer.name + " under " + player.name + " has children; move them first.");
			}
			UnityEngine.Object.DestroyImmediate(renderer.gameObject);
		}
	}

	/// <summary>
	/// Every serialized object reference under the roots (array elements and
	/// nested fields included) to a component the cut removes. A reference to
	/// the skeleton itself (SkeletonAnimation or SkeletonRenderer) will point
	/// at the player; any other removed component has no stand-in, so the
	/// cutover stops. The data is read before the components are removed; a
	/// reference whose field is already typed SpineCompactPlayback no longer
	/// binds and is recovered by its raw ID.
	/// </summary>
	private static HashSet<Component> RemovedComponents(List<CutTarget> cuts)
	{
		var removed = new HashSet<Component>();
		foreach (CutTarget cut in cuts)
		{
			if (cut.Source == null) continue;
			removed.Add(cut.Source);
			foreach (SkeletonUtilityBone bone in SourceFollowers(cut.Source)) removed.Add(bone);
			foreach (SkeletonUtility utility in cut.Target.GetComponents<SkeletonUtility>()) removed.Add(utility);
		}
		return removed;
	}

	private static List<FieldReference> RemovedReferences(Transform[] roots, HashSet<Component> removed)
	{
		var fields = new List<FieldReference>();
		if (removed.Count == 0) return fields;
		foreach (Transform root in roots)
		{
			foreach (Component consumer in root.GetComponentsInChildren<Component>(true))
			{
				if (consumer == null || removed.Contains(consumer)) continue;
				using var serialized = new SerializedObject(consumer);
				SerializedProperty property = serialized.GetIterator();
				while (property.Next(true))
				{
					if (property.propertyType != SerializedPropertyType.ObjectReference || property.propertyPath == "m_Script") continue;
					UnityEngine.Object value = property.objectReferenceValue;
					EntityId entityId = property.objectReferenceEntityIdValue;
					if (value == null && entityId.IsValid())
					{
						value = EditorUtility.EntityIdToObject(entityId);
					}
					if (!(value is Component component) || !removed.Contains(component)) continue;
					string label = consumer.GetType().Name + "." + property.propertyPath + " on " + consumer.name;
					if (!(component is SkeletonRenderer))
					{
						throw new InvalidOperationException(label + " references the " + component.GetType().Name + " the cutover removes; nothing replaces it.");
					}
					fields.Add(new FieldReference { Consumer = consumer, Path = property.propertyPath, Owner = component.gameObject });
				}
			}
		}
		return fields;
	}

	/// <summary>
	/// Points every field that held a replaced skeleton at its player and
	/// fails if the field cannot hold it (its type was not changed to
	/// SpineCompactPlayback) or if it ends up anything else.
	/// </summary>
	private static void AssignPlaybackFields(List<FieldReference> fields, Dictionary<GameObject, SpineCompactPlayback> players)
	{
		foreach (FieldReference field in fields)
		{
			SpineCompactPlayback playback = players[field.Owner];
			using var serialized = new SerializedObject(field.Consumer);
			SerializedProperty property = serialized.FindProperty(field.Path);
			if (property != null)
			{
				property.objectReferenceValue = playback;
				serialized.ApplyModifiedPropertiesWithoutUndo();
				serialized.Update();
				if (property.objectReferenceValue == playback) continue;
			}
			throw new InvalidOperationException(field.Consumer.GetType().Name + "." + field.Path + " on " + field.Consumer.name + " cannot hold the SpineCompactPlayback that replaces its skeleton; change the field's type first.");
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

	/// <summary>Exercise both outcomes of backfilling a legacy player's serialized reference.</summary>
	public static string CheckReferenceBackfill(bool legacyField)
	{
		const string rigName = "CakeBar";
		Rig rig = Array.Find(Rigs, candidate => candidate.Name == rigName);
		SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.Data);
		GameObject donor = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SpineBaked/Batch1/CakeBar/CakeBar_Baked.prefab");
		var root = new GameObject("Backfill fixture");
		root.SetActive(false);
		try
		{
			var owner = new GameObject("Legacy rig");
			owner.transform.SetParent(root.transform, false);
			var legacy = owner.AddComponent<SkeletonAnimation>();
			legacy.skeletonDataAsset = data;
			var consumer = root.AddComponent<SpineCutoverReferenceProbe>();
			if (legacyField) consumer.LegacyPlayer = legacy;
			else consumer.Player = legacy;
			using var serialized = new SerializedObject(consumer);
			SerializedProperty reference = legacyField
				? serialized.FindProperty(nameof(SpineCutoverReferenceProbe.LegacyPlayer))
				: serialized.FindProperty(nameof(SpineCutoverReferenceProbe.Player));
			if (reference.objectReferenceValue != legacy) return "Fixture lost the legacy reference.";
			try
			{
				if (CutHierarchy(rig, new[] { root.transform }, data, donor) != 1) return "Fixture did not convert one skeleton.";
			}
			catch (InvalidOperationException exception) when (legacyField && exception.Message.Contains("cannot hold the SpineCompactPlayback"))
			{
				return legacy != null ? null : "The failed fixture removed the legacy skeleton.";
			}
			if (legacyField) return "The cutover accepted a field that still has the legacy type.";
			serialized.Update();
			SpineCompactPlayback playback = owner.GetComponent<SpineCompactPlayback>();
			return legacy == null && playback != null && reference.objectReferenceValue == playback
				? null
				: "The cutover did not replace the legacy reference.";
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(root);
		}
	}
}
