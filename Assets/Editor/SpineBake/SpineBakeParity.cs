using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Spine;
using Spine.Unity;
using Spine.Unity.MeshGeneration;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Animation = Spine.Animation;
using SpineEvent = Spine.Event;

/// <summary>
/// Editor-side parity probe for every baked rig against the Spine 3.4 runtime
/// in this repository. It lives in the Editor assembly because only that
/// assembly sees the Spine runtime and the baked types together; the EditMode
/// test calls RunAll through reflection (an asmdef test cannot reference a
/// predefined assembly) and fails with the returned message.
///
/// Poses are sampled the way each clip plays: Animation.Apply on a setup-pose
/// Spine skeleton against SpineCompactSkeleton.Apply on a setup-pose baked
/// skeleton, with the same loop flag, and compared slot by slot: attachment
/// (also for empty slots) and draw order, then the skeleton's one mesh quad
/// by quad in Spine's draw order with vertices and vertex colours.
/// SpineBakeCallbackParity drives both AnimationStates.
/// </summary>
public static class SpineBakeParity
{
	internal sealed class Rig
	{
		public string Name;
		public string DataPath;
		public string PrefabPath;
		/// <summary>The rig's own GameObject under the prefab root; empty for a root player.</summary>
		public string PlayerPath;
		public float PixelsPerUnit;
		public string SkinName;
	}

	internal static readonly Rig[] Batch1 =
	{
		new Rig { Name = "CakeBar", DataPath = "Assets/ScriptableObject/CakeBar_SkeletonData.asset", PrefabPath = "Assets/SpineBaked/Batch1/CakeBar/CakeBar_Baked.prefab", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "EpicWow", DataPath = "Assets/ScriptableObject/EpicWow_SkeletonData.asset", PrefabPath = "Assets/SpineBaked/Batch1/EpicWow/EpicWow_Baked.prefab", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "JackPotStar", DataPath = "Assets/ScriptableObject/JackPotStar_SkeletonData.asset", PrefabPath = "Assets/SpineBaked/Batch1/JackPotStar/JackPotStar_Baked.prefab", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "Loot_Box_Scrap", DataPath = "Assets/ScriptableObject/Loot_Box_Scrap_SkeletonData.asset", PrefabPath = "Assets/SpineBaked/Batch1/Loot_Box_Scrap/Loot_Box_Scrap_Baked.prefab", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
	};

	internal static readonly Rig[] Batch2 =
	{
		new Rig { Name = "FieldOfDreams", DataPath = "Assets/ScriptableObject/FieldOfDreams_SkeletonData.asset", PrefabPath = "Assets/Prefab/EpisodeButtonFODSandbox.prefab", PlayerPath = "EpisodeAnimation", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "FindTheSkulls", DataPath = "Assets/ScriptableObject/FindTheSkulls_SkeletonData.asset", PrefabPath = "Assets/Prefab/EpisodeButtonSkullSandbox.prefab", PlayerPath = "EpisodeAnimation", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "LittlePigAdventure", DataPath = "Assets/ScriptableObject/LittlePigAdventure_SkeletonData.asset", PrefabPath = "Assets/Prefab/EpisodeButtonLPASandbox.prefab", PlayerPath = "EpisodeAnimation", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "RiseAndSwine", DataPath = "Assets/ScriptableObject/RiseAndSwine_SkeletonData.asset", PrefabPath = "Assets/Prefab/EpisodeButtonForest.prefab", PlayerPath = "EpisodeAnimation", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
	};

	internal static readonly Rig[] Batch3 =
	{
		new Rig { Name = "TuskTilDawn", DataPath = "Assets/ScriptableObject/TuskTilDawn_SkeletonData.asset", PrefabPath = "Assets/Prefab/EpisodeButtonHalloween.prefab", PlayerPath = "EpisodeAnimation", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "BarrelPig", DataPath = "Assets/ScriptableObject/BarrelPig_SkeletonData.asset", PrefabPath = "Assets/Prefab/SeasonEndDialog.prefab", PlayerPath = "SkeletonUtility-Root/root/BN_Shake/RewardContainer/Barrel/Barrel", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "TV_Balloon", DataPath = "Assets/ScriptableObject/TV_Balloon_SkeletonData.asset", PrefabPath = "Assets/SpineBaked/Batch3/TV_Balloon/TV_Balloon_Baked.prefab", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
	};

	internal static readonly Rig[] Batch5 =
	{
		new Rig { Name = "CakeRace_MenuButton", DataPath = "Assets/ScriptableObject/CakeRace_MenuButton_SkeletonData.asset", PrefabPath = "Assets/Prefab/CakeRaceLocked.prefab", PlayerPath = "SkeletonUtility-Root/root/BN_Shake/ItemBox/CakeRace", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "Judge_Pig", DataPath = "Assets/ScriptableObject/Judge_Pig_SkeletonData.asset", PrefabPath = "Assets/Prefab/InGameCakeRaceCompleteMenu.prefab", PlayerPath = "JudgePig", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "FindTheStatues", DataPath = "Assets/ScriptableObject/FindTheStatues_SkeletonData.asset", PrefabPath = "Assets/Prefab/EpisodeButtonStatueSandbox.prefab", PlayerPath = "EpisodeAnimation", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "EndScreen_Score", DataPath = "Assets/ScriptableObject/EndScreen_Score_SkeletonData.asset", PrefabPath = "Assets/Prefab/InGameCakeRaceCompleteMenu.prefab", PlayerPath = "ScoreBar", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
	};

	internal static readonly Rig[] Batch4 =
	{
		new Rig { Name = "EndScreen_Banner", DataPath = "Assets/ScriptableObject/EndScreen_Banner_SkeletonData.asset", PrefabPath = "Assets/Prefab/InGameCakeRaceCompleteMenu.prefab", PlayerPath = "CompletedBanner", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "Level_Up_Wheel_Prize", DataPath = "Assets/ScriptableObject/Level_Up_Wheel_Prize_SkeletonData.asset", PrefabPath = "Assets/SpineBaked/Batch4/Level_Up_Wheel_Prize/Level_Up_Wheel_Prize_Baked.prefab", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
	};

	internal static readonly Rig[] Batch6 =
	{
		new Rig { Name = "Cake", DataPath = "Assets/ScriptableObject/Cake_SkeletonData.asset", PrefabPath = "Assets/SpineBaked/Batch6/Cake/Cake_Baked.prefab", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "Cake (flight menu)", DataPath = "Assets/ScriptableObject/Cake_SkeletonData.asset", PrefabPath = "Assets/Prefab/InGameFlightMenu.prefab", PlayerPath = "CakeRaceHUD/CakeRaceScore/CakeMeterLeft/Cakes/Cake0", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "FlightInTheNight", DataPath = "Assets/ScriptableObject/FlightInTheNight_SkeletonData.asset", PrefabPath = "Assets/Prefab/EpisodeButtonNight.prefab", PlayerPath = "EpisodeAnimation", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "Hidden_Loot", DataPath = "Assets/ScriptableObject/Hidden_Loot_SkeletonData.asset", PrefabPath = "Assets/Prefab/EpisodeLootCrate.prefab", PlayerPath = "PigAnimation", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
	};

	internal static readonly Rig[] Batch8Ik =
	{
		new Rig { Name = "Craft_Machine", DataPath = "Assets/ScriptableObject/Craft_Machine_SkeletonData.asset", PrefabPath = "Assets/SpineBaked/Batch8/Craft_Machine/Craft_Machine_Baked.prefab", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit, SkinName = "Normal" },
		new Rig { Name = "Craft_Machine (Alien)", DataPath = "Assets/ScriptableObject/Craft_Machine_SkeletonData.asset", PrefabPath = "Assets/SpineBaked/Batch8/Craft_Machine/Craft_Machine_Baked.prefab", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit, SkinName = "Alien" },
		new Rig { Name = "Crafting_Curtain", DataPath = "Assets/ScriptableObject/Crafting_Curtain_SkeletonData.asset", PrefabPath = "Assets/SpineBaked/Batch8/Crafting_Curtain/Crafting_Curtain_Baked.prefab", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
	};

	internal static readonly Rig[] Batch8Crates =
	{
		new Rig { Name = "EndScreen_Horn", DataPath = "Assets/ScriptableObject/EndScreen_Horn_SkeletonData.asset", PrefabPath = "Assets/SpineBaked/Batch8/EndScreen_Horn/EndScreen_Horn_Baked.prefab", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "WhenPigsFly", DataPath = "Assets/ScriptableObject/WhenPigsFly_SkeletonData.asset", PrefabPath = "Assets/Prefab/EpisodeButtonPlateau.prefab", PlayerPath = "EpisodeAnimation", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
	};

	internal static IEnumerable<Rig> CrateRigs()
	{
		foreach (string skin in new[] { "Bronze", "Cardboard", "Glass", "Gold", "Marble", "Metal", "Wood" })
		{
			yield return new Rig { Name = "Loot_Box (" + skin + ")", DataPath = "Assets/ScriptableObject/Loot_Box_SkeletonData.asset", PrefabPath = "Assets/Prefab/LootCrateAnimation.prefab", PlayerPath = "Root", SkinName = skin, PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit };
		}
	}

	internal static readonly Rig[] Batch7Constraints =
	{
		new Rig { Name = "RoadHogs", DataPath = "Assets/ScriptableObject/RoadHogs_SkeletonData.asset", PrefabPath = "Assets/Prefab/EpisodeButtonRace.prefab", PlayerPath = "EpisodeAnimation", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
		new Rig { Name = "GroundHogDay", DataPath = "Assets/ScriptableObject/GroundHogDay_SkeletonData.asset", PrefabPath = "Assets/Prefab/EpisodeButtonJungle.prefab", PlayerPath = "EpisodeAnimation", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
	};

	internal static readonly Rig[] Batch7 =
	{
		new Rig { Name = "Bomb", DataPath = "Assets/ScriptableObject/Bomb_SkeletonData.asset", PrefabPath = "Assets/Prefab/InGameFlightMenu.prefab", PlayerPath = "CakeRaceHUD/CakeRaceTimeCounter/TimeBomb", PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit },
	};

	internal static readonly Rig ElPorkado = new Rig
	{
		Name = "ElPorkado",
		DataPath = "Assets/ScriptableObject/ElPorkado_SkeletonData.asset",
		// The game's own tile: the baked pilot copies were never used.
		PrefabPath = "Assets/Prefab/EpisodeButtonMM.prefab",
		PlayerPath = "EpisodeAnimation",
		PixelsPerUnit = SpineBakeAcceptance.TilePixelsPerUnit,
	};

	internal static readonly Rig WheelDialog = new Rig
	{
		Name = "Wheel_Parent (SeasonEndDialog)",
		DataPath = "Assets/ScriptableObject/Wheel_Parent_SkeletonData.asset",
		PrefabPath = "Assets/Prefab/SeasonEndDialog.prefab",
		PixelsPerUnit = SpineBakeAcceptance.WheelPixelsPerUnit,
	};

	public static string RunAll()
	{
		Func<string>[] checks =
		{
			RunElPorkado,
			RunWheel,
			RunEvents,
			CheckBoneSemantics,
			CheckDrawOrderTimeline,
			RunBatch1,
			CheckBatch1Consumers,
			RunBatch2,
			CheckBatch2Consumers,
			RunBatch3,
			CheckBatch3Consumers,
			RunBatch4,
			CheckBatch4Consumers,
			RunBatch5,
			RunBatch6,
			RunBatch7Constraints,
			RunBatch7,
			RunBatch8Ik,
			RunBatch8Crates,
			CheckBatchSetup,
			CheckFollowerTransforms,
			SpineBakeCallbackParity.Run,
		};
		foreach (Func<string> check in checks)
		{
			string error = check();
			if (error != null)
			{
				return error;
			}
		}
		return null;
	}

	// ------------------------------------------------------------------
	// Pose sampling.

	/// <summary>Vertex error over a run, in world units.</summary>
	internal sealed class VertexError
	{
		public float Worst;
		public double Sum;
		public int Count;
		public string WorstAt = string.Empty;

		public void Add(float distance, string at)
		{
			if (distance > Worst)
			{
				Worst = distance;
				WorstAt = at;
			}
			Sum += distance * distance;
			Count++;
		}

		public string Check(string label, float pixelsPerUnit)
		{
			float rms = Mathf.Sqrt((float)(Sum / Mathf.Max(1, Count)));
			float worstPixels = Worst * pixelsPerUnit;
			float rmsPixels = rms * pixelsPerUnit;
			Debug.Log(string.Format(CultureInfo.InvariantCulture, "Spine bake parity {0}: worst={1:R} px at {2}, rms={3:R} px, vertices={4}", label, worstPixels, WorstAt, rmsPixels, Count));
			if (worstPixels > SpineBakeAcceptance.WorstPixelLimit)
			{
				return string.Format(CultureInfo.InvariantCulture, "{0}: worst vertex error {1:R} px > {2:R} px at {3}", label, worstPixels, SpineBakeAcceptance.WorstPixelLimit, WorstAt);
			}
			if (rmsPixels > SpineBakeAcceptance.RmsPixelLimit)
			{
				return string.Format(CultureInfo.InvariantCulture, "{0}: RMS vertex error {1:R} px > {2:R} px", label, rmsPixels, SpineBakeAcceptance.RmsPixelLimit);
			}
			return null;
		}
	}

	/// <summary>
	/// An instance of a baked prefab in a preview scene, initialised like Awake.
	/// The player is the rig's own GameObject (its PlayerPath), never whichever
	/// SpineCompactPlayback a children search happens to return: the cake-race
	/// end screen holds the banner, the judge and the score side by side.
	/// </summary>
	internal sealed class BakedInstance : IDisposable
	{
		public readonly GameObject Root;
		public readonly SpineCompactPlayback Playback;
		private readonly Scene m_Scene;

		public BakedInstance(string prefabPath, SkeletonDataAsset data, string animationName = "", bool loop = false, string playerPath = null, string skinName = null)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
			if (prefab == null)
			{
				throw new InvalidOperationException("Missing baked prefab " + prefabPath);
			}
			m_Scene = EditorSceneManager.NewPreviewScene();
			Root = UnityEngine.Object.Instantiate(prefab);
			SceneManager.MoveGameObjectToScene(Root, m_Scene);
			Playback = FindPlayer(Root.transform, prefabPath, playerPath);
			Playback.Configure(Playback.Clip, animationName, loop);
			Playback.SetDefaultMix(data.defaultMix);
			if (skinName != null) Playback.InitialSkinName = skinName;
			Playback.Initialize(true);
		}

		private static SpineCompactPlayback FindPlayer(Transform root, string prefabPath, string playerPath)
		{
			Transform owner = string.IsNullOrEmpty(playerPath) ? root : root.Find(playerPath);
			if (owner == null)
			{
				throw new InvalidOperationException(prefabPath + " has no player at '" + playerPath + "'");
			}
			SpineCompactPlayback playback = owner.GetComponent<SpineCompactPlayback>();
			if (playback == null)
			{
				throw new InvalidOperationException(prefabPath + " player '" + (string.IsNullOrEmpty(playerPath) ? root.name : playerPath) + "' has no SpineCompactPlayback");
			}
			return playback;
		}

		public void Dispose()
		{
			if (Playback != null && Playback.Valid)
			{
				Playback.Skeleton.DestroyMesh();
			}
			UnityEngine.Object.DestroyImmediate(Root);
			EditorSceneManager.ClosePreviewScene(m_Scene);
		}
	}

	/// <summary>
	/// A live Spine 3.4 rig for a baked player: the same SkeletonUtility follower
	/// hierarchy, and one Override follower per baked Override, reading the same
	/// driver Transform. Clip sampling uses it when the player carries overrides;
	/// comparing a raw Skeleton would miss what the consumer does to the bone.
	/// </summary>
	internal sealed class LiveInstance : IDisposable
	{
		public readonly GameObject Root;
		public readonly SkeletonAnimation Animation;
		public readonly SkeletonUtility Utility;
		private readonly Dictionary<string, Transform> m_OverrideDrivers;

		public Skeleton Skeleton => Animation.skeleton;

		public LiveInstance(SkeletonDataAsset dataAsset, SpineCompactPlayback baked)
		{
			Root = new GameObject("SpineBakeLive " + dataAsset.name);
			try
			{
				Animation = Root.AddComponent<SkeletonAnimation>();
				Animation.skeletonDataAsset = dataAsset;
				Animation.initialSkinName = baked.InitialSkinName;
				Animation.Initialize(true);
				Utility = AttachFollowers(Root, Animation, baked, out m_OverrideDrivers);
			}
			catch
			{
				if (Root != null) UnityEngine.Object.DestroyImmediate(Root);
				throw;
			}
		}

		/// <summary>The Transform the live Override follower reads for a bone, as the game moves it.</summary>
		public Transform OverrideDriver(string boneName)
		{
			return m_OverrideDrivers.TryGetValue(boneName, out Transform driver) ? driver : null;
		}

		/// <summary>SkeletonAnimation's Apply, UpdateLocal, world transform and UpdateWorld order.</summary>
		public void Sample(Animation animation, float time, bool loop)
		{
			Skeleton skeleton = Skeleton;
			skeleton.SetToSetupPose();
			animation.Apply(skeleton, -1f, time, loop, null);
			foreach (SkeletonUtilityBone bone in Utility.utilityBones) bone.transformLerpComplete = false;
			foreach (SkeletonUtilityBone bone in Utility.utilityBones) bone.DoUpdate();
			skeleton.UpdateWorldTransform();
			foreach (SkeletonUtilityBone bone in Utility.utilityBones) bone.DoUpdate();
			skeleton.UpdateWorldTransform();
		}

		public void Dispose()
		{
			UnityEngine.Object.DestroyImmediate(Root);
		}
	}

	/// <summary>
	/// Spawns a SkeletonUtility follower hierarchy for a live SkeletonAnimation
	/// and one Override follower per baked Override, copying the driver's authored
	/// Transform so both rigs start from the same pose. Returns the utility; a rig
	/// without overrides still gets the full follower hierarchy.
	/// </summary>
	internal static SkeletonUtility AttachFollowers(GameObject root, SkeletonAnimation animation, SpineCompactPlayback baked, out Dictionary<string, Transform> drivers)
	{
		drivers = new Dictionary<string, Transform>(StringComparer.Ordinal);
		var utility = root.AddComponent<SkeletonUtility>();
		utility.skeletonRenderer = animation;
		utility.boneRoot = utility.GetBoneRoot();
		utility.SpawnHierarchy(SkeletonUtilityBone.Mode.Follow, true, true, true);
		if (baked == null) return utility;
		foreach (SpineCompactBoneOverride over in baked.GetComponentsInChildren<SpineCompactBoneOverride>(true))
		{
			string boneName = over.transform.name;
			SkeletonUtilityBone follow = null;
			foreach (SkeletonUtilityBone candidate in utility.utilityBones)
			{
				if (candidate.mode == SkeletonUtilityBone.Mode.Follow && candidate.boneName == boneName)
				{
					follow = candidate;
					break;
				}
			}
			if (follow == null) throw new InvalidOperationException("Override " + boneName + ": the live rig has no follower for that bone.");
			if (over.Source == null) throw new InvalidOperationException("Override " + boneName + ": the baked player has no driver.");
			if (over.ParentReference != null) throw new InvalidOperationException("Override " + boneName + ": a parentReference is not supported by this probe.");
			GameObject driver = utility.SpawnBone(follow.bone, follow.transform.parent, SkeletonUtilityBone.Mode.Override, over.Position, over.Rotation, over.Scale);
			driver.name = over.Source.name;
			driver.transform.localPosition = over.Source.localPosition;
			driver.transform.localRotation = over.Source.localRotation;
			driver.transform.localScale = over.Source.localScale;
			SkeletonUtilityBone follower = driver.GetComponent<SkeletonUtilityBone>();
			follower.overrideAlpha = over.Alpha;
			follower.flipX = over.FlipX;
			drivers[boneName] = driver.transform;
		}
		return utility;
	}

	/// <summary>Both skeletons in setup pose, then one clip applied at time with the given loop flag.</summary>
	internal static void SamplePose(Skeleton reference, Animation animation, SpineCompactPlayback playback, float time, bool loop)
	{
		reference.SetToSetupPose();
		animation.Apply(reference, -1f, time, loop, null);
		reference.UpdateWorldTransform();
		SampleCompact(animation, playback, time, loop);
	}

	/// <summary>The baked side of SamplePose, also used by the live-rig sampling.</summary>
	internal static void SampleCompact(Animation animation, SpineCompactPlayback playback, float time, bool loop)
	{
		SpineCompactSkeleton compact = playback.Skeleton;
		compact.SetToSetupPose();
		SpineCompactClipData compactClip = playback.State.Data.FindAnimation(animation.Name);
		if (compactClip == null) throw new System.InvalidOperationException("Parity: " + animation.Name + " is missing from the compact bake on " + playback.name);
		compact.Apply(compactClip, -1f, time, loop, null, 1f);
		compact.UpdateTransforms();
		playback.LateUpdate();
	}

	/// <summary>
	/// Compares one pose: every slot's attachment (also the ones the reference
	/// leaves empty), the draw order, and the mesh, which must draw exactly
	/// Spine's attachments in Spine's draw order with its vertices
	/// (accumulated) and FillVerts colours (exact bytes).
	/// </summary>
	internal static string ComparePose(string label, Skeleton reference, SpineCompactPlayback playback, VertexError error, bool exactVertices = false)
	{
		SpineCompactSkeleton compact = playback.Skeleton;
		if (compact.SlotCount != reference.Slots.Count)
		{
			return label + ": baked skeleton has " + compact.SlotCount + " slots, Spine has " + reference.Slots.Count;
		}
		for (int s = 0; s < reference.Slots.Count; s++)
		{
			Slot slot = reference.Slots.Items[s];
			string expected = slot.Attachment != null ? slot.Attachment.Name : null;
			string actual = compact.GetAttachment(s);
			if (expected != actual)
			{
				return label + ": slot " + slot.Data.Name + " has attachment '" + (actual ?? "<none>") + "', Spine has '" + (expected ?? "<none>") + "'";
			}
			ReadOnlySpan<float> deform = compact.GetSlotDeform(s);
			if (deform.Length != slot.AttachmentVertices.Count) return label + ": deform count differs on " + slot.Data.Name;
			for (int i = 0; i < deform.Length; i++)
			{
				if (!BitEqual(deform[i], slot.AttachmentVertices.Items[i]))
				{
					return label + ": deform value " + i + " differs on " + slot.Data.Name;
				}
			}
		}
		IReadOnlyList<int> order = compact.DrawOrder;
		for (int i = 0; i < reference.DrawOrder.Count; i++)
		{
			if (reference.DrawOrder.Items[i].Data.Index != order[i])
			{
				return label + ": draw position " + i + " is slot " + order[i] + ", Spine has " + reference.DrawOrder.Items[i].Data.Name;
			}
		}
		// The mesh must hold one quad per drawn Spine slot, in Spine's draw
		// order, with Spine's vertices and FillVerts colours.
		Mesh mesh = compact.Mesh;
		var vertices = new List<Vector3>();
		var colors = new List<Color32>();
		var uvs = new List<Vector2>();
		var materials = new List<Material>();
		var triangles = new List<int>();
		mesh.GetVertices(vertices);
		mesh.GetColors(colors);
		mesh.GetUVs(0, uvs);
		playback.GetComponent<MeshRenderer>().GetSharedMaterials(materials);
		if (uvs.Count != vertices.Count) return label + ": the mesh UV and vertex counts differ";
		IReadOnlyList<SpineBakedRenderer> drawn = compact.Drawn;
		// Both meshes are in the skeleton's own space: Spine's skeleton sits at
		// the SkeletonRenderer's origin, the baked mesh at the player's.
		int vertexCursor = 0;
		int drawnIndex = 0;
		int submesh = -1;
		int firstSlot = 0;
		int firstVertex = 0;
		int triangleCount = 0;
		Material previousMaterial = null;
		for (int i = 0; i < reference.DrawOrder.Count; i++)
		{
			Slot slot = reference.DrawOrder.Items[i];
			if (slot.Attachment == null) continue;
			// A path attachment is the guide a PathConstraint follows, not a drawable.
			if (slot.Attachment is PathAttachment) continue;
			if (!(slot.Attachment is RegionAttachment) && !(slot.Attachment is MeshAttachment))
			{
				return label + ": unsupported attachment " + slot.Attachment.GetType().Name + " on " + slot.Data.Name;
			}
			if (drawnIndex >= drawn.Count || drawn[drawnIndex].SlotIndex != slot.Data.Index || drawn[drawnIndex].AttachmentName != slot.Attachment.Name)
			{
				return label + ": mesh quad " + drawnIndex + " is " + (drawnIndex < drawn.Count ? drawn[drawnIndex].SlotName + "/" + drawn[drawnIndex].AttachmentName : "missing") + ", Spine draws " + slot.Data.Name + "/" + slot.Attachment.Name;
			}
			Material material = SpineBaker.GetMaterial(slot.Attachment);
			if (submesh < 0 || material != previousMaterial)
			{
				if (submesh >= 0 && !TrianglesMatch(reference, mesh, triangles, submesh, triangleCount, firstVertex, firstSlot, i))
				{
					return label + ": triangle indices differ in submesh " + submesh;
				}
				submesh++;
				if (submesh >= materials.Count || materials[submesh] != material)
				{
					return label + ": material differs in submesh " + submesh + " at " + slot.Data.Name;
				}
				firstSlot = i;
				firstVertex = vertexCursor;
				triangleCount = 0;
				previousMaterial = material;
			}
			Color32 expectedColor = FillVertsColor(reference, slot, slot.Attachment);
			if (slot.Attachment is RegionAttachment region)
			{
				float[] world = new float[8];
				region.ComputeWorldVertices(slot.Bone, world);
				var corners = new[]
				{
					new Vector2(world[0], world[1]), new Vector2(world[6], world[7]),
					new Vector2(world[2], world[3]), new Vector2(world[4], world[5]),
				};
				for (int k = 0; k < 4; k++)
				{
					int uvIndex = RegionVertexOffsets[k];
					if (!UvMatches(uvs[vertexCursor + k], region.UVs, uvIndex)) return label + ": UV differs on " + slot.Data.Name;
					Vector3 vertex = vertices[vertexCursor + k];
					if (exactVertices && (!BitEqual(corners[k].x, vertex.x) || !BitEqual(corners[k].y, vertex.y)))
					{
						return label + ": region vertex " + k + " differs on " + slot.Data.Name + "/" + region.Name;
					}
					error.Add(Vector2.Distance(corners[k], new Vector2(vertex.x, vertex.y)), label + " " + slot.Data.Name + "/" + region.Name);
					Color32 color = colors[vertexCursor + k];
					if (expectedColor.r != color.r || expectedColor.g != color.g || expectedColor.b != color.b || expectedColor.a != color.a)
					{
						return string.Format(CultureInfo.InvariantCulture, "{0}: {1}/{2} vertex colour ({3},{4},{5},{6}), Spine ({7},{8},{9},{10})", label, slot.Data.Name, region.Name, color.r, color.g, color.b, color.a, expectedColor.r, expectedColor.g, expectedColor.b, expectedColor.a);
					}
				}
				vertexCursor += 4;
				triangleCount += 6;
			}
			else
			{
				MeshAttachment attachment = (MeshAttachment)slot.Attachment;
				float[] world = new float[attachment.WorldVerticesLength];
				attachment.ComputeWorldVertices(slot, world);
				for (int k = 0; k < world.Length / 2; k++)
				{
					if (!UvMatches(uvs[vertexCursor + k], attachment.UVs, k * 2)) return label + ": UV differs on " + slot.Data.Name;
					Vector3 vertex = vertices[vertexCursor + k];
					if ((exactVertices || slot.AttachmentVertices.Count != 0) &&
					    (!BitEqual(world[k * 2], vertex.x) || !BitEqual(world[k * 2 + 1], vertex.y)))
					{
						return label + ": mesh vertex " + k + " differs on " + slot.Data.Name + "/" + attachment.Name;
					}
					error.Add(Vector2.Distance(new Vector2(world[k * 2], world[k * 2 + 1]), new Vector2(vertex.x, vertex.y)), label + " " + slot.Data.Name + "/" + attachment.Name);
					Color32 color = colors[vertexCursor + k];
					if (expectedColor.r != color.r || expectedColor.g != color.g || expectedColor.b != color.b || expectedColor.a != color.a)
					{
						return string.Format(CultureInfo.InvariantCulture, "{0}: {1}/{2} vertex colour ({3},{4},{5},{6}), Spine ({7},{8},{9},{10})", label, slot.Data.Name, attachment.Name, color.r, color.g, color.b, color.a, expectedColor.r, expectedColor.g, expectedColor.b, expectedColor.a);
					}
				}
				vertexCursor += world.Length / 2;
				triangleCount += attachment.Triangles.Length;
			}
			drawnIndex++;
		}
		if (drawnIndex != drawn.Count || vertices.Count != vertexCursor)
		{
			return label + ": the mesh draws " + drawn.Count + " attachments (" + vertices.Count + " vertices), Spine " + drawnIndex;
		}
		if (submesh + 1 != materials.Count || submesh + 1 != mesh.subMeshCount)
		{
			return $"{label}: Spine draws {submesh + 1} submeshes, compact has {mesh.subMeshCount} submeshes and {materials.Count} materials";
		}
		if (submesh >= 0 && !TrianglesMatch(reference, mesh, triangles, submesh, triangleCount, firstVertex, firstSlot, reference.DrawOrder.Count))
		{
			return label + ": triangle indices differ in submesh " + submesh;
		}
		return null;
	}

	private static readonly int[] RegionVertexOffsets = { 0, 6, 2, 4 };

	private static bool UvMatches(Vector2 actual, float[] expected, int index)
	{
		return BitEqual(actual.x, expected[index]) && BitEqual(actual.y, expected[index + 1]);
	}

	private static bool TrianglesMatch(Skeleton reference, Mesh mesh, List<int> actual, int submesh,
		int count, int firstVertex, int firstSlot, int endSlot)
	{
		mesh.GetTriangles(actual, submesh);
		if (actual.Count != count) return false;
		int[] expected = new int[count];
		ArraysMeshGenerator.FillTriangles(ref expected, reference, count, firstVertex, firstSlot, endSlot, false);
		for (int i = 0; i < count; i++)
		{
			if (expected[i] != actual[i]) return false;
		}
		return true;
	}

	/// <summary>ArraysMeshGenerator.FillVerts for a region with pmaVertexColors.</summary>
	internal static Color32 FillVertsColor(Skeleton skeleton, Slot slot, Attachment attachment)
	{
		float num = skeleton.A * 255f;
		var color = new Color32(0, 0, 0, 0);
		float a, r, g, b;
		if (attachment is RegionAttachment region) { a = region.A; r = region.R; g = region.G; b = region.B; }
		else { MeshAttachment mesh = (MeshAttachment)attachment; a = mesh.A; r = mesh.R; g = mesh.G; b = mesh.B; }
		color.a = (byte)(num * slot.A * a);
		color.r = (byte)(skeleton.R * slot.R * r * (float)color.a);
		color.g = (byte)(skeleton.G * slot.G * g * (float)color.a);
		color.b = (byte)(skeleton.B * slot.B * b * (float)color.a);
		return color;
	}

	/// <summary>Key times, half-frame times, the clip ends and random times in [0, span].</summary>
	internal static List<float> SampleTimes(Animation animation, float span)
	{
		var times = new SortedSet<float>();
		float duration = animation.Duration;
		const float step = 1f / 60f;
		times.Add(0f);
		times.Add(duration);
		times.Add(span);
		if (duration > 4e-4f)
		{
			times.Add(1e-4f);
			times.Add(duration - 1e-4f);
			times.Add(duration + 1e-4f);
		times.Add(duration + 1e-3f);
		}
		for (float t = 0f; t < span; t += step * 0.5f)
		{
			times.Add(t);
		}
		var random = new System.Random(20261130);
		for (int i = 0; i < 128; i++)
		{
			times.Add((float)random.NextDouble() * span);
		}
		foreach (Timeline timeline in animation.Timelines)
		{
			float[] frames = KeyTimes(timeline);
			if (frames == null)
			{
				continue;
			}
			foreach (float frame in frames)
			{
				for (float offset = 0f; offset <= span; offset += Mathf.Max(duration, 1f))
				{
					if (frame + offset <= span)
					{
						times.Add(frame + offset);
					}
					if (duration <= 0f)
					{
						break;
					}
				}
			}
		}
		return new List<float>(times);
	}

	private static float[] KeyTimes(Timeline timeline)
	{
		switch (timeline)
		{
			case AttachmentTimeline attachment:
				return attachment.Frames;
			case ColorTimeline color:
				return Every(color.Frames, 5);
			case DeformTimeline deform:
				return deform.Frames;
			case DrawOrderTimeline drawOrder:
				return drawOrder.Frames;
			case EventTimeline eventTimeline:
				return eventTimeline.Frames;
			case RotateTimeline rotate:
				return Every(rotate.Frames, 2);
			case TranslateTimeline translate:
				return Every(translate.Frames, 3);
			default:
				return null;
		}
	}

	private static float[] Every(float[] source, int stride)
	{
		var result = new float[source.Length / stride];
		for (int i = 0; i < result.Length; i++)
		{
			result[i] = source[i * stride];
		}
		return result;
	}

	/// <summary>Every clip of a rig, non-looping up to past its end and looping over two cycles.</summary>
	internal static string RunRigSampling(Rig rig)
	{
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.DataPath);
		if (dataAsset == null)
		{
			return rig.Name + ": missing " + rig.DataPath;
		}
		SkeletonData data = dataAsset.GetSkeletonData(false);
		using (var baked = new BakedInstance(rig.PrefabPath, dataAsset, playerPath: rig.PlayerPath, skinName: rig.SkinName))
		{
			var reference = new Skeleton(data);
			reference.SetSkin(string.IsNullOrEmpty(rig.SkinName) ? data.DefaultSkin : data.FindSkin(rig.SkinName));
			string[] cache = baked.Playback.Skeleton.UpdateCacheNames();
			string[] expectedCache = reference.UpdateCacheList.Select(item => item is PathConstraint path ? path.Data.Name : item.ToString()).ToArray();
			if (!expectedCache.SequenceEqual(cache))
			{
				return rig.Name + ": update cache differs. Compact: " + string.Join(", ", cache) + "; Spine: " + string.Join(", ", expectedCache);
			}
			LiveInstance live = null;
			try
			{
				// A consumer Override follower changes the bone after Apply; only a
				// live SkeletonUtility reproduces that (the end-screen score meter).
				if (baked.Playback.GetComponentsInChildren<SpineCompactBoneOverride>(true).Length > 0)
				{
					live = new LiveInstance(dataAsset, baked.Playback);
				}
				var error = new VertexError();
				foreach (Animation animation in data.Animations)
				{
					SpineCompactPlayback playback = baked.Playback;
					foreach (bool loop in new[] { false, true })
					{
						float span = loop ? Mathf.Max(animation.Duration * 2f, 0.1f) : animation.Duration + 0.25f;
						foreach (float time in SampleTimes(animation, span))
						{
							if (live == null) SamplePose(reference, animation, playback, time, loop);
							else
							{
								live.Sample(animation, time, loop);
								SampleCompact(animation, playback, time, loop);
							}
							Skeleton expected = live != null ? live.Skeleton : reference;
							string label = string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} t={3:R}", rig.Name, animation.Name, loop ? "loop" : "once", time);
							string boneError = CompareBones(label, expected, playback.Skeleton);
							if (boneError != null) return boneError;
							string poseError = ComparePose(label, expected, playback, error);
							if (poseError != null)
							{
								return poseError;
							}
						}
					}
				}
				return error.Check(rig.Name, rig.PixelsPerUnit);
			}
			finally
			{
				live?.Dispose();
			}
		}
	}

	private static string CheckFollowerTransforms()
	{
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/EpicWow_SkeletonData.asset");
		using (var baked = new BakedInstance("Assets/SpineBaked/Batch1/EpicWow/EpicWow_Baked.prefab", dataAsset))
		{
			var legacy = new GameObject("Legacy EpicWow");
			try
			{
				var animation = legacy.AddComponent<SkeletonAnimation>();
				animation.skeletonDataAsset = dataAsset;
				animation.Initialize(true);
				var utility = legacy.AddComponent<SkeletonUtility>();
				utility.skeletonRenderer = animation;
				var root = new GameObject("Bones");
				root.transform.SetParent(legacy.transform, false);
				utility.boneRoot = root.transform;
				utility.SpawnHierarchy(SkeletonUtilityBone.Mode.Follow, true, true, true);
				var followers = legacy.GetComponentsInChildren<SkeletonUtilityBone>(true);
				var probes = new Dictionary<SkeletonUtilityBone, Transform>();
				foreach (SkeletonUtilityBone follower in followers)
				{
					var probe = new GameObject("Probe").transform;
					probe.SetParent(follower.transform, false);
					probe.localPosition = new Vector3(0f, 0f, -5f);
					probes[follower] = probe;
				}
				foreach (string clip in new[] { "Intro1", "Intro2" })
				{
				animation.state.SetAnimation(0, clip, false);
				baked.Playback.State.SetAnimation(0, clip, false);
				for (int frame = 0; frame < 120; frame++)
				{
					animation.Update(1f / 60f);
					foreach (SkeletonUtilityBone follower in followers) follower.DoUpdate();
					baked.Playback.Update(1f / 60f);
					foreach (SkeletonUtilityBone follower in followers)
					{
						Transform target = FindByName(baked.Root.transform, follower.boneName);
						if (target == null) return "EpicWow follower " + follower.boneName + ": missing baked bone";
						if ((follower.transform.position - target.position).sqrMagnitude > 1e-8f || Quaternion.Angle(follower.transform.rotation, target.rotation) > 0.01f || (follower.transform.lossyScale - target.lossyScale).sqrMagnitude > 1e-8f)
						{
							return string.Format(CultureInfo.InvariantCulture, "EpicWow follower {0} frame {1}: pos {2}/{3} rot {4}/{5} scale {6}/{7}", follower.boneName, frame, follower.transform.position, target.position, follower.transform.rotation.eulerAngles, target.rotation.eulerAngles, follower.transform.lossyScale, target.lossyScale);
						}
						Vector3 probe = probes[follower].position;
						Vector3 expectedProbe = target.TransformPoint(new Vector3(0f, 0f, -5f));
						if ((probe - expectedProbe).sqrMagnitude > 1e-8f) return "EpicWow follower " + follower.boneName + " frame " + frame + ": z -5 probe " + probe + " vs " + expectedProbe;
					}
				}
				}
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(legacy);
			}
		}
		return null;
	}

	private static Transform FindByName(Transform root, string name)
	{
		foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
		{
			if (transform.name == name) return transform;
		}
		return null;
	}

	public static string RunBatch3()
	{
		foreach (Rig rig in Batch3)
		{
			string error = RunRigSampling(rig);
			if (error != null) return error;
		}
		return null;
	}

	private static string CheckBatch3Consumers()
	{
		string[] prefabs = { "Assets/Prefab/EpisodeButtonHalloween.prefab", "Assets/Prefab/SeasonEndDialog.prefab" };
		foreach (string path in prefabs)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			if (prefab == null) return path + ": missing";
			SkeletonDataAsset barrel = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/BarrelPig_SkeletonData.asset");
			foreach (SkeletonAnimation animation in prefab.GetComponentsInChildren<SkeletonAnimation>(true))
			{
				if (animation.skeletonDataAsset == barrel) return path + ": legacy BarrelPig SkeletonAnimation remains";
			}
			if (prefab.GetComponentInChildren<SpineCompactPlayback>(true) == null) return path + ": no compact playback";
		}
		foreach (string scenePath in new[] { "Assets/Scene/Scenes/UI/CakeRaceMenu.unity", "Assets/Scene/Scenes/UI/MainMenu.unity" })
		{
			UnityEngine.SceneManagement.Scene scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
			foreach (GameObject root in scene.GetRootGameObjects())
			{
				foreach (SkeletonAnimation animation in root.GetComponentsInChildren<SkeletonAnimation>(true))
				{
					if (animation.skeletonDataAsset == AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/TV_Balloon_SkeletonData.asset")) return scenePath + ": legacy TV_Balloon remains";
				}
			}
		}
		return null;
	}

	public static string RunBatch4()
	{
		foreach (Rig rig in Batch4)
		{
			string error = RunRigSampling(rig);
			if (error != null) return error;
		}
		return null;
	}

	private static string CheckBatch4Consumers()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/InGameCakeRaceCompleteMenu.prefab");
		if (prefab == null) return "InGameCakeRaceCompleteMenu.prefab: missing";
		SkeletonDataAsset banner = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/EndScreen_Banner_SkeletonData.asset");
		foreach (SkeletonAnimation animation in prefab.GetComponentsInChildren<SkeletonAnimation>(true))
		{
			if (animation.skeletonDataAsset == banner) return "InGameCakeRaceCompleteMenu.prefab: legacy banner remains";
		}
		if (prefab.GetComponentInChildren<SpineCompactPlayback>(true) == null) return "InGameCakeRaceCompleteMenu.prefab: no playback";
		UnityEngine.SceneManagement.Scene scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scene/Scenes/UI/MainMenu.unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
		SkeletonDataAsset prize = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/Level_Up_Wheel_Prize_SkeletonData.asset");
		foreach (GameObject root in scene.GetRootGameObjects())
		{
			foreach (SkeletonAnimation animation in root.GetComponentsInChildren<SkeletonAnimation>(true))
			{
				if (animation.skeletonDataAsset == prize) return "MainMenu.unity: legacy prize remains";
			}
		}
		return null;
	}

	public static string RunBatch5()
	{
		foreach (Rig rig in Batch5)
		{
			string error = RunRigSampling(rig);
			if (error != null) return error;
		}
		string consumer = CheckBatch5Consumers();
		if (consumer != null) return consumer;
		return CheckBatch5OverrideFollower();
	}

	public static string RunBatch7Constraints()
	{
		foreach (Rig rig in Batch7Constraints)
		{
			string error = RunRigSampling(rig);
			if (error != null) return error;
		}
		return CheckBatch7ConstraintConsumers();
	}

	internal static string CompareBones(string label, Skeleton reference, SpineCompactSkeleton compact)
	{
		if (reference.Bones.Count != compact.Setup.Count)
		{
			return label + ": bone count differs";
		}
		for (int i = 0; i < reference.Bones.Count; i++)
		{
			Bone bone = reference.Bones.Items[i];
			string path = compact.Setup[i].Path;
			if (path != bone.Data.Name && !path.EndsWith("/" + bone.Data.Name, StringComparison.Ordinal)) return label + ": unexpected bone " + path + ", Spine has " + bone.Data.Name;
			string error = CompareBone(label, bone, compact, path);
			if (error != null) return error;
		}
		for (int i = 0; i < reference.IkConstraints.Count; i++)
		{
			IkConstraint ik = reference.IkConstraints.Items[i];
			compact.GetIkConstraint(i, out float mix, out int bendDirection);
			if (!BitEqual(mix, ik.Mix) || bendDirection != ik.BendDirection)
			{
				return label + ": IK " + ik + " mix or bend direction differs";
			}
		}
		return null;
	}

	private static string CompareBone(string label, Bone bone, SpineCompactSkeleton compact, string path)
	{
		if (!compact.GetBoneWorld(path, out float a, out float b, out float c, out float d, out float x, out float y,
		    out float signX, out float signY))
		{
			return label + ": compact skeleton has no bone " + path;
		}
		if (!BitEqual(a, bone.A) || !BitEqual(b, bone.B) || !BitEqual(c, bone.C) || !BitEqual(d, bone.D) || !BitEqual(x, bone.WorldX) || !BitEqual(y, bone.WorldY))
		{
			return string.Format(CultureInfo.InvariantCulture, "{0}: bone {1} compact ({2:R},{3:R},{4:R},{5:R},{6:R},{7:R}) Spine ({8:R},{9:R},{10:R},{11:R},{12:R},{13:R}) local Spine rot={14:R} scale={15:R},{16:R}", label, path, a, b, c, d, x, y, bone.A, bone.B, bone.C, bone.D, bone.WorldX, bone.WorldY, bone.Rotation, bone.ScaleX, bone.ScaleY);
		}
		if (!BitEqual(signX, bone.WorldSignX) || !BitEqual(signY, bone.WorldSignY))
		{
			return label + ": bone " + path + " world signs differ";
		}
		return null;
	}

	private static string CheckBatch7ConstraintConsumers()
	{
		SkeletonDataAsset[] data =
		{
			AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/RoadHogs_SkeletonData.asset"),
			AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/GroundHogDay_SkeletonData.asset"),
		};
		string[] prefabs = { "Assets/Prefab/EpisodeButtonRace.prefab", "Assets/Prefab/EpisodeButtonJungle.prefab" };
		for (int i = 0; i < prefabs.Length; i++)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabs[i]);
			if (prefab == null) return prefabs[i] + ": missing";
			Transform owner = prefab.transform.Find("EpisodeAnimation");
			if (owner == null) return prefabs[i] + ": no EpisodeAnimation";
			SpineCompactPlayback playback = owner.GetComponent<SpineCompactPlayback>();
			if (playback == null || playback.Clip == null) return prefabs[i] + ": EpisodeAnimation has no compact clip";
			if (!playback.Clip.name.StartsWith((i == 0 ? "RoadHogs_" : "GroundHogDay_"), StringComparison.Ordinal)) return prefabs[i] + ": EpisodeAnimation plays " + playback.Clip.name;
			foreach (SkeletonAnimation animation in prefab.GetComponentsInChildren<SkeletonAnimation>(true))
			{
				if (animation.skeletonDataAsset == data[i]) return prefabs[i] + ": legacy " + data[i].name + " SkeletonAnimation remains";
			}
		}
		return null;
	}

	public static string RunBatch8Ik()
	{
		foreach (Rig rig in Batch8Ik)
		{
			string error = RunRigSampling(rig);
			if (error != null) return error;
		}
		return null;
	}

	public static string RunBatch8Crates()
	{
		foreach (Rig rig in Batch8Crates.Concat(CrateRigs()))
		{
			string error = RunRigSampling(rig);
			if (error != null) return error;
		}
		return CheckBatch8Consumers() ?? CheckCrateSkinSwitch();
	}

	private static string CheckBatch8Consumers()
	{
		const string hornClip = "Assets/SpineBaked/Batch8/EndScreen_Horn/Clips/EndScreen_Horn_Baked_Compact.bytes";
		const string mainMenu = "Assets/Scene/Scenes/UI/MainMenu.unity";
		if (!AssetDatabase.GetDependencies(mainMenu).Contains(hornClip)) return mainMenu + " has no compact horn clip.";

		CakeRaceComplete finish = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/InGameCakeRaceCompleteMenu.prefab")
			.GetComponent<CakeRaceComplete>();
		using (var serialized = new SerializedObject(finish))
		{
			SerializedProperty horns = serialized.FindProperty("compactHornAnimations");
			if (horns.arraySize != 6) return finish.name + " does not have all six compact horns.";
			for (int i = 0; i < horns.arraySize; i++)
			{
				var player = horns.GetArrayElementAtIndex(i).objectReferenceValue as SpineCompactPlayback;
				if (player == null || player.name != "HornAnimation" + (i + 1) || AssetDatabase.GetAssetPath(player.Clip) != hornClip)
				{
					return finish.name + " has a wrong player in compact horn slot " + i + ".";
				}
			}
		}

		foreach (string name in new[] { "SeasonEndDialog", "UnlockLootCrateSlot", "NoFreeSlotsPopup" })
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/" + name + ".prefab");
			Component dialog = name == "SeasonEndDialog"
				? prefab.GetComponentInChildren<LeaderboardSeasonEndDialog>(true)
				: prefab.GetComponentInChildren<UnlockLootCrateSlotDialog>(true);
			using var serialized = new SerializedObject(dialog);
			SerializedProperty field = name == "SeasonEndDialog" ? serialized.FindProperty("lootCrate") : serialized.FindProperty("skeletonAnimation");
			if (!(field.objectReferenceValue is SpineCompactPlayback player) || player.GetComponent<SpineCompactLootCrate>() == null)
			{
				return name + " is missing its compact crate player.";
			}
		}
		return null;
	}

	public static string CheckCrateSkinSwitch()
	{
		Rig[] rigs = CrateRigs().ToArray();
		Rig rig = rigs[0];
		SkeletonDataAsset asset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.DataPath);
		SkeletonData data = asset.GetSkeletonData(false);
		using var baked = new BakedInstance(rig.PrefabPath, asset, playerPath: rig.PlayerPath, skinName: rig.SkinName);
		Animation open = data.FindAnimation("Open_6items");
		List<float> times = SampleTimes(open, open.Duration);
		var error = new VertexError();
		foreach (Rig from in rigs)
		{
			foreach (Rig to in rigs)
			{
				if (from == to) continue;
				var reference = new Skeleton(data);
				reference.SetSkin(from.SkinName);
				baked.Playback.InitialSkinName = from.SkinName;
				baked.Playback.Initialize(true);
				SpineCompactSkeleton compact = baked.Playback.Skeleton;
				SpineCompactClipData clip = baked.Playback.State.Data.FindAnimation(open.Name);
				float last = -1f;
				foreach (float time in times)
				{
					open.Apply(reference, last, time, false, null);
					reference.UpdateWorldTransform();
					compact.Apply(clip, last, time, false, null, 1f);
					compact.UpdateTransforms();
					reference.SetSkin(to.SkinName);
					compact.SetSkin(to.SkinName);
					baked.Playback.LateUpdate();
					string label = from.SkinName + " to " + to.SkinName + " at " + time.ToString("R", CultureInfo.InvariantCulture);
					string mismatch = ComparePose(label, reference, baked.Playback, error, exactVertices: true);
					if (mismatch != null) return mismatch;
					reference.SetSkin(from.SkinName);
					compact.SetSkin(from.SkinName);
					last = time;
				}
				reference.SetSlotsToSetupPose();
				compact.SetSlotsToSetupPose();
				baked.Playback.LateUpdate();
				string setupMismatch = ComparePose(from.SkinName + " slots setup", reference, baked.Playback, error, exactVertices: true);
				if (setupMismatch != null) return setupMismatch;
			}
		}
		return error.Check("crate skin switches", rig.PixelsPerUnit);
	}

	/// <summary>Invoked by the Play Mode smoke test after it reaches the real Workshop scene.</summary>
	public static string CheckWorkshopScene()
	{
		Scene scene = SceneManager.GetActiveScene();
		if (scene.name != "Workshop") return "Workshop scene parity requires the loaded Workshop.";
		SpineCompactPlayback[] players = scene.GetRootGameObjects()
			.SelectMany(root => root.GetComponentsInChildren<SpineCompactPlayback>(true)).ToArray();
		foreach (Rig rig in new[] { Batch8Ik[0], Batch8Ik[2] })
		{
			SpineCompactPlayback player = players.SingleOrDefault(candidate => candidate.Clip != null &&
				candidate.Clip.name == rig.Name + "_Baked_Compact");
			if (player == null) return "Workshop has no " + rig.Name + " scene player.";
			SkeletonDataAsset data = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.DataPath);
			Transform parent = player.transform.parent;
			Quaternion originalRotation = parent.rotation;
			MeshRenderer renderer = player.GetComponent<MeshRenderer>();
			bool rendererWasEnabled = renderer.enabled;
			try
			{
				parent.rotation = Quaternion.Euler(11f, -17f, 39f) * originalRotation;
				// The curtain is hidden until crafting starts, but its sampled mesh is still testable.
				renderer.enabled = true;
				player.Initialize(true);
				using var live = new LiveInstance(data, player);
				live.Root.transform.SetParent(parent, false);
				live.Root.transform.localPosition = player.transform.localPosition;
				live.Root.transform.localRotation = player.transform.localRotation;
				live.Root.transform.localScale = player.transform.localScale;
				var sockets = player.Skeleton.Setup.Where(bone => !bone.InheritRotation).ToArray();
				if (sockets.Length == 0) return rig.Name + " has no non-inheriting socket bones.";
				Animation animation = data.GetSkeletonData(false).Animations.Items[0];
				var geometry = new VertexError();
				foreach (float fraction in new[] { 0f, 0.25f, 0.75f })
				{
					float time = fraction * animation.Duration;
					live.Sample(animation, time, false);
					SampleCompact(animation, player, time, false);
					string label = "Workshop " + rig.Name + " at " + time.ToString("R", CultureInfo.InvariantCulture);
					string error = CompareBones(label, live.Skeleton, player.Skeleton) ?? ComparePose(label, live.Skeleton, player, geometry);
					if (error != null) return error;
					foreach (SpineCompactBoneSetup socket in sockets)
					{
						Transform actual = player.transform.Find(socket.Path);
						SkeletonUtilityBone expected = live.Utility.utilityBones.First(bone => bone.boneName == actual.name);
					float positionError = (actual.position - expected.transform.position).sqrMagnitude;
					float rotationDot = Mathf.Abs(Quaternion.Dot(actual.rotation, expected.transform.rotation));
					if (positionError > 1e-8f || rotationDot < 0.999999f)
						{
						return $"{label}: socket {socket.Path} differs under a rotated parent (position squared {positionError:R}, rotation dot {rotationDot:R}).";
						}
					}
				}
				string vertexError = geometry.Check("Workshop " + rig.Name, rig.PixelsPerUnit);
				if (vertexError != null) return vertexError;
			}
			finally
			{
				parent.rotation = originalRotation;
				renderer.enabled = rendererWasEnabled;
				player.Initialize(true);
			}
		}
		return null;
	}

	public static string RunBatch7()
	{
		foreach (Rig rig in Batch7)
		{
			string error = RunRigSampling(rig);
			if (error != null) return error;
		}
		return CheckBatch7Consumers();
	}

	private static string CheckBatch7Consumers()
	{
		const string path = "Assets/Prefab/InGameFlightMenu.prefab";
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
		if (prefab == null) return path + ": missing";
		Transform owner = prefab.transform.Find("CakeRaceHUD/CakeRaceTimeCounter/TimeBomb");
		if (owner == null) return path + ": no CakeRaceHUD/CakeRaceTimeCounter/TimeBomb";
		SpineCompactPlayback bomb = owner.GetComponent<SpineCompactPlayback>();
		if (bomb == null || bomb.Clip == null || !bomb.Clip.name.StartsWith("Bomb_", StringComparison.Ordinal)) return path + ": TimeBomb is not the Bomb player";
		CakeRaceHUD hud = prefab.GetComponentInChildren<CakeRaceHUD>(true);
		if (hud == null) return path + ": no CakeRaceHUD";
		SerializedObject serialized = new SerializedObject(hud);
		SerializedProperty bombField = serialized.FindProperty("timeBombAnimation");
		if (bombField == null || bombField.objectReferenceValue != bomb) return path + ": CakeRaceHUD.timeBombAnimation is not the Bomb player";
		SerializedProperty barField = serialized.FindProperty("cakeBarAnimation");
		if (barField == null || barField.objectReferenceValue == null) return path + ": CakeRaceHUD.cakeBarAnimation is empty";
		SpineCompactPlayback bar = barField.objectReferenceValue as SpineCompactPlayback;
		if (bar == null || bar.Clip == null || !bar.Clip.name.StartsWith("CakeBar_", StringComparison.Ordinal)) return path + ": cakeBarAnimation is not the CakeBar player";
		SkeletonDataAsset bombData = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/Bomb_SkeletonData.asset");
		foreach (SkeletonAnimation animation in prefab.GetComponentsInChildren<SkeletonAnimation>(true))
		{
			if (animation.skeletonDataAsset == bombData) return path + ": legacy Bomb SkeletonAnimation remains";
		}
		return null;
	}

	public static string RunBatch6()
	{
		foreach (Rig rig in Batch6)
		{
			string error = RunRigSampling(rig);
			if (error != null) return error;
		}
		return CheckBatch6Consumers();
	}

	/// <summary>
	/// Batch 6 in the real prefabs: ten cake meters in the flight menu, the
	/// night selector's one player and the daily card's one player. The cake
	/// meters are addressed by name because CakeRaceMeter finds its own
	/// Cakes/Cake0..4 children at runtime.
	/// </summary>
	private static string CheckBatch6Consumers()
	{
		const string flight = "Assets/Prefab/InGameFlightMenu.prefab";
		GameObject flightPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(flight);
		if (flightPrefab == null) return flight + ": missing";
		SkeletonDataAsset cake = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/Cake_SkeletonData.asset");
		int cakes = 0;
		foreach (SpineCompactPlayback playback in flightPrefab.GetComponentsInChildren<SpineCompactPlayback>(true))
		{
			if (playback.Clip == null || !playback.Clip.name.StartsWith("Cake_", StringComparison.Ordinal)) continue;
			cakes++;
		}
		if (cakes != 10) return flight + ": expected 10 Cake players, found " + cakes;
		foreach (SkeletonAnimation animation in flightPrefab.GetComponentsInChildren<SkeletonAnimation>(true))
		{
			if (animation.skeletonDataAsset == cake) return flight + ": legacy Cake SkeletonAnimation remains";
		}

		const string night = "Assets/Prefab/EpisodeButtonNight.prefab";
		GameObject nightPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(night);
		if (nightPrefab == null) return night + ": missing";
		Transform nightPlayer = nightPrefab.transform.Find("EpisodeAnimation");
		if (nightPlayer == null) return night + ": no EpisodeAnimation";
		SpineCompactPlayback nightPlayback = nightPlayer.GetComponent<SpineCompactPlayback>();
		if (nightPlayback == null || nightPlayback.Clip == null || !nightPlayback.Clip.name.StartsWith("FlightInTheNight_", StringComparison.Ordinal)) return night + ": EpisodeAnimation is not the FlightInTheNight player";
		SkeletonDataAsset flightData = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/FlightInTheNight_SkeletonData.asset");
		foreach (SkeletonAnimation animation in nightPrefab.GetComponentsInChildren<SkeletonAnimation>(true))
		{
			if (animation.skeletonDataAsset == flightData) return night + ": legacy FlightInTheNight SkeletonAnimation remains";
		}

		SkeletonDataAsset loot = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/Hidden_Loot_SkeletonData.asset");
		foreach (string path in new[] { "Assets/Prefab/EpisodeLootCrate.prefab", "Assets/Prefab/InGamePauseMenu.prefab" })
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			if (prefab == null) return path + ": missing";
			SpineCompactPlayback playback = null;
			foreach (SpineCompactPlayback candidate in prefab.GetComponentsInChildren<SpineCompactPlayback>(true))
			{
				if (candidate.Clip != null && candidate.Clip.name.StartsWith("Hidden_Loot_", StringComparison.Ordinal))
				{
					if (playback != null) return path + ": more than one Hidden_Loot player";
					playback = candidate;
				}
			}
			if (playback == null) return path + ": no Hidden_Loot player";
			if (playback.gameObject.name != "PigAnimation") return path + ": Hidden_Loot player is " + playback.gameObject.name + ", not PigAnimation";
			foreach (SkeletonAnimation animation in prefab.GetComponentsInChildren<SkeletonAnimation>(true))
			{
				if (animation.skeletonDataAsset == loot) return path + ": legacy Hidden_Loot SkeletonAnimation remains";
			}
			foreach (DailyChallengeButton button in prefab.GetComponentsInChildren<DailyChallengeButton>(true))
			{
				SerializedProperty anim = new SerializedObject(button).FindProperty("anim");
				if (anim == null || anim.objectReferenceValue != playback) return path + ": DailyChallengeButton.anim is not the PigAnimation player";
			}
		}
		return null;
	}

	/// <summary>
	/// The real cake-race end screen: one player on each original skeleton
	/// GameObject, each wired to its own CakeRaceComplete field, with the banner
	/// player of batch 4 left exactly as it was.
	/// </summary>
	private static string CheckBatch5Consumers()
	{
		const string path = "Assets/Prefab/InGameCakeRaceCompleteMenu.prefab";
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
		if (prefab == null) return path + ": missing";
		CakeRaceComplete complete = prefab.GetComponentInChildren<CakeRaceComplete>(true);
		if (complete == null) return path + ": no CakeRaceComplete";
		var serialized = new SerializedObject(complete);
		string[] players = { "JudgePig", "ScoreBar", "CompletedBanner" };
		var playbacks = new SpineCompactPlayback[players.Length];
		for (int i = 0; i < players.Length; i++)
		{
			Transform owner = prefab.transform.Find(players[i]);
			if (owner == null) return path + ": missing player GameObject " + players[i];
			playbacks[i] = owner.GetComponent<SpineCompactPlayback>();
			if (playbacks[i] == null) return path + ": " + players[i] + " has no SpineCompactPlayback";
			if (playbacks[i].Clip == null) return path + ": " + players[i] + " has no clip";
		}
		if (playbacks[0] == playbacks[1] || playbacks[0] == playbacks[2] || playbacks[1] == playbacks[2])
		{
			return path + ": the three rigs must keep three distinct players";
		}
		if (!playbacks[0].Clip.name.StartsWith("Judge_Pig_", StringComparison.Ordinal)) return path + ": JudgePig plays " + playbacks[0].Clip.name;
		if (!playbacks[1].Clip.name.StartsWith("EndScreen_Score_", StringComparison.Ordinal)) return path + ": ScoreBar plays " + playbacks[1].Clip.name;
		if (!playbacks[2].Clip.name.StartsWith("EndScreen_Banner_", StringComparison.Ordinal)) return path + ": CompletedBanner plays " + playbacks[2].Clip.name;
		for (int i = 0; i < players.Length; i++)
		{
			SerializedProperty property = i == 0 ? serialized.FindProperty("judgeAnimation")
				: i == 1 ? serialized.FindProperty("scoreAnimation")
				: serialized.FindProperty("bannerAnimation");
			if (property == null) return path + ": CakeRaceComplete animation field " + i + " is not serialized";
			if (property.objectReferenceValue != playbacks[i]) return path + ": CakeRaceComplete field " + i + " is not " + players[i];
		}
		SkeletonDataAsset judge = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/Judge_Pig_SkeletonData.asset");
		SkeletonDataAsset score = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/EndScreen_Score_SkeletonData.asset");
		SkeletonDataAsset banner = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/EndScreen_Banner_SkeletonData.asset");
		foreach (SkeletonAnimation animation in prefab.GetComponentsInChildren<SkeletonAnimation>(true))
		{
			if (animation.skeletonDataAsset == judge) return path + ": legacy Judge_Pig SkeletonAnimation remains";
			if (animation.skeletonDataAsset == score) return path + ": legacy EndScreen_Score SkeletonAnimation remains";
			if (animation.skeletonDataAsset == banner) return path + ": legacy EndScreen_Banner SkeletonAnimation remains";
		}
		return null;
	}

	/// <summary>
	/// Drives EndScreen_Score's BN_MeterFill_Center the way the score meter does:
	/// the game moves the Override follower's Transform, not the bone. Every
	/// frame, the live SkeletonUtilityBone and the baked player must land on the
	/// same bone values and the same mesh vertices.
	/// </summary>
	private static string CheckBatch5OverrideFollower()
	{
		Rig rig = Batch5[3];
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.DataPath);
		if (dataAsset == null) return rig.Name + ": missing " + rig.DataPath;
		SkeletonData data = dataAsset.GetSkeletonData(false);
		Animation animation = data.FindAnimation("Intro_ScoreTally_RightBounce");
		if (animation == null) return rig.Name + ": missing Intro_ScoreTally_RightBounce";
		using (var baked = new BakedInstance(rig.PrefabPath, dataAsset, playerPath: rig.PlayerPath))
		using (var live = new LiveInstance(dataAsset, baked.Playback))
		{
			const string boneName = "BN_MeterFill_Center";
			Transform driver = live.OverrideDriver(boneName);
			if (driver == null) return rig.Name + ": the live rig has no Override driver for " + boneName;
			Transform bakedBone = FindByName(baked.Root.transform, boneName);
			if (bakedBone == null) return rig.Name + ": the baked player has no " + boneName;
			SkeletonUtilityBone follower = null;
			foreach (SkeletonUtilityBone candidate in live.Utility.utilityBones)
			{
				if (candidate.mode == SkeletonUtilityBone.Mode.Follow && candidate.boneName == boneName)
				{
					follower = candidate;
					break;
				}
			}
			if (follower == null) return rig.Name + ": the live rig has no follower for " + boneName;
			SpineCompactBoneOverride over = bakedBone.GetComponent<SpineCompactBoneOverride>();
			if (over == null || over.Source == null) return rig.Name + ": " + boneName + " has no baked Override data";
			baked.Playback.State.SetAnimation(0, animation.Name, false);
			live.Animation.state.SetAnimation(0, animation.Name, false);
			var error = new VertexError();
			Vector3 authored = over.Source.localPosition;
			for (int frame = 0; frame <= 240; frame++)
			{
				float t = frame / 240f;
				float x = Mathf.Lerp(-1.2f, 1.2f, t);
				if (frame > 120) x = Mathf.Lerp(1.2f, -0.4f, (frame - 120) / 120f);
				over.Source.localPosition = new Vector3(x, authored.y, authored.z);
				driver.localPosition = over.Source.localPosition;
				baked.Playback.Update(1f / 60f);
				baked.Playback.LateUpdate();
				live.Animation.Update(1f / 60f);
				if ((follower.transform.localPosition - bakedBone.localPosition).sqrMagnitude > 1e-8f)
				{
					return string.Format(CultureInfo.InvariantCulture, "{0} frame {1}: bone position {2}/{3}", boneName, frame, bakedBone.localPosition, follower.transform.localPosition);
				}
				if (Quaternion.Angle(follower.transform.localRotation, bakedBone.localRotation) > 0.01f)
				{
					return string.Format(CultureInfo.InvariantCulture, "{0} frame {1}: bone rotation {2}/{3}", boneName, frame, bakedBone.localRotation.eulerAngles, follower.transform.localRotation.eulerAngles);
				}
				Vector3 expectedScale = follower.transform.localScale;
				Vector3 bakedScale = bakedBone.localScale;
				if (Mathf.Abs(expectedScale.x - bakedScale.x) > 1e-5f || Mathf.Abs(expectedScale.y - bakedScale.y) > 1e-5f || Mathf.Abs(expectedScale.z - bakedScale.z) > 1e-5f)
				{
					return string.Format(CultureInfo.InvariantCulture, "{0} frame {1}: bone scale {2}/{3}", boneName, frame, bakedScale, expectedScale);
				}
				string poseError = ComparePose("Override " + boneName + " frame " + frame, live.Skeleton, baked.Playback, error);
				if (poseError != null) return poseError;
			}
			return error.Check(rig.Name + " override", rig.PixelsPerUnit);
		}
	}

	private static string CheckBatchSetup()
	{
		foreach (Rig rig in Batch1)
		{
			string error = CheckRigSetup(rig);
			if (error != null) return error;
		}
		foreach (Rig rig in Batch2)
		{
			string error = CheckRigSetup(rig);
			if (error != null) return error;
		}
		foreach (Rig rig in Batch3)
		{
			string error = CheckRigSetup(rig);
			if (error != null) return error;
		}
		foreach (Rig rig in Batch4)
		{
			string error = CheckRigSetup(rig);
			if (error != null) return error;
		}
		foreach (Rig rig in Batch5)
		{
			string error = CheckRigSetup(rig);
			if (error != null) return error;
		}
		return null;
	}

	private static string CheckRigSetup(Rig rig)
	{
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.DataPath);
		if (dataAsset == null) return rig.Name + ": missing " + rig.DataPath;
		SkeletonData data = dataAsset.GetSkeletonData(false);
		using (var baked = new BakedInstance(rig.PrefabPath, dataAsset, playerPath: rig.PlayerPath))
		{
			foreach (BoneData bone in data.Bones)
			{
				SpineCompactBoneSetup setup = null;
				foreach (SpineCompactBoneSetup candidate in baked.Playback.Skeleton.Setup)
				{
					if (candidate.Path == bone.Name || candidate.Path.EndsWith("/" + bone.Name, StringComparison.Ordinal))
					{
						setup = candidate;
						break;
					}
				}
				if (setup == null) return rig.Name + ": no baked setup for bone " + bone.Name;
				if (setup.Position.x != bone.X || setup.Position.y != bone.Y || setup.Rotation != bone.Rotation || setup.Scale.x != bone.ScaleX || setup.Scale.y != bone.ScaleY || setup.InheritRotation != bone.InheritRotation || setup.InheritScale != bone.InheritScale || setup.ShearX != bone.ShearX || setup.ShearY != bone.ShearY)
				{
					return rig.Name + " " + bone.Name + ": baked setup " + setup.Position + " " + setup.Rotation + " " + setup.Scale + ", Spine " + bone.X + "," + bone.Y + " " + bone.Rotation + " " + bone.ScaleX + "," + bone.ScaleY;
				}
				SpineCompactSpecialBone marker = baked.Root.GetComponentsInChildren<SpineCompactSpecialBone>(true).FirstOrDefault(m => m.name == bone.Name);
				if (marker != null && (marker.InheritRotation != bone.InheritRotation || marker.InheritScale != bone.InheritScale))
				{
					return rig.Name + " " + bone.Name + ": inherit flags differ";
				}
			}
		}
		return null;
	}

	public static string RunBatch2()
	{
		foreach (Rig rig in Batch2)
		{
			string error = RunRigSampling(rig);
			if (error != null) return error;
		}
		return null;
	}

	private static string CheckBatch2Consumers()
	{
		string[] prefabs =
		{
			"Assets/Prefab/EpisodeButtonFODSandbox.prefab",
			"Assets/Prefab/EpisodeButtonSkullSandbox.prefab",
			"Assets/Prefab/EpisodeButtonLPASandbox.prefab",
			"Assets/Prefab/EpisodeButtonForest.prefab",
		};
		foreach (string path in prefabs)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			if (prefab == null) return path + ": missing";
			if (prefab.GetComponentInChildren<SkeletonAnimation>(true) != null) return path + ": legacy SkeletonAnimation remains";
			SpineCompactPlayback playback = prefab.GetComponentInChildren<SpineCompactPlayback>(true);
			if (playback == null) return path + ": no compact playback";
			if (playback.transform.name != "EpisodeAnimation") return path + ": playback is on " + playback.transform.name;
		}
		return null;
	}

	public static string RunElPorkado()
	{
		string error = RunRigSampling(ElPorkado);
		if (error != null)
		{
			return error;
		}
		return CheckColorSteps();
	}

	public static string RunBatch1()
	{
		foreach (Rig rig in Batch1)
		{
			string error = RunRigSampling(rig);
			if (error != null)
			{
				return error;
			}
		}
		return null;
	}

	/// <summary>The ElPorkado shock flash steps exactly where Spine steps.</summary>
	private static string CheckColorSteps()
	{
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(ElPorkado.DataPath);
		SkeletonData data = dataAsset.GetSkeletonData(false);
		Animation animation = data.FindAnimation("ElPorkado_Idle");
		using (var baked = new BakedInstance(ElPorkado.PrefabPath, dataAsset, playerPath: ElPorkado.PlayerPath))
		{
			var reference = new Skeleton(data);
			reference.SetSkin(data.DefaultSkin);
			int transitions = 0;
			var error = new VertexError();
			foreach (Timeline timeline in animation.Timelines)
			{
				if (!(timeline is ColorTimeline color))
				{
					continue;
				}
				for (int i = 0; i < color.FrameCount - 1; i++)
				{
					if (color.GetCurveType(i) != 1f)
					{
						continue;
					}
					float time = color.Frames[(i + 1) * 5];
					foreach (float probe in new[] { time - SpineBakeAcceptance.StepProbe, time, time + SpineBakeAcceptance.StepProbe })
					{
						SamplePose(reference, animation, baked.Playback, probe, true);
						string poseError = ComparePose(string.Format(CultureInfo.InvariantCulture, "ElPorkado colour step t={0:R}", probe), reference, baked.Playback, error);
						if (poseError != null)
						{
							return poseError;
						}
					}
					transitions++;
				}
			}
			if (transitions == 0)
			{
				return "ElPorkado: no stepped colour transition was found";
			}
			Debug.Log("Spine bake parity colour steps: " + transitions + " stepped transitions");
			return null;
		}
	}

	// ------------------------------------------------------------------
	// The wheel: bit-exact follower bones against a live SkeletonUtility.

	public static string RunWheel()
	{
		const string dataPath = "Assets/ScriptableObject/Wheel_Parent_SkeletonData.asset";
		const string prefabPath = "Assets/SpineBaked/Wheel_Parent/LootWheel_Baked.prefab";
		const string manifestPath = "Assets/SpineBaked/Wheel_Parent/Wheel_Parent_BakeManifest.json";
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(dataPath);
		TextAsset manifestAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(manifestPath);
		if (dataAsset == null || manifestAsset == null)
		{
			return "Wheel: missing asset " + dataPath + " or " + manifestPath;
		}
		WheelManifest manifest = JsonUtility.FromJson<WheelManifest>(manifestAsset.text);
		SkeletonData data = dataAsset.GetSkeletonData(false);
		using (var baked = new BakedInstance(prefabPath, dataAsset))
		{
			GameObject instance = baked.Root;
			foreach (SkeletonUtilityBone staleFollower in instance.GetComponentsInChildren<SkeletonUtilityBone>(true))
			{
				UnityEngine.Object.DestroyImmediate(staleFollower);
			}
			foreach (SkeletonUtility staleUtility in instance.GetComponentsInChildren<SkeletonUtility>(true))
			{
				UnityEngine.Object.DestroyImmediate(staleUtility);
			}
			SpineCompactPlayback playback = baked.Playback;
			if (playback.Skeleton.Renderers.Count != 1)
			{
				return "Wheel: expected one baked renderer, found " + playback.Skeleton.Renderers.Count;
			}
			var reference = new Skeleton(data);
			reference.SetSkin(data.DefaultSkin);
			var error = new VertexError();
			foreach (string animationName in new[] { "PopUp", "Shake" })
			{
				Animation animation = data.FindAnimation(animationName);
				if (animation == null)
				{
					return "Wheel: missing " + animationName;
				}
				foreach (float time in SampleTimes(animation, animation.Duration + 0.25f))
				{
					SamplePose(reference, animation, playback, time, false);
					string poseError = ComparePose(string.Format(CultureInfo.InvariantCulture, "Wheel {0} t={1:R}", animationName, time), reference, playback, error);
					if (poseError != null)
					{
						return poseError;
					}
				}
			}
			string vertexError = error.Check("Wheel", SpineBakeAcceptance.WheelPixelsPerUnit);
			if (vertexError != null)
			{
				return vertexError;
			}
			string manifestError = CheckWheelManifest(instance, manifest);
			if (manifestError != null)
			{
				return manifestError;
			}
			return CheckLiveFollowers(instance, dataAsset, playback);
		}
	}

	private static string CheckLiveFollowers(GameObject bakedRoot, SkeletonDataAsset dataAsset, SpineCompactPlayback playback)
	{
		GameObject liveRoot = new GameObject("SpineBakeLiveFollower");
		try
		{
			var animation = liveRoot.AddComponent<SkeletonAnimation>();
			animation.skeletonDataAsset = dataAsset;
			animation.Initialize(false);
			if (animation.skeleton == null || animation.state == null)
			{
				return "Wheel: could not initialise the live SkeletonAnimation";
			}
			var utility = liveRoot.AddComponent<SkeletonUtility>();
			utility.skeletonRenderer = animation;
			utility.skeletonAnimation = animation;
			var rootFollower = new GameObject("root");
			rootFollower.transform.SetParent(liveRoot.transform, false);
			var rootBone = rootFollower.AddComponent<SkeletonUtilityBone>();
			ConfigureLiveFollower(rootBone, utility, animation.skeleton, "root");
			var shakeFollower = new GameObject("BN_Shake");
			shakeFollower.transform.SetParent(rootFollower.transform, false);
			var shakeBone = shakeFollower.AddComponent<SkeletonUtilityBone>();
			ConfigureLiveFollower(shakeBone, utility, animation.skeleton, "BN_Shake");
			Transform bakedRootFollower = bakedRoot.transform.Find("SkeletonUtility-Root/root");
			Transform bakedShakeFollower = bakedRoot.transform.Find("SkeletonUtility-Root/root/BN_Shake");
			if (bakedRootFollower == null || bakedShakeFollower == null)
			{
				return "Wheel: missing baked follower transforms";
			}
			Action step = () =>
			{
				animation.Update(1f / 60f);
				rootBone.DoUpdate();
				shakeBone.DoUpdate();
				playback.Update(1f / 60f);
			};
			Func<string, string> compare = label => CompareLiveFollower(label, animation.state.GetCurrent(0) != null ? animation.state.GetCurrent(0).Time : 0f, rootFollower.transform, shakeFollower.transform, bakedRootFollower, bakedShakeFollower);
			// Each clip from the setup pose, as TextDialog starts PopUp.
			foreach (string name in new[] { "PopUp", "Shake" })
			{
				animation.skeleton.SetToSetupPose();
				animation.state.ClearTracks();
				animation.state.SetAnimation(0, name, false);
				animation.Update(0f);
				rootBone.DoUpdate();
				shakeBone.DoUpdate();
				playback.Skeleton.SetToSetupPose();
				playback.State.ClearTracks();
				playback.State.SetAnimation(0, name, false);
				playback.Update(0f);
				string error = compare(name);
				for (int i = 1; error == null && i <= Mathf.CeilToInt(dataAsset.GetSkeletonData(false).FindAnimation(name).Duration * 60f) + 2; i++)
				{
					step();
					error = compare(name);
				}
				if (error != null)
				{
					return error;
				}
			}
			// LootWheel queues Shake on a running PopUp with the 0.2 s default mix.
			foreach (int startFrame in new[] { 10, 15, 20, 25, 35, 45, 90 })
			{
				animation.skeleton.SetToSetupPose();
				animation.state.ClearTracks();
				animation.state.SetAnimation(0, "PopUp", false);
				animation.Update(0f);
				rootBone.DoUpdate();
				shakeBone.DoUpdate();
				playback.Skeleton.SetToSetupPose();
				playback.State.ClearTracks();
				playback.State.SetAnimation(0, "PopUp", false);
				playback.Update(0f);
				for (int i = 0; i < startFrame; i++)
				{
					step();
				}
				animation.state.AddAnimation(0, "Shake", false, 0f);
				playback.State.AddAnimation(0, "Shake", false, 0f);
				for (int i = 0; i < 60; i++)
				{
					step();
					string error = compare("mix@frame " + startFrame);
					if (error != null)
					{
						return error;
					}
				}
			}
			return null;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(liveRoot);
		}
	}

	private static void ConfigureLiveFollower(SkeletonUtilityBone follower, SkeletonUtility utility, Skeleton skeleton, string boneName)
	{
		follower.skeletonUtility = utility;
		follower.boneName = boneName;
		follower.mode = SkeletonUtilityBone.Mode.Follow;
		follower.position = true;
		follower.rotation = true;
		follower.scale = true;
		follower.valid = true;
		follower.Reset();
		follower.bone = skeleton.FindBone(boneName);
	}

	private static string CompareLiveFollower(string animationName, float time, Transform root, Transform shake, Transform bakedRoot, Transform bakedShake)
	{
		if (!BitEqual(root.localPosition, bakedRoot.localPosition)
			|| !BitEqual(root.localRotation, bakedRoot.localRotation)
			|| !BitEqual(root.localScale, bakedRoot.localScale)
			|| !BitEqual(shake.localPosition, bakedShake.localPosition)
			|| !BitEqual(shake.localRotation, bakedShake.localRotation)
			|| !BitEqual(shake.localScale, bakedShake.localScale))
		{
			return string.Format(CultureInfo.InvariantCulture,
				"Wheel: live follower differs at {0} t={1:R}; root.pos live={2:R},{3:R} baked={4:R},{5:R}; shake.pos live={6:R},{7:R} baked={8:R},{9:R}; root.scale live={10:R},{11:R} baked={12:R},{13:R}",
				animationName, time,
				root.localPosition.x, root.localPosition.y, bakedRoot.localPosition.x, bakedRoot.localPosition.y,
				shake.localPosition.x, shake.localPosition.y, bakedShake.localPosition.x, bakedShake.localPosition.y,
				root.localScale.x, root.localScale.y, bakedRoot.localScale.x, bakedRoot.localScale.y);
		}
		return null;
	}

	internal static bool BitEqual(Vector3 left, Vector3 right)
	{
		return BitEqual(left.x, right.x) && BitEqual(left.y, right.y) && BitEqual(left.z, right.z);
	}

	internal static bool BitEqual(Quaternion left, Quaternion right)
	{
		return BitEqual(left.x, right.x) && BitEqual(left.y, right.y) && BitEqual(left.z, right.z) && BitEqual(left.w, right.w);
	}

	internal static bool BitEqual(float left, float right)
	{
		return BitConverter.SingleToInt32Bits(left) == BitConverter.SingleToInt32Bits(right);
	}

	// ------------------------------------------------------------------
	// Timeline semantics that no batch 1 rig exercises.

	/// <summary>
	/// The authored Unlock/Unlock2 events of CakeRace_MenuButton, packed and
	/// played through the compact AnimationState, fire on the same frames as
	/// a live SkeletonAnimation; a loop seam crossed in one step fires the
	/// tail and the head once each.
	/// </summary>
	public static string RunEvents()
	{
		const string dataPath = "Assets/ScriptableObject/CakeRace_MenuButton_SkeletonData.asset";
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(dataPath);
		if (dataAsset == null)
		{
			return "Events: missing " + dataPath;
		}
		SkeletonData data = dataAsset.GetSkeletonData(false);
		foreach (string animationName in new[] { "Unlock", "Unlock2" })
		{
			Animation animation = data.FindAnimation(animationName);
			var records = new List<SpineCompactEvent>();
			foreach (Timeline timeline in animation.Timelines)
			{
				if (timeline is EventTimeline eventTimeline)
				{
					foreach (SpineEvent e in eventTimeline.Events)
					{
						records.Add(new SpineCompactEvent { Time = e.Time, Name = e.Data.Name, Int = e.Int, Float = e.Float, String = e.String });
					}
				}
			}
			if (records.Count == 0)
			{
				return "Events: " + animationName + " has no authored events";
			}
			var live = new GameObject("SpineBakeEventFrames");
			var probe = new GameObject("SpineBakePackedEventFrames");
			try
			{
				var skeletonAnimation = live.AddComponent<SkeletonAnimation>();
				skeletonAnimation.skeletonDataAsset = dataAsset;
				skeletonAnimation.Initialize(false);
				var liveLog = new List<string>();
				var packedLog = new List<string>();
				int frame = 0;
				skeletonAnimation.state.Event += (state, track, e) => liveLog.Add(frame + ":" + e.Data.Name);
				skeletonAnimation.state.SetAnimation(0, animation, false);
				skeletonAnimation.Update(0f);
				var playback = probe.AddComponent<SpineCompactPlayback>();
				playback.Configure(SpineCompactFormat.Pack(new[] { EventClip(animationName, animation.Duration, records) }), string.Empty, false);
				playback.Initialize(true);
				playback.State.Event += (state, track, e) => packedLog.Add(frame + ":" + e.Name);
				playback.State.SetAnimation(0, animationName, false);
				playback.Update(0f);
				for (frame = 1; frame <= Mathf.CeilToInt(animation.Duration * 60f) + 2; frame++)
				{
					skeletonAnimation.Update(1f / 60f);
					playback.Update(1f / 60f);
				}
				if (liveLog.Count == 0 || string.Join(",", liveLog) != string.Join(",", packedLog))
				{
					return "Events " + animationName + ": live fired " + string.Join(",", liveLog) + ", packed " + string.Join(",", packedLog);
				}
				Debug.Log("Spine bake parity events: " + animationName + " " + liveLog.Count + " events on the live frames");
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(probe);
				UnityEngine.Object.DestroyImmediate(live);
			}
		}
		return CheckSyntheticSeam();
	}

	private static SpineCompactClipData EventClip(string name, float duration, List<SpineCompactEvent> events)
	{
		return new SpineCompactClipData
		{
			Name = name,
			Duration = duration,
			Setup = Array.Empty<SpineCompactBoneSetup>(),
			Bones = Array.Empty<SpineCompactBoneTrack>(),
			Followers = Array.Empty<SpineCompactFollowerTrack>(),
			Slots = Array.Empty<SpineCompactSlotTrack>(),
			Colors = Array.Empty<SpineCompactColorTrack>(),
			FollowerSetup = Array.Empty<SpineCompactTransformSetup>(),
			CurveCatalog = Array.Empty<float>(),
			Geometry = Array.Empty<SpineCompactGeometry>(),
			Events = events.ToArray(),
		};
	}

	private static string CheckSyntheticSeam()
	{
		var events = new List<SpineCompactEvent>
		{
			new SpineCompactEvent { Time = 0f, Name = "head" },
			new SpineCompactEvent { Time = 0.9999999f, Name = "tail" },
		};
		var instance = new GameObject("SpineBakeSeamProbe");
		try
		{
			var playback = instance.AddComponent<SpineCompactPlayback>();
			playback.Configure(SpineCompactFormat.Pack(new[] { EventClip("SyntheticSeam", 1f, events) }), string.Empty, false);
			playback.Initialize(true);
			var names = new List<string>();
			playback.State.Event += (state, track, e) => names.Add(e.Name);
			playback.State.SetAnimation(0, "SyntheticSeam", true);
			playback.Update(0f);
			if (string.Join(",", names) != "head")
			{
				return "Events seam: first apply did not emit head (" + string.Join(",", names) + ")";
			}
			playback.Update(0.9999997f);
			if (names.Count != 1)
			{
				return "Events seam: tail fired before the wrap (" + string.Join(",", names) + ")";
			}
			playback.Update(0.02f);
			string actual = string.Join(",", names);
			if (actual != "head,tail,head")
			{
				return "Events seam: one update crossing the end gave " + actual + ", expected head,tail,head";
			}
			return null;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(instance);
		}
	}

	private static string CheckBoneSemantics()
	{
		var firstKey = new SpineCompactBoneTrack
		{
			Path = "Bone",
			Kind = 0,
			Times = new[] { 1f, 2f },
			X = new[] { 10f, 10f },
			Y = new[] { 0f, 0f },
			CurveTypes = new byte[] { 0 },
			CurveOffsets = new[] { -1 },
		};
		string error = RunBoneProbe("first key", firstKey, "position");
		if (error != null)
		{
			return error;
		}
		var rotation = new SpineCompactBoneTrack
		{
			Path = "Bone",
			Kind = 1,
			Times = new[] { 0f, 1f },
			X = new[] { 170f, -170f },
			Y = Array.Empty<float>(),
			CurveTypes = new byte[] { 0 },
			CurveOffsets = new[] { -1 },
		};
		error = RunBoneProbe("shortest rotation", rotation, "rotation", true);
		if (error != null)
		{
			return error;
		}
		var translate = new SpineCompactBoneTrack
		{
			Path = "Bone",
			Kind = 0,
			DataX = 0.1f,
			Times = new[] { 0f, 1f },
			X = new[] { 0.2f, 0.3f },
			Y = new[] { 0f, 0f },
			CurveTypes = new byte[] { 0 },
			CurveOffsets = new[] { -1 },
		};
		error = RunBoneProbe("translate order", translate, "position", true);
		if (error != null)
		{
			return error;
		}
		var scale = new SpineCompactBoneTrack
		{
			Path = "Bone",
			Kind = 2,
			DataScaleX = 2f,
			DataScaleY = 2f,
			Times = new[] { 0f, 1f },
			X = new[] { 1f, 3f },
			Y = new[] { 1f, 3f },
			CurveTypes = new byte[] { 0 },
			CurveOffsets = new[] { -1 },
		};
		error = RunBoneProbe("scale order", scale, "scale", true);
		if (error != null)
		{
			return error;
		}
		Debug.Log("Spine bake parity bone semantics: first key, shortest rotation, translate/scale order passed");
		return null;
	}

	private static Bone ReferenceBone(SpineCompactBoneTrack track, float time)
	{
		var data = new SkeletonData();
		data.Bones.Add(new BoneData(0, "Bone", null)
		{
			X = track.DataX,
			Y = track.DataY,
			Rotation = track.DataRotation,
			ScaleX = track.DataScaleX,
			ScaleY = track.DataScaleY,
		});
		var skeleton = new Skeleton(data);
		skeleton.SetToSetupPose();
		Bone bone = skeleton.Bones.Items[0];
		CurveTimeline timeline;
		if (track.Kind == 1)
		{
			var rotate = new RotateTimeline(track.Times.Length) { BoneIndex = 0 };
			for (int i = 0; i < track.Times.Length; i++)
			{
				rotate.SetFrame(i, track.Times[i], track.X[i]);
			}
			timeline = rotate;
		}
		else if (track.Kind == 2)
		{
			var scale = new ScaleTimeline(track.Times.Length) { BoneIndex = 0 };
			for (int i = 0; i < track.Times.Length; i++)
			{
				scale.SetFrame(i, track.Times[i], track.X[i], track.Y[i]);
			}
			timeline = scale;
		}
		else
		{
			var translate = new TranslateTimeline(track.Times.Length) { BoneIndex = 0 };
			for (int i = 0; i < track.Times.Length; i++)
			{
				translate.SetFrame(i, track.Times[i], track.X[i], track.Y[i]);
			}
			timeline = translate;
		}
		timeline.Apply(skeleton, 0f, 0f, null, 1f);
		if (time > 0f)
		{
			timeline.Apply(skeleton, 0f, time, null, 1f);
		}
		return bone;
	}

	private static SpineCompactClipData BoneClip(SpineCompactBoneTrack track)
	{
		SpineCompactClipData clip = EventClip("bone", 3f, new List<SpineCompactEvent>());
		clip.Setup = new[]
		{
			new SpineCompactBoneSetup { Path = "Bone", Position = new Vector3(track.Kind == 0 ? track.DataX : 0f, 0f, 0f), Rotation = track.DataRotation, Scale = new Vector3(track.Kind == 2 ? track.DataScaleX : 1f, track.Kind == 2 ? track.DataScaleY : 1f, 1f) },
		};
		clip.Bones = new[] { track };
		return clip;
	}

	private static string RunBoneProbe(string label, SpineCompactBoneTrack track, string channel, bool exact = false)
	{
		var probe = new GameObject("SpineBakeBoneProbe");
		try
		{
			Transform bone = new GameObject("Bone").transform;
			bone.SetParent(probe.transform, false);
			var playback = probe.AddComponent<SpineCompactPlayback>();
			playback.Configure(SpineCompactFormat.Pack(new[] { BoneClip(track) }), string.Empty, false);
			playback.Initialize(true);
			SpineCompactClipData clip = playback.State.Data.FindAnimation("bone");
			if (label == "first key")
			{
				bone.localPosition = new Vector3(7f, 0f, 0f);
				playback.Skeleton.Apply(clip, -1f, 0.5f, false, null, 1f);
				playback.Skeleton.UpdateTransforms();
				return bone.localPosition.x != 7f ? label + ": position before first key was overwritten" : null;
			}
			playback.Skeleton.Apply(clip, -1f, 0f, false, null, 1f);
			playback.Skeleton.Apply(clip, 0f, 0.5f, false, null, 1f);
			playback.Skeleton.UpdateTransforms();
			Bone reference = ReferenceBone(track, 0.5f);
			if (channel == "rotation")
			{
				return BitEqual(bone.localRotation, Quaternion.Euler(0f, 0f, reference.Rotation)) ? null : string.Format(CultureInfo.InvariantCulture, "{0}: {1:R}, Spine gave {2:R}", label, bone.localRotation.eulerAngles.z, reference.Rotation);
			}
			float actual = channel == "position" ? bone.localPosition.x : bone.localScale.x;
			float expected = channel == "position" ? reference.X : reference.ScaleX;
			if (exact ? !BitEqual(actual, expected) : Mathf.Abs(actual - expected) > 1e-4f)
			{
				return string.Format(CultureInfo.InvariantCulture, "{0}: {1} was {2:R}, Spine gave {3:R}", label, channel, actual, expected);
			}
			return null;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(probe);
		}
	}

	/// <summary>
	/// No batch 1 rig has a draw-order timeline; later batches do. A synthetic
	/// timeline on the CakeBar skeleton (setup, two permutations, back to setup)
	/// must give Spine's draw order and the matching renderer depths, also
	/// after a pack/unpack round trip.
	/// </summary>
	private static string CheckDrawOrderTimeline()
	{
		Rig rig = Batch1[0];
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.DataPath);
		SkeletonData data = dataAsset.GetSkeletonData(false);
		int slots = data.Slots.Count;
		var times = new[] { 0.1f, 0.2f, 0.3f, 0.4f };
		var reversed = new int[slots];
		var rotated = new int[slots];
		for (int i = 0; i < slots; i++)
		{
			reversed[i] = slots - 1 - i;
			rotated[i] = (i + 1) % slots;
		}
		int[][] orders = { null, reversed, rotated, null };
		var timeline = new DrawOrderTimeline(times.Length);
		for (int i = 0; i < times.Length; i++)
		{
			timeline.SetFrame(i, times[i], orders[i]);
		}
		var timelines = new ExposedList<Timeline>();
		timelines.Add(timeline);
		var animation = new Animation("SyntheticDrawOrder", timelines, 0.5f);
		using (var baked = new BakedInstance(rig.PrefabPath, dataAsset))
		{
			SpineCompactClipData clip = baked.Playback.State.Data.Animations[0];
			var synthetic = EventClip("SyntheticDrawOrder", 0.5f, new List<SpineCompactEvent>());
			synthetic.SlotCount = slots;
			synthetic.Setup = clip.Setup;
			synthetic.DrawOrder = new SpineCompactDrawOrderTrack { Times = times, Orders = orders };
			synthetic = SpineCompactFormat.Unpack(SpineCompactFormat.Pack(new[] { synthetic }))[0];
			var reference = new Skeleton(data);
			reference.SetSkin(data.DefaultSkin);
			var error = new VertexError();
			foreach (float time in new[] { 0f, 0.1f, 0.15f, 0.2f, 0.25f, 0.3f, 0.35f, 0.4f, 0.5f })
			{
				reference.SetToSetupPose();
				animation.Apply(reference, -1f, time, false, null);
				reference.UpdateWorldTransform();
				SpineCompactSkeleton compact = baked.Playback.Skeleton;
				compact.SetToSetupPose();
				compact.Apply(synthetic, -1f, time, false, null, 1f);
				baked.Playback.LateUpdate();
				string poseError = ComparePose(string.Format(CultureInfo.InvariantCulture, "Draw order t={0:R}", time), reference, baked.Playback, error);
				if (poseError != null)
				{
					return poseError;
				}
			}
		}
		Debug.Log("Spine bake parity draw order: synthetic CakeBar timeline matches");
		return null;
	}

	// ------------------------------------------------------------------
	// Batch 1 consumers.

	/// <summary>
	/// The cut prefabs keep the source configuration: only Wow autoplays (Idle,
	/// looping); realtime sources keep the real-time clock; every consumer
	/// field points at a player of the right rig; the player keeps the source
	/// MeshFilter and MeshRenderer (saving no mesh), and slot objects have no
	/// renderer of their own.
	/// </summary>
	private static string CheckBatch1Consumers()
	{
		var expected = new (string Path, string Owner, string Clip, string Animation, bool Loop, bool Realtime)[]
		{
			("Assets/Prefab/InGameFlightMenu.prefab", "CakeBarAnimation", "CakeBar", "", false, false),
			("Assets/Prefab/LootCratePopup.prefab", "CloseButton", "EpicWow", "", false, true),
			("Assets/Prefab/Wow.prefab", "Animation", "EpicWow", "Idle", true, true),
			("Assets/Prefab/InGameLevelCompleteMenu.prefab", "Root", "EpicWow", "", false, false),
			("Assets/Prefab/Slot.prefab", "Animation", "EpicWow", "", false, false),
			("Assets/Prefab/LootRewardCommon.prefab", "Root", "Loot_Box_Scrap", "", false, true),
			("Assets/Prefab/LootRewardEpic.prefab", "Root", "Loot_Box_Scrap", "", false, true),
			("Assets/Prefab/LootRewardLegendary.prefab", "Root", "Loot_Box_Scrap", "", false, true),
			("Assets/Prefab/LootRewardRare.prefab", "Root", "Loot_Box_Scrap", "", false, true),
			("Assets/Prefab/LootRewardBackface.prefab", "LootRewardBackface", "Loot_Box_Scrap", "", false, true),
		};
		foreach (var entry in expected)
		{
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(entry.Path);
			if (root == null)
			{
				return entry.Path + ": missing";
			}
			SpineCompactPlayback found = null;
			foreach (SpineCompactPlayback playback in root.GetComponentsInChildren<SpineCompactPlayback>(true))
			{
				if (playback.name == entry.Owner && playback.Clip != null && playback.Clip.name == entry.Clip + "_Baked_Compact")
				{
					found = playback;
				}
			}
			if (found == null)
			{
				return entry.Path + ": no " + entry.Clip + " player on " + entry.Owner;
			}
			if ((found.AnimationName ?? string.Empty) != entry.Animation || found.Loop != entry.Loop || (found.CurrentTimeSource == SpineCompactPlayback.TimeSource.RealTime) != entry.Realtime || found.TimeScale != 1f || found.DefaultMix != 0.2f)
			{
				return entry.Path + ": " + entry.Owner + " has animation '" + found.AnimationName + "' loop " + found.Loop + " clock " + found.CurrentTimeSource + " time scale " + found.TimeScale + " mix " + found.DefaultMix;
			}
			SpineBakedRenderer[] renderers = SpineCompactSkeleton.CollectOwnRenderers(found.transform);
			if (renderers.Length == 0)
			{
				return entry.Path + ": " + entry.Owner + " has no slot renderers";
			}
			MeshFilter filter = found.GetComponent<MeshFilter>();
			if (filter == null || found.GetComponent<MeshRenderer>() == null || filter.sharedMesh != null)
			{
				return entry.Path + ": " + entry.Owner + " must keep the source MeshFilter and MeshRenderer and save no mesh";
			}
			foreach (SpineBakedRenderer renderer in renderers)
			{
				if (renderer.GetComponent<Renderer>() != null || renderer.GetComponent<MeshFilter>() != null || renderer.Material == null)
				{
					return entry.Path + ": slot object " + renderer.name + " has its own renderer or no material";
				}
			}
			foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
			{
				var serialized = new SerializedObject(behaviour);
				SerializedProperty property;
				if (behaviour is LootCrateOpenDialog) property = serialized.FindProperty("closeBtnAnimation");
				else if (behaviour is LootCrateSlot) property = serialized.FindProperty("skeletonAnimation");
				else if (behaviour is DoubleRewardButton) property = serialized.FindProperty("sklAnimation");
				else if (behaviour is LevelComplete) property = serialized.FindProperty("doubleRewardAnimation");
				else if (behaviour is CakeRaceHUD) property = serialized.FindProperty("cakeBarAnimation");
				else continue;
				string field = property.name;
				var reference = property.objectReferenceValue as SpineCompactPlayback;
				if (reference == null || reference.Clip == null || !reference.Clip.name.StartsWith(entry.Clip + "_", StringComparison.Ordinal))
				{
					return entry.Path + ": " + behaviour.GetType().Name + "." + field + " does not point at a " + entry.Clip + " player";
				}
			}
		}
		return null;
	}

	// ------------------------------------------------------------------
	// The wheel manifest.

	private static string CheckWheelManifest(GameObject instance, WheelManifest manifest)
	{
		if (manifest == null)
		{
			return "Wheel: manifest is empty";
		}
		Rigidbody rigidbody = instance.GetComponentInChildren<Rigidbody>(true);
		if (manifest.rigidbody != null)
		{
			if (rigidbody == null)
			{
				return "Wheel: manifest has a Rigidbody but the baked prefab has none";
			}
			string path = AnimationUtility.CalculateTransformPath(rigidbody.transform, instance.transform);
			if (path != manifest.rigidbody.path)
			{
				return "Wheel: Rigidbody path " + path + " != " + manifest.rigidbody.path;
			}
			if (rigidbody.isKinematic != manifest.rigidbody.m_IsKinematic || (int)rigidbody.interpolation != manifest.rigidbody.m_Interpolation || rigidbody.mass != manifest.rigidbody.m_Mass || rigidbody.linearDamping != manifest.rigidbody.m_Drag || rigidbody.angularDamping != manifest.rigidbody.m_AngularDrag || rigidbody.useGravity != manifest.rigidbody.m_UseGravity || (int)rigidbody.constraints != manifest.rigidbody.m_Constraints || (int)rigidbody.collisionDetectionMode != manifest.rigidbody.m_CollisionDetectionMode)
			{
				return "Wheel: Rigidbody settings changed";
			}
		}
		foreach (ColliderRecord record in manifest.colliders)
		{
			Transform transform = instance.transform.Find(record.path);
			if (transform == null)
			{
				return "Wheel: missing collider transform " + record.path;
			}
			Collider collider = transform.GetComponent<Collider>();
			if (collider == null || collider.GetType().Name != record.type)
			{
				return "Wheel: collider " + record.path + " is missing or has the wrong type";
			}
			if (collider.isTrigger != record.isTrigger || collider.enabled != record.enabled)
			{
				return "Wheel: collider " + record.path + " flags changed";
			}
			if (collider is BoxCollider box && (box.center != record.center || box.size != record.size))
			{
				return "Wheel: BoxCollider " + record.path + " geometry changed";
			}
		}
		// The pilot must preserve the physics coupling: the kinematic wheel
		// body, the hit-region colliders and every transform on the way from
		// the root to them. Text and decorative children are not part of that
		// contract and some UI scripts reposition them at runtime.
		var physicsPaths = new HashSet<string>(StringComparer.Ordinal);
		Action<string> addWithAncestors = path =>
		{
			while (!string.IsNullOrEmpty(path))
			{
				physicsPaths.Add(path);
				int slash = path.LastIndexOf('/');
				path = slash > 0 ? path.Substring(0, slash) : string.Empty;
			}
		};
		if (manifest.rigidbody != null)
		{
			addWithAncestors(manifest.rigidbody.path);
		}
		foreach (ColliderRecord collider in manifest.colliders)
		{
			addWithAncestors(collider.path);
		}
		addWithAncestors("SkeletonUtility-Root/root");
		addWithAncestors("SkeletonUtility-Root/root/BN_Shake");
		foreach (TransformRecord record in manifest.transforms)
		{
			if (string.IsNullOrEmpty(record.path) || !physicsPaths.Contains(record.path))
			{
				continue;
			}
			Transform transform = instance.transform.Find(record.path);
			if (transform == null)
			{
				return "Wheel: missing transform " + record.path;
			}
			bool follower = record.path == "SkeletonUtility-Root/root" || record.path == "SkeletonUtility-Root/root/BN_Shake";
			bool same = follower
				? BitEqual(transform.localPosition, record.localPosition) && BitEqual(transform.localRotation, record.localRotation) && BitEqual(transform.localScale, record.localScale)
				: transform.localPosition == record.localPosition && transform.localRotation == record.localRotation && transform.localScale == record.localScale;
			if (!same)
			{
				return "Wheel: transform " + record.path + " changed (pos " + record.localPosition + " vs " + transform.localPosition + ")";
			}
		}
		Debug.Log("Spine bake parity Wheel: " + manifest.transforms.Length + " transforms, " + manifest.colliders.Length + " colliders and the Rigidbody are preserved");
		return null;
	}

	[Serializable]
	private sealed class WheelManifest
	{
		public string rootPath;
		public RigidbodyRecord rigidbody;
		public ColliderRecord[] colliders;
		public TransformRecord[] transforms;
	}

	[Serializable]
	private sealed class RigidbodyRecord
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
	private sealed class ColliderRecord
	{
		public string path;
		public string type;
		public Vector3 center;
		public Vector3 size;
		public bool isTrigger;
		public bool enabled;
	}

	[Serializable]
	private sealed class TransformRecord
	{
		public string path;
		public Vector3 localPosition;
		public Quaternion localRotation;
		public Vector3 localScale;
	}
}
