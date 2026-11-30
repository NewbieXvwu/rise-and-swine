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
		return RunEvents();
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
			string eventError = CheckNoEvents(animation, "ElPorkado");
			if (eventError != null)
			{
				return eventError;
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
					if (IsRenderBoundary(time))
					{
						string boneError = CheckFollower(instance, skeleton, "root", "SkeletonUtility-Root/root");
						if (boneError != null)
						{
							return boneError;
						}
						boneError = CheckFollower(instance, skeleton, "BN_Shake", "SkeletonUtility-Root/root/BN_Shake");
						if (boneError != null)
						{
							return boneError;
						}
					}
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
		foreach (Animation animation in data.Animations)
		{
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
			if (reference.Count == 0)
			{
				continue;
			}
			reference.Sort((a, b) => a.Time.CompareTo(b.Time));
			SpineBaker.SpineBakeStats stats;
			AnimationClip clip = SpineBaker.BakeClip(data, animation, data.DefaultSkin.Name, false, 60f, null, out stats);
			try
			{
				if (clip.events.Length != reference.Count)
				{
					return "Events: " + animation.Name + " has " + clip.events.Length + " clip events, expected " + reference.Count;
				}
				for (int i = 0; i < reference.Count; i++)
				{
					AnimationEvent clipEvent = clip.events[i];
					SpineEvent source = reference[i];
					if (clipEvent.functionName != source.Data.Name || Mathf.Abs(clipEvent.time - source.Time) > SpineBakeAcceptance.EventTimeTolerance || clipEvent.intParameter != source.Int || Mathf.Abs(clipEvent.floatParameter - source.Float) > SpineBakeAcceptance.EventTimeTolerance || clipEvent.stringParameter != (source.String ?? string.Empty))
					{
						return string.Format(CultureInfo.InvariantCulture, "Events: {0}[{1}] is {2}@{3:R} ({4},{5},'{6}'), expected {7}@{8:R} ({9},{10},'{11}')", animation.Name, i, clipEvent.functionName, clipEvent.time, clipEvent.intParameter, clipEvent.floatParameter, clipEvent.stringParameter, source.Data.Name, source.Time, source.Int, source.Float, source.String);
					}
				}
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(clip);
			}
			Debug.Log("Spine bake parity events: " + animation.Name + " " + reference.Count + " events in order");
			return null;
		}
		return "Events: no animation with authored events was found";
	}

	private static string CheckNoEvents(Animation animation, string label)
	{
		foreach (Timeline timeline in animation.Timelines)
		{
			if (timeline is EventTimeline)
			{
				return label + ": events are not stored by the compact pilot";
			}
		}
		return null;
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

	private static string CheckLiveFollowers(GameObject bakedRoot, SkeletonDataAsset dataAsset, SpineCompactPlayback playback)
	{
		GameObject liveRoot = new GameObject("SpineBakeLiveFollower");
		try
		{
			var animation = liveRoot.AddComponent<SkeletonAnimation>();
			animation.skeletonDataAsset = dataAsset;
			animation.Initialize(false);
			if (animation.skeleton == null)
			{
				return "Wheel: could not initialise the live SkeletonAnimation";
			}
			var utility = liveRoot.AddComponent<SkeletonUtility>();
			utility.skeletonRenderer = animation;
			utility.skeletonAnimation = animation;
			var rootFollower = new GameObject("root");
			rootFollower.transform.SetParent(liveRoot.transform, false);
			var rootBone = rootFollower.AddComponent<SkeletonUtilityBone>();
			ConfigureLiveFollower(rootBone, utility, animation.skeleton, "root", true, true);
			var shakeFollower = new GameObject("BN_Shake");
			shakeFollower.transform.SetParent(rootFollower.transform, false);
			var shakeBone = shakeFollower.AddComponent<SkeletonUtilityBone>();
			ConfigureLiveFollower(shakeBone, utility, animation.skeleton, "BN_Shake", true, false);
			Transform bakedRootFollower = bakedRoot.transform.Find("SkeletonUtility-Root/root");
			Transform bakedShakeFollower = bakedRoot.transform.Find("SkeletonUtility-Root/root/BN_Shake");
			if (bakedRootFollower == null || bakedShakeFollower == null)
			{
				return "Wheel: missing baked follower transforms";
			}
			Spine.Animation popUp = dataAsset.GetSkeletonData(false).FindAnimation("PopUp");
			Spine.Animation shake = dataAsset.GetSkeletonData(false).FindAnimation("Shake");
			foreach (Spine.Animation current in new[] { popUp, shake })
			{
				if (current == null)
				{
					return "Wheel: missing live follower animation";
				}
				playback.Play(current.Name);
				foreach (float time in SampleTimes(current, 60f, false))
				{
					animation.skeleton.SetToSetupPose();
					current.Apply(animation.skeleton, Mathf.Max(0f, time - 1f / 60f), time, false, null);
					animation.skeleton.UpdateWorldTransform();
					rootBone.DoUpdate();
					shakeBone.DoUpdate();
					playback.Sample(time);
					if (!BitEqual(rootFollower.transform.localPosition.y, bakedRootFollower.localPosition.y)
						|| !BitEqual(rootFollower.transform.localScale.y, bakedRootFollower.localScale.y)
						|| !BitEqual(shakeFollower.transform.localPosition.x, bakedShakeFollower.localPosition.x)
						|| !BitEqual(shakeFollower.transform.localPosition.y, bakedShakeFollower.localPosition.y))
					{
						return string.Format(CultureInfo.InvariantCulture, "Wheel: live follower differs at {0} t={1:R} (root y {2:R}/{3:R}, scale y {4:R}/{5:R}, shake {6:R},{7:R}/{8:R},{9:R})", current.Name, time, rootFollower.transform.localPosition.y, bakedRootFollower.localPosition.y, rootFollower.transform.localScale.y, bakedRootFollower.localScale.y, shakeFollower.transform.localPosition.x, shakeFollower.transform.localPosition.y, bakedShakeFollower.localPosition.x, bakedShakeFollower.localPosition.y);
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

	private static void ConfigureLiveFollower(SkeletonUtilityBone follower, SkeletonUtility utility, Skeleton skeleton, string boneName, bool position, bool scale)
	{
		follower.skeletonUtility = utility;
		follower.boneName = boneName;
		follower.mode = SkeletonUtilityBone.Mode.Follow;
		follower.position = position;
		follower.rotation = false;
		follower.scale = scale;
		follower.valid = true;
		follower.Reset();
		follower.bone = skeleton.FindBone(boneName);
	}

	private static bool BitEqual(float left, float right)
	{
		return BitConverter.SingleToInt32Bits(left) == BitConverter.SingleToInt32Bits(right);
	}

	private static string CheckFollower(GameObject instance, Skeleton skeleton, string boneName, string path)
	{
		Bone bone = skeleton.FindBone(boneName);
		Transform transform = instance.transform.Find(path);
		if (bone == null || transform == null)
		{
			return "Wheel: missing follower " + path;
		}
		float positionError = Vector2.Distance(new Vector2(transform.localPosition.x, transform.localPosition.y), new Vector2(bone.X, bone.Y));
		float rotationError = Mathf.Abs(Mathf.DeltaAngle(transform.localRotation.eulerAngles.z, bone.Rotation));
		float scaleError = Mathf.Max(Mathf.Abs(transform.localScale.x - bone.ScaleX), Mathf.Abs(transform.localScale.y - bone.ScaleY));
		// This is the coarse bone proxy. CheckLiveFollowers below drives a real
		// SkeletonAnimation plus SkeletonUtilityBone and compares the required
		// follower channels bit-for-bit at every sampled time.
		if (positionError > 1e-3f || rotationError > 1e-3f || scaleError > 1e-3f)
		{
			return string.Format(CultureInfo.InvariantCulture, "Wheel: follower {0} differs (pos {1:R}, rot {2:R}, scale {3:R})", path, positionError, rotationError, scaleError);
		}
		return null;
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
			if (transform.localPosition != record.localPosition || transform.localRotation != record.localRotation || transform.localScale != record.localScale)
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
