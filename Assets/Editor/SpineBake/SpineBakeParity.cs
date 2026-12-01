using System;
using System.Collections.Generic;
using System.Globalization;
using Spine;
using Spine.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Animation = Spine.Animation;
using SpineEvent = Spine.Event;

/// <summary>
/// Editor-side parity probe for the two pilot bakes. It lives in the Editor
/// assembly because only that assembly can see the Spine runtime and the
/// baked renderer helper at the same time. The EditMode test calls RunAll
/// through reflection (an asmdef test cannot reference a predefined assembly)
/// and fails with the returned message.
/// </summary>
public static class SpineBakeParity
{
	public static string RunAll()
	{
		string error = RunElPorkado();
		if (error != null)
		{
			return error;
		}
		error = RunWheel();
		if (error != null)
		{
			return error;
		}
		error = RunEvents();
		if (error != null)
		{
			return error;
		}
		error = CheckLoopThroughUpdate();
		if (error != null)
		{
			return error;
		}
		error = CheckAttachmentLoop();
		if (error != null)
		{
			return error;
		}
		error = CheckBoneSemantics();
		if (error != null)
		{
			return error;
		}
		return RunBatch1();
	}

	public static string RunElPorkado()
	{
		const string dataPath = "Assets/ScriptableObject/ElPorkado_SkeletonData.asset";
		const string prefabPath = "Assets/SpineBaked/ElPorkado/ElPorkado_Baked.prefab";
		const string clipPath = "Assets/SpineBaked/ElPorkado/Clips/ElPorkado_Idle_Compact.bytes";
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(dataPath);
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
		TextAsset clip = AssetDatabase.LoadAssetAtPath<TextAsset>(clipPath);
		if (dataAsset == null || prefab == null || clip == null)
		{
			return "ElPorkado: missing asset " + dataPath + ", " + prefabPath + " or " + clipPath;
		}
		SkeletonData data = dataAsset.GetSkeletonData(false);
		Animation animation = data.FindAnimation("ElPorkado_Idle");
		if (animation == null)
		{
			return "ElPorkado: animation not found";
		}
		string drawOrderError = CheckNoDrawOrder(animation, "ElPorkado");
		if (drawOrderError != null)
		{
			return drawOrderError;
		}
		Dictionary<int, HashSet<float>> colorSteps = ColorStepTimes(animation);
		Scene preview = EditorSceneManager.NewPreviewScene();
		GameObject instance = UnityEngine.Object.Instantiate(prefab);
		SceneManager.MoveGameObjectToScene(instance, preview);
		foreach (SkeletonUtilityBone staleFollower in instance.GetComponentsInChildren<SkeletonUtilityBone>(true))
		{
			UnityEngine.Object.DestroyImmediate(staleFollower);
		}
		foreach (SkeletonUtility staleUtility in instance.GetComponentsInChildren<SkeletonUtility>(true))
		{
			UnityEngine.Object.DestroyImmediate(staleUtility);
		}
		foreach (SkeletonAnimation staleAnimation in instance.GetComponentsInChildren<SkeletonAnimation>(true))
		{
			UnityEngine.Object.DestroyImmediate(staleAnimation);
		}
		try
		{
			var playback = instance.GetComponent<SpineCompactPlayback>();
			if (playback == null)
			{
				return "ElPorkado: missing compact playback";
			}
			playback.Play("ElPorkado_Idle");
			var renderers = instance.GetComponentsInChildren<SpineBakedRenderer>(true);
			var byKey = new Dictionary<string, SpineBakedRenderer>(StringComparer.Ordinal);
			foreach (SpineBakedRenderer renderer in renderers)
			{
				byKey[renderer.SlotName + "/" + (renderer.AttachmentName ?? string.Empty)] = renderer;
			}
			var skeleton = new Skeleton(data);
			skeleton.SetSkin(data.FindSkin("default"));
			var times = SampleTimes(animation, 60f, true);
			float worst = 0f;
			double sum = 0;
			int count = 0;
			string worstKey = string.Empty;
			float worstTime = 0f;
			foreach (float time in times)
			{
				skeleton.SetToSetupPose();
				animation.Apply(skeleton, Mathf.Max(0f, time - 1f / 60f), time, true, null);
				skeleton.UpdateWorldTransform();
				playback.Sample(time);
				string sampleColorError = CheckColorsAtTime(skeleton, renderers, time, colorSteps);
				if (sampleColorError != null)
				{
					return sampleColorError;
				}
				for (int s = 0; s < skeleton.Slots.Count; s++)
				{
					Slot slot = skeleton.Slots.Items[s];
					string attachmentName = slot.Attachment != null ? slot.Attachment.Name : string.Empty;
					if (!(slot.Attachment is RegionAttachment region))
					{
						if (slot.Attachment != null)
						{
							return "ElPorkado: unsupported attachment " + slot.Attachment.GetType().Name + " on " + slot.Data.Name;
						}
						continue;
					}
					string key = slot.Data.Name + "/" + attachmentName;
					if (!byKey.TryGetValue(key, out SpineBakedRenderer baked))
					{
						return "ElPorkado: no baked renderer for " + key;
					}
					if (!baked.GetComponent<MeshRenderer>().enabled)
					{
						return "ElPorkado: renderer " + key + " is disabled at " + time.ToString("R", CultureInfo.InvariantCulture);
					}
					float[] world = new float[8];
					region.ComputeWorldVertices(slot.Bone, world);
					var expected = new[]
					{
						new Vector3(world[0], world[1], 0f),
						new Vector3(world[6], world[7], 0f),
						new Vector3(world[2], world[3], 0f),
						new Vector3(world[4], world[5], 0f),
					};
					Vector3[] actual = baked.GetDeformedVertices();
					if (actual.Length != 4)
					{
						return "ElPorkado: " + key + " has " + actual.Length + " vertices";
					}
					for (int i = 0; i < 4; i++)
					{
						float distance = Vector2.Distance(new Vector2(expected[i].x, expected[i].y), new Vector2(actual[i].x, actual[i].y));
						if (distance > worst)
						{
							worst = distance;
							worstKey = key;
							worstTime = time;
						}
						sum += distance * distance;
						count++;
					}
				}
				string discreteError = CheckDiscreteState(skeleton, byKey, time, "ElPorkado");
				if (discreteError != null)
				{
					return discreteError;
				}
			}
			string colorError = CheckColorSteps(instance, data, animation, playback);
			if (colorError != null)
			{
				return colorError;
			}
			float rms = Mathf.Sqrt((float)(sum / Mathf.Max(1, count)));
			float worstPixels = worst * SpineBakeAcceptance.TilePixelsPerUnit;
			float rmsPixels = rms * SpineBakeAcceptance.TilePixelsPerUnit;
			Debug.Log(string.Format(CultureInfo.InvariantCulture, "Spine bake parity ElPorkado: worst={0:R} units ({1:R} px at 2560x1600 HUD 10, tile scale 2.5), rms={2:R} units ({3:R} px), samples={4}, vertices={5}", worst, worstPixels, rms, rmsPixels, times.Count, count));
			if (worstPixels > SpineBakeAcceptance.WorstPixelLimit)
			{
				return string.Format(CultureInfo.InvariantCulture, "ElPorkado: worst vertex error {0:R} px > {1:R} px (worst {2:R} units, rms {3:R} px) at {4} t={5:R}", worstPixels, SpineBakeAcceptance.WorstPixelLimit, worst, rmsPixels, worstKey, worstTime);
			}
			if (rmsPixels > SpineBakeAcceptance.RmsPixelLimit)
			{
				return string.Format(CultureInfo.InvariantCulture, "ElPorkado: RMS vertex error {0:R} px > {1:R} px (worst {2:R} px, rms {3:R} units)", rmsPixels, SpineBakeAcceptance.RmsPixelLimit, worstPixels, rms);
			}
			return null;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(instance);
			EditorSceneManager.ClosePreviewScene(preview);
		}
	}

	public static string RunBatch1()
	{
		string error = RunBatchRig("CakeBar", "Assets/ScriptableObject/CakeBar_SkeletonData.asset", "Assets/SpineBaked/Batch1/CakeBar/CakeBar_Baked.prefab");
		if (error != null) return error;
		error = RunBatchRig("EpicWow", "Assets/ScriptableObject/EpicWow_SkeletonData.asset", "Assets/SpineBaked/Batch1/EpicWow/EpicWow_Baked.prefab");
		if (error != null) return error;
		error = RunBatchRig("JackPotStar", "Assets/ScriptableObject/JackPotStar_SkeletonData.asset", "Assets/SpineBaked/Batch1/JackPotStar/JackPotStar_Baked.prefab");
		if (error != null) return error;
		return RunBatchRig("Loot_Box_Scrap", "Assets/ScriptableObject/Loot_Box_Scrap_SkeletonData.asset", "Assets/SpineBaked/Batch1/Loot_Box_Scrap/Loot_Box_Scrap_Baked.prefab");
	}

	private static string RunBatchRig(string name, string dataPath, string prefabPath)
	{
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(dataPath);
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
		if (dataAsset == null || prefab == null) return name + ": missing data or baked prefab";
		SkeletonData data = dataAsset.GetSkeletonData(false);
		Scene preview = EditorSceneManager.NewPreviewScene();
		GameObject instance = UnityEngine.Object.Instantiate(prefab);
		SceneManager.MoveGameObjectToScene(instance, preview);
		try
		{
			SpineCompactPlayback playback = instance.GetComponent<SpineCompactPlayback>();
			if (playback == null) return name + ": missing compact playback";
			SpineBakedRenderer[] renderers = instance.GetComponentsInChildren<SpineBakedRenderer>(true);
			var byKey = new Dictionary<string, SpineBakedRenderer>(StringComparer.Ordinal);
			foreach (SpineBakedRenderer renderer in renderers)
			{
				byKey[renderer.SlotName + "/" + (renderer.AttachmentName ?? string.Empty)] = renderer;
			}
			var skeleton = new Skeleton(data);
			skeleton.SetSkin(data.DefaultSkin);
			float worst = 0f;
			double sum = 0;
			int count = 0;
			string worstKey = string.Empty;
			float worstTime = 0f;
			foreach (Spine.Animation animation in data.Animations)
			{
				string drawOrderError = CheckNoDrawOrder(animation, name);
				if (drawOrderError != null) return drawOrderError;
				Dictionary<int, HashSet<float>> colorSteps = ColorStepTimes(animation);
				playback.Play(animation.Name);
				foreach (float time in SampleTimes(animation, 60f, true))
				{
					if (animation.Duration > 0f && time >= animation.Duration) continue;
					skeleton.SetToSetupPose();
					animation.Apply(skeleton, Mathf.Max(0f, time - 1f / 60f), time, true, null);
					skeleton.UpdateWorldTransform();
					playback.Sample(time);
					string colorError = CheckColorsAtTime(skeleton, renderers, time, colorSteps);
					if (colorError != null) return colorError;
					for (int s = 0; s < skeleton.Slots.Count; s++)
					{
						Slot slot = skeleton.Slots.Items[s];
						if (slot.Attachment == null) continue;
						if (!(slot.Attachment is RegionAttachment region)) return name + ": unsupported attachment " + slot.Attachment.GetType().Name;
						string key = slot.Data.Name + "/" + region.Name;
						if (!byKey.TryGetValue(key, out SpineBakedRenderer baked)) return name + ": no baked renderer for " + key;
						if (!baked.GetComponent<MeshRenderer>().enabled) return name + ": renderer " + key + " disabled at " + time.ToString("R", CultureInfo.InvariantCulture);
						float[] world = new float[8];
						region.ComputeWorldVertices(slot.Bone, world);
						var expected = new[]
						{
							new Vector3(world[0], world[1], 0f),
							new Vector3(world[6], world[7], 0f),
							new Vector3(world[2], world[3], 0f),
							new Vector3(world[4], world[5], 0f),
						};
						Vector3[] actual = baked.GetDeformedVertices();
						if (actual.Length != 4) return name + ": " + key + " has " + actual.Length + " vertices";
						for (int i = 0; i < 4; i++)
						{
							float distance = Vector2.Distance(new Vector2(expected[i].x, expected[i].y), new Vector2(actual[i].x, actual[i].y));
							if (distance > worst)
							{
								worst = distance;
								worstKey = key;
								worstTime = time;
							}
							sum += distance * distance;
							count++;
						}
					}
					string discreteError = CheckDiscreteState(skeleton, byKey, time, name);
					if (discreteError != null) return discreteError;
				}
			}
			float rms = Mathf.Sqrt((float)(sum / Mathf.Max(1, count)));
			float worstPixels = worst * SpineBakeAcceptance.TilePixelsPerUnit;
			float rmsPixels = rms * SpineBakeAcceptance.TilePixelsPerUnit;
			Debug.Log(string.Format(CultureInfo.InvariantCulture, "Spine bake parity {0}: worst={1:R} px on {2} t={3:R}, rms={4:R} px, vertices={5}", name, worstPixels, worstKey, worstTime, rmsPixels, count));
			if (worstPixels > SpineBakeAcceptance.WorstPixelLimit) return name + ": worst vertex error " + worstPixels.ToString("R", CultureInfo.InvariantCulture) + " px on " + worstKey;
			if (rmsPixels > SpineBakeAcceptance.RmsPixelLimit) return name + ": RMS vertex error " + rmsPixels.ToString("R", CultureInfo.InvariantCulture) + " px";
			return CheckBatchEndpoints(name, data, playback, byKey);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(instance);
			EditorSceneManager.ClosePreviewScene(preview);
		}
	}

	private static string CheckBatchPlaybackFields()
	{
		string[] paths =
		{
			"Assets/Prefab/LootCratePopup.prefab",
			"Assets/Prefab/Slot.prefab",
			"Assets/Prefab/InGameLevelCompleteMenu.prefab",
			"Assets/Prefab/InGameFlightMenu.prefab",
			"Assets/Prefab/LootRewardEpic.prefab",
		};
		foreach (string path in paths)
		{
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			if (root == null) return path + ": missing";
			foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
			{
				if (behaviour is LootCrateOpenDialog && Get(behaviour, "closeBtnAnimation") == null) return path + ": LootCrateOpenDialog.closeBtnAnimation is null";
				if (behaviour is LootCrateSlot && Get(behaviour, "skeletonAnimation") == null) return path + ": LootCrateSlot.skeletonAnimation is null";
				if (behaviour is DoubleRewardButton && Get(behaviour, "sklAnimation") == null) return path + ": DoubleRewardButton.sklAnimation is null";
				if (behaviour is LevelComplete && Get(behaviour, "doubleRewardAnimation") == null) return path + ": LevelComplete.doubleRewardAnimation is null";
				if (behaviour is CakeRaceHUD && Get(behaviour, "cakeBarAnimation") == null) return path + ": CakeRaceHUD.cakeBarAnimation is null";
				if (behaviour is LootRewardElement && Get(behaviour, "skeletonAnimation") == null) return path + ": LootRewardElement.skeletonAnimation is null";
			}
		}
		return null;
	}

	private static object Get(MonoBehaviour behaviour, string fieldName)
	{
		var serialized = new SerializedObject(behaviour);
		switch (fieldName)
		{
			case "closeBtnAnimation": return serialized.FindProperty("closeBtnAnimation").objectReferenceValue;
			case "skeletonAnimation": return serialized.FindProperty("skeletonAnimation").objectReferenceValue;
			case "sklAnimation": return serialized.FindProperty("sklAnimation").objectReferenceValue;
			case "doubleRewardAnimation": return serialized.FindProperty("doubleRewardAnimation").objectReferenceValue;
			case "cakeBarAnimation": return serialized.FindProperty("cakeBarAnimation").objectReferenceValue;
			default: return null;
		}
	}

	public static string RunWheel()
	{
		const string dataPath = "Assets/ScriptableObject/Wheel_Parent_SkeletonData.asset";
		const string prefabPath = "Assets/SpineBaked/Wheel_Parent/LootWheel_Baked.prefab";
		const string manifestPath = "Assets/SpineBaked/Wheel_Parent/Wheel_Parent_BakeManifest.json";
		const string compactPath = "Assets/SpineBaked/Wheel_Parent/Clips/Wheel_Parent_Compact.bytes";
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(dataPath);
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
		TextAsset manifestAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(manifestPath);
		TextAsset compact = AssetDatabase.LoadAssetAtPath<TextAsset>(compactPath);
		if (dataAsset == null || prefab == null || manifestAsset == null || compact == null)
		{
			return "Wheel: missing asset " + dataPath + ", " + prefabPath + ", " + manifestPath + " or " + compactPath;
		}
		WheelManifest manifest = JsonUtility.FromJson<WheelManifest>(manifestAsset.text);
		SkeletonData data = dataAsset.GetSkeletonData(false);
		Scene preview = EditorSceneManager.NewPreviewScene();
		GameObject instance = UnityEngine.Object.Instantiate(prefab);
		SceneManager.MoveGameObjectToScene(instance, preview);
		foreach (SkeletonUtilityBone staleFollower in instance.GetComponentsInChildren<SkeletonUtilityBone>(true))
		{
			UnityEngine.Object.DestroyImmediate(staleFollower);
		}
		foreach (SkeletonUtility staleUtility in instance.GetComponentsInChildren<SkeletonUtility>(true))
		{
			UnityEngine.Object.DestroyImmediate(staleUtility);
		}
		foreach (SkeletonAnimation staleAnimation in instance.GetComponentsInChildren<SkeletonAnimation>(true))
		{
			UnityEngine.Object.DestroyImmediate(staleAnimation);
		}
		try
		{
			var playback = instance.GetComponent<SpineCompactPlayback>();
			if (playback == null)
			{
				return "Wheel: missing compact playback";
			}
			var renderers = instance.GetComponentsInChildren<SpineBakedRenderer>(true);
			if (renderers.Length != 1)
			{
				return "Wheel: expected one baked renderer, found " + renderers.Length;
			}
			SpineBakedRenderer baked = renderers[0];
			var skeleton = new Skeleton(data);
			skeleton.SetSkin(data.FindSkin("default"));
			float worst = 0f;
			double sum = 0;
			int count = 0;
			foreach (string animationName in new[] { "PopUp", "Shake" })
			{
				Animation animation = data.FindAnimation(animationName);
				if (animation == null)
				{
					return "Wheel: missing " + animationName;
				}
				string drawOrderError = CheckNoDrawOrder(animation, "Wheel " + animationName);
				if (drawOrderError != null)
				{
					return drawOrderError;
				}
				playback.Play(animationName);
				foreach (float time in SampleTimes(animation, 60f, false))
				{
					skeleton.SetToSetupPose();
					animation.Apply(skeleton, Mathf.Max(0f, time - 1f / 60f), time, false, null);
					skeleton.UpdateWorldTransform();
					playback.Sample(time);
					Slot slot = skeleton.FindSlot("bg");
					var region = slot.Attachment as RegionAttachment;
					if (region == null)
					{
						return "Wheel: bg attachment is not a region";
					}
					float[] world = new float[8];
					region.ComputeWorldVertices(slot.Bone, world);
					var expected = new[]
					{
						new Vector3(world[0], world[1], 0f),
						new Vector3(world[6], world[7], 0f),
						new Vector3(world[2], world[3], 0f),
						new Vector3(world[4], world[5], 0f),
					};
					Vector3[] actual = baked.GetDeformedVertices();
					for (int i = 0; i < 4; i++)
					{
						float distance = Vector2.Distance(new Vector2(expected[i].x, expected[i].y), new Vector2(actual[i].x, actual[i].y));
						worst = Mathf.Max(worst, distance);
						sum += distance * distance;
						count++;
					}
					// The follower transforms are read at render-update
					// boundaries, where the baked clip has a key. Sub-frame
					// interpolation is covered by the vertex tolerance above.
				}
			}
			float rms = Mathf.Sqrt((float)(sum / Mathf.Max(1, count)));
			float worstPixels = worst * SpineBakeAcceptance.WheelPixelsPerUnit;
			float rmsPixels = rms * SpineBakeAcceptance.WheelPixelsPerUnit;
			Debug.Log(string.Format(CultureInfo.InvariantCulture, "Spine bake parity Wheel: worst={0:R} units ({1:R} px at 2560x1600 HUD 10, wheel scale 1), rms={2:R} units ({3:R} px), vertices={4}", worst, worstPixels, rms, rmsPixels, count));
			if (worstPixels > SpineBakeAcceptance.WorstPixelLimit)
			{
				return string.Format(CultureInfo.InvariantCulture, "Wheel: worst vertex error {0:R} px > {1:R} px (worst {2:R} units, rms {3:R} px)", worstPixels, SpineBakeAcceptance.WorstPixelLimit, worst, rmsPixels);
			}
			if (rmsPixels > SpineBakeAcceptance.RmsPixelLimit)
			{
				return string.Format(CultureInfo.InvariantCulture, "Wheel: RMS vertex error {0:R} px > {1:R} px (worst {2:R} px, rms {3:R} units)", rmsPixels, SpineBakeAcceptance.RmsPixelLimit, worstPixels, rms);
			}
			string manifestError = CheckWheelManifest(instance, manifest);
			if (manifestError != null)
			{
				return manifestError;
			}
			string liveError = CheckLiveFollowers(instance, dataAsset, playback);
			if (liveError != null)
			{
				return liveError;
			}
			return null;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(instance);
			EditorSceneManager.ClosePreviewScene(preview);
		}
	}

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
			if (animation == null)
			{
				return "Events: missing real animation " + animationName;
			}
			var reference = new List<SpineEvent>();
			foreach (Timeline timeline in animation.Timelines)
			{
				if (timeline is EventTimeline eventTimeline)
				{
					foreach (SpineEvent e in eventTimeline.Events)
					{
						if (e != null)
						{
							reference.Add(e);
						}
					}
				}
			}
			reference.Sort((a, b) => a.Time.CompareTo(b.Time));
			if (reference.Count == 0)
			{
				return "Events: " + animationName + " has no authored events";
			}
			SpineCompactClipData clip = EventClip(animationName, animation.Duration, reference, false);
			string error = RunPackedEvents(clip, "Events " + animationName);
			if (error != null)
			{
				return error;
			}
			error = RunRealEventFrames(animationName, data, animation, clip);
			if (error != null)
			{
				return error;
			}
			Debug.Log("Spine bake parity events: " + animationName + " " + reference.Count + " packed events in order");
		}
		string seamError = CheckSyntheticSeam();
		if (seamError != null)
		{
			return seamError;
		}
		return null;
	}

	private static SpineCompactClipData EventClip(string name, float duration, List<SpineEvent> events, bool loop)
	{
		var records = new List<SpineCompactEvent>();
		foreach (SpineEvent e in events)
		{
			records.Add(new SpineCompactEvent { Time = e.Time, Name = e.Data.Name, Int = e.Int, Float = e.Float, String = e.String });
		}
		return EventClip(name, duration, records, loop);
	}

	private static SpineCompactClipData EventClip(string name, float duration, List<SpineCompactEvent> events, bool loop)
	{
		events.Sort((a, b) => a.Time.CompareTo(b.Time));
		return new SpineCompactClipData
		{
			Name = name,
			Duration = duration,
			Loop = loop,
			Setup = Array.Empty<SpineCompactBoneSetup>(),
			Bones = Array.Empty<SpineCompactBoneTrack>(),
			Ears = Array.Empty<SpineCompactEarTrack>(),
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
		SpineCompactClipData clip = EventClip("SyntheticSeam", 1f, events, true);
		var instance = new GameObject("SpineBakeSeamProbe");
		try
		{
			var playback = instance.AddComponent<SpineCompactPlayback>();
			var names = new List<string>();
			playback.EventFired += record => names.Add(record.Name);
			playback.Configure(SpineCompactFormat.Pack(new[] { clip }), clip.Name, false);
			playback.Play(clip.Name);
			if (names.Count != 1 || names[0] != "head")
			{
				return "Events seam: first sample did not emit head (" + string.Join(",", names) + ")";
			}
			playback.Tick(0.9999997f);
			if (names.Count != 1)
			{
				return "Events seam: tail fired before the wrap (" + string.Join(",", names) + ")";
			}
			playback.Tick(0.02f);
			string actual = string.Join(",", names);
			if (actual != "head,tail,head")
			{
				return "Events seam: one Tick crossing the end gave " + actual + ", expected head,tail,head";
			}
			return null;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(instance);
		}
	}

	private static string RunRealEventFrames(string animationName, SkeletonData data, Animation animation, SpineCompactClipData clip)
	{
		GameObject live = new GameObject("SpineBakeEventFrames");
		try
		{
			var skeletonAnimation = live.AddComponent<SkeletonAnimation>();
			skeletonAnimation.skeletonDataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>("Assets/ScriptableObject/CakeRace_MenuButton_SkeletonData.asset");
			skeletonAnimation.Initialize(false);
			var liveFrames = new List<int>();
			currentFrame = 0;
			skeletonAnimation.state.Event += (state, trackIndex, record) =>
			{
				if (record.Data.Name == "LockBreak")
				{
					liveFrames.Add(currentFrame);
				}
			};
			skeletonAnimation.skeleton.SetToSetupPose();
			skeletonAnimation.state.SetAnimation(0, animation, false);
			skeletonAnimation.Update(0f);
			var instance = new GameObject("SpineBakePackedEventFrames");
			var playback = instance.AddComponent<SpineCompactPlayback>();
			var packedFrames = new List<int>();
			int packedFrame = 0;
			playback.EventFired += record =>
			{
				if (record.Name == "LockBreak")
				{
					packedFrames.Add(packedFrame);
				}
			};
			playback.Configure(SpineCompactFormat.Pack(new[] { clip }), clip.Name, false);
			playback.Play(clip.Name);
			int frames = Mathf.CeilToInt(animation.Duration * 60f) + 2;
			for (int frame = 1; frame <= frames; frame++)
			{
				currentFrame = frame;
				skeletonAnimation.Update(1f / 60f);
				packedFrame = frame;
				playback.Tick(1f / 60f);
			}
			UnityEngine.Object.DestroyImmediate(instance);
			instance = null;
			if (liveFrames.Count == 0)
			{
				return "Events " + animationName + ": live AnimationState fired no LockBreak";
			}
			if (liveFrames.Count != packedFrames.Count)
			{
				return "Events " + animationName + ": live fired " + liveFrames.Count + " LockBreak frames, packed " + packedFrames.Count;
			}
			for (int i = 0; i < liveFrames.Count; i++)
			{
				if (liveFrames[i] != packedFrames[i])
				{
					return "Events " + animationName + ": LockBreak frame " + liveFrames[i] + " live, " + packedFrames[i] + " packed";
				}
			}
			return null;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(live);
		}
	}

	private static int currentFrame;

	private static string RunPackedEvents(SpineCompactClipData clip, string label)
	{
		var instance = new GameObject("SpineBakeEventProbe");
		try
		{
			var playback = instance.AddComponent<SpineCompactPlayback>();
			var fired = new List<string>();
			playback.EventFired += record => fired.Add(record.Name);
			playback.Configure(SpineCompactFormat.Pack(new[] { clip }), clip.Name, false);
			playback.Play(clip.Name);
			float total = clip.Loop ? 1.02f : clip.Duration + 0.05f;
			for (float time = 0f; time < total; time += 1f / 60f)
			{
				playback.Tick(1f / 60f);
			}
			var expected = new List<string>();
			if (clip.Loop)
			{
				expected.Add("head");
				expected.Add("tail");
				expected.Add("head");
			}
			else
			{
				foreach (SpineCompactEvent record in clip.Events)
				{
					expected.Add(record.Name);
				}
			}
			if (fired.Count != expected.Count)
			{
				return label + ": fired " + fired.Count + " events (" + string.Join(",", fired) + "), expected " + expected.Count + " (" + string.Join(",", expected) + ")";
			}
			for (int i = 0; i < expected.Count; i++)
			{
				if (fired[i] != expected[i])
				{
					return label + ": event " + i + " is " + fired[i] + ", expected " + expected[i];
				}
			}
			return null;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(instance);
		}
	}

	private static string CheckLoopThroughUpdate()
	{
		const string dataPath = "Assets/ScriptableObject/ElPorkado_SkeletonData.asset";
		const string prefabPath = "Assets/SpineBaked/ElPorkado/ElPorkado_Baked.prefab";
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(dataPath);
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
		if (dataAsset == null || prefab == null)
		{
			return "Loop: missing ElPorkado assets";
		}
		SkeletonData data = dataAsset.GetSkeletonData(false);
		Animation animation = data.FindAnimation("ElPorkado_Idle");
		Scene preview = EditorSceneManager.NewPreviewScene();
		GameObject instance = UnityEngine.Object.Instantiate(prefab);
		SceneManager.MoveGameObjectToScene(instance, preview);
		foreach (SkeletonUtilityBone staleFollower in instance.GetComponentsInChildren<SkeletonUtilityBone>(true))
		{
			UnityEngine.Object.DestroyImmediate(staleFollower);
		}
		foreach (SkeletonUtility staleUtility in instance.GetComponentsInChildren<SkeletonUtility>(true))
		{
			UnityEngine.Object.DestroyImmediate(staleUtility);
		}
		foreach (SkeletonAnimation staleAnimation in instance.GetComponentsInChildren<SkeletonAnimation>(true))
		{
			UnityEngine.Object.DestroyImmediate(staleAnimation);
		}
		try
		{
			var playback = instance.GetComponent<SpineCompactPlayback>();
			if (playback == null || animation.Duration <= 0f)
			{
				return "Loop: tile playback or clip duration is missing";
			}
			for (int i = 0; i < 480; i++)
			{
				playback.Tick(1f / 60f);
			}
			float expected = Mathf.Repeat(8f, animation.Duration);
			if (Mathf.Abs(playback.ClipTime - expected) > 0.05f)
			{
				return string.Format(CultureInfo.InvariantCulture, "Loop: after 8 s Update path time is {0:R}, expected {1:R} (duration {2:R})", playback.ClipTime, expected, animation.Duration);
			}
			float before = playback.ClipTime;
			playback.Tick(1f / 60f);
			if (playback.ClipTime <= before || playback.ClipTime >= animation.Duration)
			{
				return string.Format(CultureInfo.InvariantCulture, "Loop: Update path did not keep moving after the seam (before {0:R}, after {1:R})", before, playback.ClipTime);
			}
			SpineBakedRenderer animated = null;
			foreach (SpineBakedRenderer candidate in instance.GetComponentsInChildren<SpineBakedRenderer>(true))
			{
				if (candidate.SlotName == "GoldenPig_Body")
				{
					animated = candidate;
					break;
				}
			}
			if (animated == null)
			{
				return "Loop: animated renderer missing";
			}
			Vector3[] first = animated.GetDeformedVertices();
			for (int i = 0; i < 120; i++)
			{
				playback.Tick(1f / 60f);
			}
			Vector3[] later = animated.GetDeformedVertices();
			bool moved = false;
			for (int i = 0; i < first.Length; i++)
			{
				if (Vector2.Distance(new Vector2(first[i].x, first[i].y), new Vector2(later[i].x, later[i].y)) > 1e-4f)
				{
					moved = true;
					break;
				}
			}
			if (!moved)
			{
				return "Loop: pose did not advance after the seam";
			}
			Debug.Log(string.Format(CultureInfo.InvariantCulture, "Spine bake parity loop: t={0:R}, pose advanced after the seam", playback.ClipTime));
			return null;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(instance);
			EditorSceneManager.ClosePreviewScene(preview);
		}
	}

	private static string CheckAttachmentLoop()
	{
		const string dataPath = "Assets/ScriptableObject/ElPorkado_SkeletonData.asset";
		const string prefabPath = "Assets/SpineBaked/ElPorkado/ElPorkado_Baked.prefab";
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(dataPath);
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
		if (dataAsset == null || prefab == null)
		{
			return "Attachment loop: missing ElPorkado assets";
		}
		SkeletonData data = dataAsset.GetSkeletonData(false);
		Spine.Animation animation = data.FindAnimation("ElPorkado_Idle");
		if (animation == null)
		{
			return "Attachment loop: animation missing";
		}
		GameObject live = new GameObject("SpineBakeAttachmentLoop");
		Scene preview = EditorSceneManager.NewPreviewScene();
		GameObject instance = UnityEngine.Object.Instantiate(prefab);
		SceneManager.MoveGameObjectToScene(instance, preview);
		try
		{
			var skeletonAnimation = live.AddComponent<SkeletonAnimation>();
			skeletonAnimation.skeletonDataAsset = dataAsset;
			skeletonAnimation.Initialize(false);
			skeletonAnimation.skeleton.SetToSetupPose();
			skeletonAnimation.state.SetAnimation(0, animation, true);
			skeletonAnimation.Update(0f);
			var playback = instance.GetComponent<SpineCompactPlayback>();
			if (playback == null)
			{
				return "Attachment loop: playback missing";
			}
			playback.Play(animation.Name);
			var renderers = instance.GetComponentsInChildren<SpineBakedRenderer>(true);
			int frames = Mathf.CeilToInt(animation.Duration * 60f) * 3;
			for (int frame = 1; frame <= frames; frame++)
			{
				skeletonAnimation.Update(1f / 60f);
				playback.Tick(1f / 60f);
				for (int slotIndex = 0; slotIndex < skeletonAnimation.skeleton.Slots.Count; slotIndex++)
				{
					Slot slot = skeletonAnimation.skeleton.Slots.Items[slotIndex];
					string active = slot.Attachment != null ? slot.Attachment.Name : string.Empty;
					foreach (SpineBakedRenderer renderer in renderers)
					{
						if (renderer.SlotIndex != slotIndex)
						{
							continue;
						}
						MeshRenderer mesh = renderer.GetComponent<MeshRenderer>();
						bool enabled = mesh != null && mesh.enabled;
						bool expected = string.Equals(renderer.AttachmentName, active, StringComparison.Ordinal);
						if (enabled != expected)
						{
							return string.Format(CultureInfo.InvariantCulture, "Attachment loop: frame {0} t={1:R} slot {2} enabled={3}, Spine has {4}", frame, playback.ClipTime, slot.Data.Name, enabled, active);
						}
					}
				}
			}
			Debug.Log("Spine bake parity attachments: 3 loops frame-exact");
			return null;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(live);
			UnityEngine.Object.DestroyImmediate(instance);
			EditorSceneManager.ClosePreviewScene(preview);
		}
	}

	private static string CheckBoneSemantics()
	{
		var firstKey = new SpineCompactBoneTrack
		{
			Path = "Bone",
			Kind = 0,
			DataX = 0f,
			DataY = 0f,
			Times = new[] { 1f, 2f },
			X = new[] { 10f, 10f },
			Y = new[] { 0f, 0f },
			CurveTypes = new byte[] { 0 },
			CurveOffsets = new[] { -1 },
			Curves = Array.Empty<float>(),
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
			DataRotation = 0f,
			Times = new[] { 0f, 1f },
			X = new[] { 170f, -170f },
			Y = Array.Empty<float>(),
			CurveTypes = new byte[] { 0 },
			CurveOffsets = new[] { -1 },
			Curves = Array.Empty<float>(),
		};
		var probe = new GameObject("SpineBakeBoneProbe");
		try
		{
			Transform bone = new GameObject("Bone").transform;
			bone.SetParent(probe.transform, false);
			var playback = probe.AddComponent<SpineCompactPlayback>();
			playback.Configure(SpineCompactFormat.Pack(new[] { BoneClip(rotation) }), "bone", false);
			playback.Play("bone");
			playback.Sample(0.5f);
			Bone reference = ReferenceBone(rotation, 0.5f);
			Quaternion expected = Quaternion.Euler(0f, 0f, reference.Rotation);
			if (!BitEqual(bone.localRotation, expected))
			{
				return string.Format(CultureInfo.InvariantCulture, "Bone rotation: shortest angle gave {0:R}, Spine gave {1:R}", bone.localRotation.eulerAngles.z, reference.Rotation);
			}
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(probe);
		}
		var translate = new SpineCompactBoneTrack
		{
			Path = "Bone",
			Kind = 0,
			DataX = 0.1f,
			DataY = 0f,
			Times = new[] { 0f, 1f },
			X = new[] { 0.2f, 0.3f },
			Y = new[] { 0f, 0f },
			CurveTypes = new byte[] { 0 },
			CurveOffsets = new[] { -1 },
			Curves = Array.Empty<float>(),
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
			Curves = Array.Empty<float>(),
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
		return new SpineCompactClipData
		{
			Name = "bone",
			Duration = 3f,
			Loop = false,
			Setup = new[]
			{
				new SpineCompactBoneSetup { Path = "Bone", Position = new Vector3(0f, 0f, 0f), Rotation = 0f, Scale = new Vector3(1f, 1f, 1f) },
			},
			Bones = new[] { track },
			Ears = Array.Empty<SpineCompactEarTrack>(),
			Followers = Array.Empty<SpineCompactFollowerTrack>(),
			Slots = Array.Empty<SpineCompactSlotTrack>(),
			Colors = Array.Empty<SpineCompactColorTrack>(),
			FollowerSetup = Array.Empty<SpineCompactTransformSetup>(),
			CurveCatalog = Array.Empty<float>(),
			Geometry = Array.Empty<SpineCompactGeometry>(),
			Events = Array.Empty<SpineCompactEvent>(),
		};
	}

	private static string RunBoneProbe(string label, SpineCompactBoneTrack track, string channel, bool exact = false)
	{
		var probe = new GameObject("SpineBakeBoneProbe");
		try
		{
			Transform bone = new GameObject("Bone").transform;
			bone.SetParent(probe.transform, false);
			var playback = probe.AddComponent<SpineCompactPlayback>();
			playback.Configure(SpineCompactFormat.Pack(new[] { BoneClip(track) }), "bone", false);
			playback.Play("bone");
			if (label == "first key")
			{
				bone.localPosition = new Vector3(7f, 0f, 0f);
				playback.Sample(0.5f);
				if (bone.localPosition.x != 7f)
				{
					return label + ": position before first key was overwritten";
				}
				return null;
			}
			playback.Sample(0.5f);
			float actual = channel == "position" ? bone.localPosition.x : bone.localScale.x;
			Bone reference = ReferenceBone(track, 0.5f);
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


	private static string CheckNoDrawOrder(Animation animation, string label)
	{
		foreach (Timeline timeline in animation.Timelines)
		{
			if (timeline is DrawOrderTimeline)
			{
				return label + ": draw-order timelines are not baked";
			}
		}
		return null;
	}

	private static Dictionary<int, HashSet<float>> ColorStepTimes(Animation animation)
	{
		var result = new Dictionary<int, HashSet<float>>();
		foreach (Timeline timeline in animation.Timelines)
		{
			if (!(timeline is ColorTimeline color))
			{
				continue;
			}
			if (!result.TryGetValue(color.SlotIndex, out HashSet<float> steps))
			{
				steps = new HashSet<float>();
				result[color.SlotIndex] = steps;
			}
			for (int i = 0; i < color.FrameCount - 1; i++)
			{
				if (color.GetCurveType(i) == 1f)
				{
					float time = color.Frames[(i + 1) * 5];
					if (time > 0f && time < animation.Duration)
					{
						steps.Add(time);
					}
				}
			}
		}
		return result;
	}

	private static string CheckColorsAtTime(Skeleton skeleton, SpineBakedRenderer[] renderers, float time, Dictionary<int, HashSet<float>> colorSteps)
	{
		foreach (KeyValuePair<int, HashSet<float>> pair in colorSteps)
		{
			if (NearStep(time, pair.Value))
			{
				continue;
			}
			Slot slot = skeleton.Slots.Items[pair.Key];
			if (slot.Attachment == null)
			{
				continue;
			}
			SpineBakedRenderer baked = null;
			foreach (SpineBakedRenderer candidate in renderers)
			{
				if (candidate.SlotIndex == pair.Key && candidate.GetComponent<MeshRenderer>().enabled)
				{
					baked = candidate;
					break;
				}
			}
			if (baked == null)
			{
				return "ElPorkado: no enabled baked renderer for colour slot " + pair.Key + " at " + time.ToString("R", CultureInfo.InvariantCulture);
			}
			Color32[] colors = baked.GetDeformedColors();
			if (colors == null || colors.Length == 0)
			{
				return "ElPorkado: colour slot " + pair.Key + " has no baked colour at " + time.ToString("R", CultureInfo.InvariantCulture);
			}
			Color expected = SpineBaker.GetColor(skeleton, slot, slot.Attachment);
			Color32 expected32 = expected;
			Color32 actual = colors[0];
			if (Mathf.Abs(actual.r - expected32.r) > 1 || Mathf.Abs(actual.g - expected32.g) > 1 || Mathf.Abs(actual.b - expected32.b) > 1 || Mathf.Abs(actual.a - expected32.a) > 1)
			{
				return string.Format(CultureInfo.InvariantCulture, "ElPorkado: colour slot {0} at t={1:R} is rgba({2},{3},{4},{5}), expected ({6},{7},{8},{9})", pair.Key, time, actual.r, actual.g, actual.b, actual.a, expected32.r, expected32.g, expected32.b, expected32.a);
			}
		}
		return null;
	}

	private static bool NearStep(float time, HashSet<float> steps)
	{
		foreach (float step in steps)
		{
			if (Mathf.Abs(time - step) <= SpineBakeAcceptance.StepProbe * 4f)
			{
				return true;
			}
		}
		return false;
	}

	private static string CheckColorSteps(GameObject instance, SkeletonData data, Animation animation, SpineCompactPlayback playback)
	{
		const float probe = SpineBakeAcceptance.StepProbe;
		var skeleton = new Skeleton(data);
		skeleton.SetSkin(data.FindSkin("default"));
		int transitions = 0;
		foreach (Timeline timeline in animation.Timelines)
		{
			if (!(timeline is ColorTimeline color))
			{
				continue;
			}
			float[] frames = color.Frames;
			for (int i = 0; i < color.FrameCount - 1; i++)
			{
				if (color.GetCurveType(i) != 1f)
				{
					continue;
				}
				float time = frames[(i + 1) * 5];
				if (time <= 0f || time >= animation.Duration)
				{
					continue;
				}
				float beforeTime = Mathf.Max(0f, time - probe);
				float afterTime = Mathf.Min(animation.Duration, time + probe);
				Color before = ReferenceColor(skeleton, animation, color.SlotIndex, beforeTime);
				Color after = ReferenceColor(skeleton, animation, color.SlotIndex, afterTime);
				if (ColorDistance(before, after) <= 0.1f)
				{
					continue;
				}
				string error = CheckBakedColor(instance, playback, color.SlotIndex, beforeTime, before, "before");
				if (error != null)
				{
					return error;
				}
				error = CheckBakedColor(instance, playback, color.SlotIndex, afterTime, after, "after");
				if (error != null)
				{
					return error;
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

	private static Color ReferenceColor(Skeleton skeleton, Animation animation, int slotIndex, float time)
	{
		skeleton.SetToSetupPose();
		animation.Apply(skeleton, Mathf.Max(0f, time - 1f / 60f), time, true, null);
		skeleton.UpdateWorldTransform();
		Slot slot = skeleton.Slots.Items[slotIndex];
		return SpineBaker.GetColor(skeleton, slot, slot.Attachment);
	}

	private static string CheckBakedColor(GameObject instance, SpineCompactPlayback playback, int slotIndex, float time, Color expectedColor, string side)
	{
		playback.Sample(time);
		SpineBakedRenderer found = null;
		foreach (SpineBakedRenderer renderer in instance.GetComponentsInChildren<SpineBakedRenderer>(true))
		{
			if (renderer.SlotIndex == slotIndex && renderer.GetComponent<MeshRenderer>().enabled)
			{
				found = renderer;
				break;
			}
		}
		if (found == null)
		{
			return "ElPorkado: no enabled baked renderer for colour slot " + slotIndex + " " + side + " " + time.ToString("R", CultureInfo.InvariantCulture);
		}
		Color32[] colors = found.GetDeformedColors();
		if (colors == null || colors.Length == 0)
		{
			return "ElPorkado: colour slot " + slotIndex + " has no baked colour " + side + " " + time.ToString("R", CultureInfo.InvariantCulture);
		}
		Color32 expected = expectedColor;
		Color32 actual = colors[0];
		if (Mathf.Abs(actual.r - expected.r) > 1 || Mathf.Abs(actual.g - expected.g) > 1 || Mathf.Abs(actual.b - expected.b) > 1 || Mathf.Abs(actual.a - expected.a) > 1)
		{
			return string.Format(CultureInfo.InvariantCulture, "ElPorkado: colour slot {0} {1} t={2:R} is rgba({3},{4},{5},{6}), expected ({7},{8},{9},{10})", slotIndex, side, time, actual.r, actual.g, actual.b, actual.a, expected.r, expected.g, expected.b, expected.a);
		}
		return null;
	}

	private static float ColorDistance(Color a, Color b)
	{
		return Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b), Mathf.Abs(a.a - b.a));
	}

	private static bool IsRenderBoundary(float time)
	{
		float frames = time * SpineBakeAcceptance.DiscreteFrameRate;
		return Mathf.Abs(frames - Mathf.Round(frames)) < 1e-3f;
	}

	private static List<float> SampleTimes(Animation animation, float rate, bool loop)
	{
		var times = new SortedSet<float>();
		float duration = animation.Duration;
		float step = 1f / rate;
		times.Add(0f);
		times.Add(duration);
		if (duration > 4e-4f)
		{
			times.Add(1e-4f);
			times.Add(duration - 1e-4f);
		}
		for (float t = 0f; t < duration; t += step)
		{
			times.Add(t);
		}
		for (float t = step * 0.5f; t < duration; t += step)
		{
			times.Add(t);
		}
		var random = new System.Random(20261130);
		for (int i = 0; i < 128; i++)
		{
			times.Add((float)random.NextDouble() * duration);
		}
		foreach (Timeline timeline in animation.Timelines)
		{
			float[] frames = GetFrames(timeline);
			if (frames == null)
			{
				continue;
			}
			foreach (float frame in frames)
			{
				if (frame >= 0f && frame <= duration)
				{
					times.Add(frame);
				}
			}
		}
		return new List<float>(times);
	}

	private static float[] GetFrames(Timeline timeline)
	{
		switch (timeline)
		{
			case AttachmentTimeline attachment:
				return attachment.Frames;
			case ColorTimeline color:
				return SampleEvery(color.Frames, 5);
			case DrawOrderTimeline drawOrder:
				return drawOrder.Frames;
			case EventTimeline eventTimeline:
				return eventTimeline.Frames;
			case RotateTimeline rotate:
				return rotate.Frames;
			case TranslateTimeline translate:
				return SampleEvery(translate.Frames, 3);
			default:
				return null;
		}
	}

	private static float[] SampleEvery(float[] source, int stride)
	{
		var result = new float[source.Length / stride];
		for (int i = 0; i < result.Length; i++)
		{
			result[i] = source[i * stride];
		}
		return result;
	}

	private static string CheckDiscreteState(Skeleton skeleton, Dictionary<string, SpineBakedRenderer> byKey, float time, string label)
	{
		for (int s = 0; s < skeleton.Slots.Count; s++)
		{
			Slot slot = skeleton.Slots.Items[s];
			string expected = slot.Attachment != null ? slot.Attachment.Name : string.Empty;
			int enabled = 0;
			string enabledName = string.Empty;
			foreach (KeyValuePair<string, SpineBakedRenderer> pair in byKey)
			{
				if (!pair.Key.StartsWith(slot.Data.Name + "/", StringComparison.Ordinal))
				{
					continue;
				}
				if (pair.Value.GetComponent<MeshRenderer>().enabled)
				{
					enabled++;
					enabledName = pair.Value.AttachmentName ?? string.Empty;
				}
			}
			if (expected.Length == 0)
			{
				if (enabled != 0)
				{
					return label + ": slot " + slot.Data.Name + " has " + enabled + " enabled renderers at " + time.ToString("R", CultureInfo.InvariantCulture) + ", expected none";
				}
			}
			else if (enabled != 1 || enabledName != expected)
			{
				return label + ": slot " + slot.Data.Name + " has " + enabled + " renderers ('" + enabledName + "') at " + time.ToString("R", CultureInfo.InvariantCulture) + ", expected '" + expected + "'";
			}
		}
		return null;
	}

	private static string CheckBatchEndpoints(string name, SkeletonData data, SpineCompactPlayback playback, Dictionary<string, SpineBakedRenderer> byKey)
	{
		var skeleton = new Skeleton(data);
		skeleton.SetSkin(data.DefaultSkin);
		foreach (Spine.Animation animation in data.Animations)
		{
			if (animation.Duration <= 0f) continue;
			playback.PlayClip(animation.Name, false);
			foreach (float time in new[] { animation.Duration, animation.Duration + 1f / 60f, animation.Duration + 0.25f })
			{
				skeleton.SetToSetupPose();
				animation.Apply(skeleton, Mathf.Max(0f, time - 1f / 60f), time, false, null);
				skeleton.UpdateWorldTransform();
				playback.Sample(time);
				for (int s = 0; s < skeleton.Slots.Count; s++)
				{
					Slot slot = skeleton.Slots.Items[s];
					if (!(slot.Attachment is RegionAttachment region)) continue;
					string key = slot.Data.Name + "/" + region.Name;
					if (!byKey.TryGetValue(key, out SpineBakedRenderer baked)) continue;
					float[] world = new float[8];
					region.ComputeWorldVertices(slot.Bone, world);
					Vector3[] actual = baked.GetDeformedVertices();
					var expected = new[]
					{
						new Vector2(world[0], world[1]),
						new Vector2(world[6], world[7]),
						new Vector2(world[2], world[3]),
						new Vector2(world[4], world[5]),
					};
					for (int i = 0; i < 4; i++)
					{
						if (Vector2.Distance(expected[i], new Vector2(actual[i].x, actual[i].y)) > 0.5f / SpineBakeAcceptance.TilePixelsPerUnit)
						{
							return name + ": non-loop vertex mismatch at " + animation.Name + " t=" + time.ToString("R", CultureInfo.InvariantCulture) + " " + key;
						}
					}

				}
			}
		}
		return null;
	}

	private static string CheckTileColor()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/EpisodeButtonMM.prefab");
		if (prefab == null)
		{
			return "Tile colour: missing EpisodeButtonMM prefab";
		}
		GameObject instance = UnityEngine.Object.Instantiate(prefab);
		try
		{
			Transform animation = instance.transform.Find("EpisodeAnimation");
			SpineCompactPlayback playback = animation != null ? animation.GetComponent<SpineCompactPlayback>() : null;
			SpineBakedRenderer shock = null;
			foreach (SpineBakedRenderer renderer in instance.GetComponentsInChildren<SpineBakedRenderer>(true))
			{
				if (renderer.SlotName == "Shock")
				{
					shock = renderer;
					break;
				}
			}
			if (playback == null || shock == null)
			{
				return "Tile colour: missing compact playback or Shock renderer";
			}
			if (!shock.AnimateColor)
			{
				return "Tile colour: Shock renderer lost AnimateColor";
			}
			Transform root = animation.Find("Root");
			if (root == null)
			{
				return "Tile colour: missing Root";
			}
			Vector3 before = root.localPosition;
			playback.PlayDeferred("ElPorkado_Idle");
			if (root.localPosition != before)
			{
				return "Tile deferred Play touched the pose before Update";
			}
			playback.Play("ElPorkado_Idle");
			playback.Sample(4.87f);
			Color flash = shock.Color;
			playback.Sample(5.23f);
			Color faded = shock.Color;
			if (flash == Color.white || faded.a >= flash.a)
			{
				return string.Format(CultureInfo.InvariantCulture, "Tile colour: flash={0} faded={1}", flash, faded);
			}
			return null;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(instance);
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
			ConfigureLiveFollower(rootBone, utility, animation.skeleton, "root", true, true, true);
			var shakeFollower = new GameObject("BN_Shake");
			shakeFollower.transform.SetParent(rootFollower.transform, false);
			var shakeBone = shakeFollower.AddComponent<SkeletonUtilityBone>();
			ConfigureLiveFollower(shakeBone, utility, animation.skeleton, "BN_Shake", true, true, true);
			Transform bakedRootFollower = bakedRoot.transform.Find("SkeletonUtility-Root/root");
			Transform bakedShakeFollower = bakedRoot.transform.Find("SkeletonUtility-Root/root/BN_Shake");
			if (bakedRootFollower == null || bakedShakeFollower == null)
			{
				return "Wheel: missing baked follower transforms";
			}
			SkeletonData data = dataAsset.GetSkeletonData(false);
			foreach (string name in new[] { "PopUp", "Shake" })
			{
				Spine.Animation current = data.FindAnimation(name);
				if (current == null)
				{
					return "Wheel: missing live follower animation " + name;
				}
				animation.skeleton.SetToSetupPose();
				animation.state.ClearTracks();
				animation.state.SetAnimation(0, current, false);
				animation.Update(0f);
				rootBone.DoUpdate();
				shakeBone.DoUpdate();
				playback.Play(name);
				string compare = CompareLiveFollower(name, 0f, rootFollower.transform, shakeFollower.transform, bakedRootFollower, bakedShakeFollower);
				if (compare != null)
				{
					return compare;
				}
				int steps = Mathf.CeilToInt(current.Duration * 60f);
				for (int i = 1; i <= steps; i++)
				{
					animation.Update(1f / 60f);
					rootBone.DoUpdate();
					shakeBone.DoUpdate();
					playback.Tick(1f / 60f);
					compare = CompareLiveFollower(name, animation.state.GetCurrent(0).Time, rootFollower.transform, shakeFollower.transform, bakedRootFollower, bakedShakeFollower);
					if (compare != null)
					{
						return compare;
					}
				}
			}
			// The real transition: PopUp is partly through, then Shake replaces
			// it on the same track and must inherit the current follower pose.
			animation.skeleton.SetToSetupPose();
			animation.state.ClearTracks();
			animation.state.SetAnimation(0, "PopUp", false);
			animation.Update(0f);
			playback.Play("PopUp");
			for (int i = 0; i < 15; i++)
			{
				animation.Update(1f / 60f);
				rootBone.DoUpdate();
				shakeBone.DoUpdate();
				playback.Tick(1f / 60f);
			}
			animation.state.ClearTracks();
			animation.state.SetAnimation(0, "Shake", false);
			animation.Update(0f);
			rootBone.DoUpdate();
			shakeBone.DoUpdate();
			playback.Play("Shake", false);
			string transition = CompareLiveFollower("PopUp->Shake", 0f, rootFollower.transform, shakeFollower.transform, bakedRootFollower, bakedShakeFollower);
			if (transition != null)
			{
				return transition;
			}
			int shakeSteps = Mathf.CeilToInt(data.FindAnimation("Shake").Duration * 60f);
			for (int i = 1; i <= shakeSteps; i++)
			{
				animation.Update(1f / 60f);
				rootBone.DoUpdate();
				shakeBone.DoUpdate();
				playback.Tick(1f / 60f);
				transition = CompareLiveFollower("PopUp->Shake", animation.state.GetCurrent(0) != null ? animation.state.GetCurrent(0).Time : 0f, rootFollower.transform, shakeFollower.transform, bakedRootFollower, bakedShakeFollower);
				if (transition != null)
				{
					return transition;
				}
			}
			// The real cross-fade: PopUp is running, Shake is queued with Spine's
			// AddAnimation and the compact playback uses the real 0.2 s mix.
			foreach (int startFrame in new[] { 10, 15, 20, 25, 35, 45 })
			{
				animation.skeleton.SetToSetupPose();
				animation.state.ClearTracks();
				animation.state.SetAnimation(0, "PopUp", false);
				animation.Update(0f);
				rootBone.DoUpdate();
				shakeBone.DoUpdate();
				playback.Play("PopUp");
				for (int i = 0; i < startFrame; i++)
				{
					animation.Update(1f / 60f);
					rootBone.DoUpdate();
					shakeBone.DoUpdate();
					playback.Tick(1f / 60f);
				}
				animation.state.AddAnimation(0, "Shake", false, 0f);
				playback.AddAnimation("Shake", false, 0f, 0.2f);
				for (int i = 0; i < 60; i++)
				{
					animation.Update(1f / 60f);
					rootBone.DoUpdate();
					shakeBone.DoUpdate();
					playback.Tick(1f / 60f);
					TrackEntry entry = animation.state.GetCurrent(0);
					if (entry != null && entry.Time > 0f)
					{
						string mix = CompareLiveFollower("mix@frame " + startFrame, entry.Time, rootFollower.transform, shakeFollower.transform, bakedRootFollower, bakedShakeFollower);
						if (mix != null)
						{
							return mix;
						}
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


	private static void ConfigureLiveFollower(SkeletonUtilityBone follower, SkeletonUtility utility, Skeleton skeleton, string boneName, bool position, bool rotation, bool scale)
	{
		follower.skeletonUtility = utility;
		follower.boneName = boneName;
		follower.mode = SkeletonUtilityBone.Mode.Follow;
		follower.position = position;
		follower.rotation = rotation;
		follower.scale = scale;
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
			string diagnostic = string.Format(CultureInfo.InvariantCulture,
				"root.pos live={0:R},{1:R} bits={2:X8},{3:X8} baked={4:R},{5:R} bits={6:X8},{7:X8}; shake.pos live={8:R},{9:R} bits={10:X8},{11:X8} baked={12:R},{13:R} bits={14:X8},{15:X8}; root.rot live={16:R} baked={17:R}; shake.rot live={18:R} baked={19:R}; root.scale live={20:R},{21:R} baked={22:R},{23:R}; shake.scale live={24:R},{25:R} baked={26:R},{27:R}",
				root.localPosition.x, root.localPosition.y, BitConverter.SingleToInt32Bits(root.localPosition.x), BitConverter.SingleToInt32Bits(root.localPosition.y),
				bakedRoot.localPosition.x, bakedRoot.localPosition.y, BitConverter.SingleToInt32Bits(bakedRoot.localPosition.x), BitConverter.SingleToInt32Bits(bakedRoot.localPosition.y),
				shake.localPosition.x, shake.localPosition.y, BitConverter.SingleToInt32Bits(shake.localPosition.x), BitConverter.SingleToInt32Bits(shake.localPosition.y),
				bakedShake.localPosition.x, bakedShake.localPosition.y, BitConverter.SingleToInt32Bits(bakedShake.localPosition.x), BitConverter.SingleToInt32Bits(bakedShake.localPosition.y),
				root.localRotation.eulerAngles.z, bakedRoot.localRotation.eulerAngles.z, shake.localRotation.eulerAngles.z, bakedShake.localRotation.eulerAngles.z,
				root.localScale.x, root.localScale.y, bakedRoot.localScale.x, bakedRoot.localScale.y,
				shake.localScale.x, shake.localScale.y, bakedShake.localScale.x, bakedShake.localScale.y);
			return string.Format(CultureInfo.InvariantCulture, "Wheel: live follower differs at {0} t={1:R}; {2}", animationName, time, diagnostic);
		}
		return null;
	}

	private static bool BitEqual(Vector3 left, Vector3 right)
	{
		return BitEqual(left.x, right.x) && BitEqual(left.y, right.y) && BitEqual(left.z, right.z);
	}

	private static bool BitEqual(Quaternion left, Quaternion right)
	{
		return BitEqual(left.x, right.x) && BitEqual(left.y, right.y) && BitEqual(left.z, right.z) && BitEqual(left.w, right.w);
	}

	private static bool BitEqual(float left, float right)
	{
		return BitConverter.SingleToInt32Bits(left) == BitConverter.SingleToInt32Bits(right);
	}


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
