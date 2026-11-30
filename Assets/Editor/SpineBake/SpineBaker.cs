using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using RiseAndSwine.Modding;
using Spine;
using Spine.Unity;
using Animation = Spine.Animation;
using SpineEvent = Spine.Event;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Options for one baked skeleton. The baker is Editor-only; it uses the
/// checked-in Spine 3.4.02 runtime as the reference evaluator and writes
/// native clips, meshes and prefabs.
/// </summary>
public sealed class SpineBakeOptions
{
	public string OutputFolder;

	public float SampleRate = 60f;

	public string SkinName = "default";

	public bool Loop;

	public string DefaultAnimation;

	public string PrefabName;

	public bool AutoPlay = true;

	public bool AddSortingGroup = true;

	public int SortingLayerId;

	public int SortingOrder;
}

/// <summary>Result of one bake, used by the pilot scripts and the tests.</summary>
public sealed class SpineBakeResult
{
	public string PrefabPath;

	public readonly List<string> ClipPaths = new List<string>();

	public readonly List<string> MeshPaths = new List<string>();

	public int RendererCount;

	public int VertexCount;

	public float WorstDecompositionError;

	public override string ToString()
	{
		return string.Format(CultureInfo.InvariantCulture, "{0}: {1} clips, {2} meshes, {3} renderers, {4} vertices, worst affine error {5:R}", PrefabPath, ClipPaths.Count, MeshPaths.Count, RendererCount, VertexCount, WorstDecompositionError);
	}
}

/// <summary>
/// Bakes a SkeletonDataAsset into a native hierarchy, native region meshes and
/// nonlegacy AnimationClips. Region attachments are rigid; each attachment
/// variant gets its own MeshRenderer, switched by stepped m_Enabled curves.
/// Bone curves are sampled from the solved matrices so inheritScale/inheritRotation
/// and negative scales survive the Unity Transform decomposition.
/// </summary>
public static class SpineBaker
{
	private const float KeyEpsilon = 0.0001f;

	private const float ShearTolerance = 0.0005f;

	private const float PositionTolerance = 0.0005f;

	private const float RotationTolerance = 0.0005f;

	private const float ColourTolerance = 0.001f;

	private const float RefineTolerance = 0.0007f;

	public static SpineBakeResult BakeVisual(SkeletonDataAsset dataAsset, SpineBakeOptions options)
	{
		if (dataAsset == null)
		{
			throw new ArgumentNullException(nameof(dataAsset));
		}
		if (options == null || string.IsNullOrEmpty(options.OutputFolder))
		{
			throw new ArgumentException("An output folder is required.", nameof(options));
		}
		SkeletonData data = dataAsset.GetSkeletonData(false);
		if (data == null)
		{
			throw new InvalidOperationException("Could not load " + dataAsset.name + ".");
		}
		PrepareFolders(options.OutputFolder);
		var result = new SpineBakeResult();
		var root = new GameObject(string.IsNullOrEmpty(options.PrefabName) ? dataAsset.name + "_Baked" : options.PrefabName);
		try
		{
			var rig = CreateRig(root, data, options, null, result);
			BakeClips(rig, data, options, result);
			ConfigurePlayback(rig, options);
			string prefabPath = Path.Combine(options.OutputFolder, root.name + ".prefab").Replace('\\', '/');
			PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
			AssetDatabase.SaveAssets();
			result.PrefabPath = prefabPath;
			return result;
		}
		finally
		{
			Object.DestroyImmediate(root);
		}
	}

	/// <summary>
	/// Bakes onto an existing hierarchy whose bone transforms already mirror
	/// the Spine bone hierarchy (the loot wheel's SkeletonUtilityBone followers).
	/// The caller must remove the Spine components first.
	/// </summary>
	public static SpineBakeResult BakeOnto(GameObject root, SkeletonDataAsset dataAsset, SpineBakeOptions options, IDictionary<string, Transform> boneMap)
	{
		if (root == null)
		{
			throw new ArgumentNullException(nameof(root));
		}
		if (dataAsset == null)
		{
			throw new ArgumentNullException(nameof(dataAsset));
		}
		SkeletonData data = dataAsset.GetSkeletonData(false);
		if (data == null)
		{
			throw new InvalidOperationException("Could not load " + dataAsset.name + ".");
		}
		PrepareFolders(options.OutputFolder);
		var result = new SpineBakeResult();
		var rig = CreateRig(root, data, options, boneMap, result);
		BakeClips(rig, data, options, result);
		ConfigurePlayback(rig, options);
		string prefabPath = Path.Combine(options.OutputFolder, root.name + ".prefab").Replace('\\', '/');
		PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
		AssetDatabase.SaveAssets();
		result.PrefabPath = prefabPath;
		return result;
	}

	/// <summary>
	/// Bakes one animation into a clip asset. Exposed for the parity test and
	/// for callers that want to inspect a single clip.
	/// </summary>
	public static AnimationClip BakeClip(SkeletonData data, Animation animation, string skinName, bool loop, float sampleRate, string assetPath, out SpineBakeStats stats)
	{
		var options = new SpineBakeOptions
		{
			SampleRate = sampleRate,
			SkinName = skinName,
			Loop = loop,
		};
		stats = new SpineBakeStats();
		AnimationClip clip = BuildClip(data, animation, options, stats);
		if (!string.IsNullOrEmpty(assetPath))
		{
			AssetDatabase.CreateAsset(clip, assetPath);
		}
		return clip;
	}

	public sealed class SpineBakeStats
	{
		public int Samples;

		public int Vertices;

		public float WorstDecompositionError;
	}

	private sealed class Rig
	{
		public GameObject Root;

		public SkeletonData Data;

		public Skin Skin;

		public AnimationPlayback Playback;

		public readonly Dictionary<string, Transform> Bones = new Dictionary<string, Transform>(StringComparer.Ordinal);

		public readonly Dictionary<SlotAttachment, SpineBakedRenderer> Renderers = new Dictionary<SlotAttachment, SpineBakedRenderer>();

		public readonly Dictionary<int, List<Attachment>> Variants = new Dictionary<int, List<Attachment>>();

		public readonly Dictionary<int, Color> SetupColors = new Dictionary<int, Color>();

		public readonly Dictionary<int, bool> AnimatedColor = new Dictionary<int, bool>();

		public readonly Dictionary<int, bool> AnimatedAttachment = new Dictionary<int, bool>();

		public readonly List<string> ClipPaths = new List<string>();

		public readonly List<string> ClipNames = new List<string>();

		public readonly List<PlaybackWrapMode> ClipWraps = new List<PlaybackWrapMode>();

		public AnimationClip DefaultClip;

		public int SortingLayerId;

		public int SortingOrder;
	}

	private readonly struct SlotAttachment : IEquatable<SlotAttachment>
	{
		public readonly int SlotIndex;

		public readonly string AttachmentName;

		public SlotAttachment(int slotIndex, string attachmentName)
		{
			SlotIndex = slotIndex;
			AttachmentName = attachmentName;
		}

		public bool Equals(SlotAttachment other)
		{
			return SlotIndex == other.SlotIndex && string.Equals(AttachmentName, other.AttachmentName, StringComparison.Ordinal);
		}

		public override bool Equals(object obj)
		{
			return obj is SlotAttachment other && Equals(other);
		}

		public override int GetHashCode()
		{
			return (SlotIndex * 397) ^ (AttachmentName != null ? AttachmentName.GetHashCode() : 0);
		}
	}

	private static Rig CreateRig(GameObject root, SkeletonData data, SpineBakeOptions options, IDictionary<string, Transform> boneMap, SpineBakeResult result)
	{
		var rig = new Rig
		{
			Root = root,
			Data = data,
			Skin = FindSkin(data, options.SkinName),
			SortingLayerId = options.SortingLayerId,
			SortingOrder = options.SortingOrder,
		};
		var setup = new Skeleton(data);
		setup.SetSkin(rig.Skin);
		setup.SetToSetupPose();
		setup.UpdateWorldTransform();
		CollectVariants(rig, setup, options);
		CreateBones(rig, setup, boneMap, result);
		CreateRenderers(rig, setup, options, result);
		rig.Playback = root.GetComponent<AnimationPlayback>();
		if (rig.Playback == null)
		{
			rig.Playback = root.AddComponent<AnimationPlayback>();
		}
		if (options.AddSortingGroup)
		{
			SortingGroup group = root.GetComponent<SortingGroup>();
			if (group == null)
			{
				group = root.AddComponent<SortingGroup>();
			}
			group.sortingLayerID = rig.SortingLayerId;
			group.sortingOrder = rig.SortingOrder;
		}
		return rig;
	}

	private static Skin FindSkin(SkeletonData data, string skinName)
	{
		Skin skin = string.IsNullOrEmpty(skinName) ? data.DefaultSkin : data.FindSkin(skinName);
		if (skin == null)
		{
			throw new InvalidOperationException("Skin '" + skinName + "' was not found in " + data.Name + ".");
		}
		return skin;
	}

	private static void CollectVariants(Rig rig, Skeleton setup, SpineBakeOptions options)
	{
		SkeletonData data = rig.Data;
		for (int i = 0; i < data.Slots.Count; i++)
		{
			var variants = new List<Attachment>();
			var seen = new HashSet<string>(StringComparer.Ordinal);
			rig.Skin.FindAttachmentsForSlot(i, variants);
			if (data.DefaultSkin != null && data.DefaultSkin != rig.Skin)
			{
				data.DefaultSkin.FindAttachmentsForSlot(i, variants);
			}
			Slot slot = setup.Slots.Items[i];
			if (slot.Attachment != null && !string.IsNullOrEmpty(slot.Attachment.Name))
			{
				variants.Add(slot.Attachment);
			}
			foreach (Animation animation in data.Animations)
			{
				foreach (Timeline timeline in animation.Timelines)
				{
					if (timeline is AttachmentTimeline attachmentTimeline && attachmentTimeline.SlotIndex == i)
					{
						foreach (string name in attachmentTimeline.AttachmentNames)
						{
							if (string.IsNullOrEmpty(name))
							{
								continue;
							}
							Attachment attachment = setup.GetAttachment(i, name);
							if (attachment == null)
							{
								Debug.LogError("Attachment '" + name + "' in " + animation.Name + " slot " + slot.Data.Name + " was not found.");
								continue;
							}
							variants.Add(attachment);
						}
					}
				}
			}
			var unique = new List<Attachment>();
			foreach (Attachment attachment in variants)
			{
				if (attachment == null)
				{
					continue;
				}
				if (!(attachment is RegionAttachment) && !(attachment is MeshAttachment))
				{
					Debug.LogError("Baked rigs support region and mesh attachments; " + attachment.GetType().Name + " '" + attachment.Name + "' is not supported.");
					continue;
				}
				if (attachment is MeshAttachment meshAttachment && meshAttachment.Bones != null)
				{
					Debug.LogError("Weighted mesh attachment '" + attachment.Name + "' is not supported by this pilot baker.");
					continue;
				}
				string key = attachment.Name ?? string.Empty;
				if (!seen.Add(key))
				{
					continue;
				}
				unique.Add(attachment);
			}
			rig.Variants[i] = unique;
			rig.AnimatedColor[i] = HasColorTimeline(data, i);
			rig.AnimatedAttachment[i] = HasAttachmentTimeline(data, i);
			rig.SetupColors[i] = GetColor(setup, setup.Slots.Items[i], setup.Slots.Items[i].Attachment);
		}
	}

	private static bool HasColorTimeline(SkeletonData data, int slotIndex)
	{
		foreach (Animation animation in data.Animations)
		{
			foreach (Timeline timeline in animation.Timelines)
			{
				if (timeline is ColorTimeline color && color.SlotIndex == slotIndex)
				{
					return true;
				}
			}
		}
		return false;
	}

	private static bool HasAttachmentTimeline(SkeletonData data, int slotIndex)
	{
		foreach (Animation animation in data.Animations)
		{
			foreach (Timeline timeline in animation.Timelines)
			{
				if (timeline is AttachmentTimeline attachment && attachment.SlotIndex == slotIndex)
				{
					return true;
				}
			}
		}
		return false;
	}

	private static void CreateBones(Rig rig, Skeleton setup, IDictionary<string, Transform> boneMap, SpineBakeResult result)
	{
		SkeletonData data = rig.Data;
		var created = new Transform[data.Bones.Count];
		for (int i = 0; i < data.Bones.Count; i++)
		{
			BoneData boneData = data.Bones.Items[i];
			Transform boneTransform;
			if (boneMap != null && boneMap.TryGetValue(boneData.Name, out Transform mapped))
			{
				boneTransform = mapped;
			}
			else
			{
				var boneObject = new GameObject(boneData.Name);
				boneTransform = boneObject.transform;
			}
			created[i] = boneTransform;
			rig.Bones[boneData.Name] = boneTransform;
		}
		for (int i = 0; i < data.Bones.Count; i++)
		{
			BoneData boneData = data.Bones.Items[i];
			Transform boneTransform = created[i];
			if (boneMap == null || !boneMap.ContainsKey(boneData.Name))
			{
				Transform parent = rig.Root.transform;
				if (boneData.Parent != null)
				{
					int parentIndex = data.Bones.IndexOf(boneData.Parent);
					if (parentIndex >= 0 && parentIndex < created.Length)
					{
						parent = created[parentIndex];
					}
					else if (rig.Bones.TryGetValue(boneData.Parent.Name, out Transform mappedParent))
					{
						parent = mappedParent;
					}
				}
				boneTransform.SetParent(parent, false);
			}
			Matrix2x3 local = GetLocalMatrix(setup, setup.Bones.Items[i], boneData.Parent);
			ApplyLocal(boneTransform, local, boneData.Name, result);
		}
	}

	private static void CreateRenderers(Rig rig, Skeleton setup, SpineBakeOptions options, SpineBakeResult result)
	{
		string meshFolder = Path.Combine(options.OutputFolder, "Meshes").Replace('\\', '/');
		EnsureFolder(meshFolder);
		SkeletonData data = rig.Data;
		var container = new GameObject("BakedRenderers");
		container.transform.SetParent(rig.Root.transform, false);
		for (int i = 0; i < data.Slots.Count; i++)
		{
			Slot slot = setup.Slots.Items[i];
			SlotData slotData = data.Slots.Items[i];
			if (!rig.Bones.TryGetValue(slotData.BoneData.Name, out Transform bone))
			{
				Debug.LogError("Bone '" + slotData.BoneData.Name + "' for slot '" + slotData.Name + "' was not created.");
				continue;
			}
			List<Attachment> variants = rig.Variants[i];
			for (int v = 0; v < variants.Count; v++)
			{
				Attachment attachment = variants[v];
				string attachmentName = attachment.Name ?? string.Empty;
				string meshName = rig.Root.name + "_" + Sanitize(slotData.Name) + "_" + Sanitize(attachmentName);
				Mesh mesh = BuildMesh(setup, slot, attachment, rig.AnimatedColor[i] ? rig.SetupColors[i] : GetColor(setup, slot, attachment));
				mesh.name = meshName;
				string meshPath = Path.Combine(meshFolder, meshName + ".asset").Replace('\\', '/');
				AssetDatabase.CreateAsset(mesh, meshPath);
				AssetDatabase.SaveAssets();
				mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
				result.MeshPaths.Add(meshPath);
				result.VertexCount += mesh.vertexCount;
				var rendererObject = new GameObject("Baked_" + Sanitize(slotData.Name) + "_" + Sanitize(attachmentName));
				rendererObject.transform.SetParent(container.transform, false);
				var filter = rendererObject.AddComponent<MeshFilter>();
				var renderer = rendererObject.AddComponent<MeshRenderer>();
				filter.sharedMesh = mesh;
				Material material = GetMaterial(attachment);
				renderer.sharedMaterial = material;
				renderer.shadowCastingMode = ShadowCastingMode.Off;
				renderer.receiveShadows = false;
				renderer.sortingLayerID = rig.SortingLayerId;
				renderer.sortingOrder = i;
				renderer.enabled = slot.Attachment == attachment;
				var baked = rendererObject.AddComponent<SpineBakedRenderer>();
				baked.SlotIndex = i;
				baked.SlotName = slotData.Name;
				baked.AttachmentName = attachmentName;
				baked.Color = rig.SetupColors[i];
				Matrix2x3 setupMatrix = GetRootMatrix(setup, slot.Bone);
				SetMatrix(baked, setupMatrix);
				SetAnimateColor(baked, rig.AnimatedColor[i]);
				rig.Renderers[new SlotAttachment(i, attachmentName)] = baked;
				result.RendererCount++;
			}
		}
		AssetDatabase.SaveAssets();
	}

	private static void SetMatrix(SpineBakedRenderer baked, Matrix2x3 matrix)
	{
		var so = new SerializedObject(baked);
		so.FindProperty("m_A").floatValue = matrix.A;
		so.FindProperty("m_B").floatValue = matrix.B;
		so.FindProperty("m_C").floatValue = matrix.C;
		so.FindProperty("m_D").floatValue = matrix.D;
		so.FindProperty("m_Tx").floatValue = matrix.Tx;
		so.FindProperty("m_Ty").floatValue = matrix.Ty;
		so.ApplyModifiedPropertiesWithoutUndo();
	}

	private static void SetAnimateColor(SpineBakedRenderer baked, bool animate)
	{
		var so = new SerializedObject(baked);
		so.FindProperty("m_AnimateColor").boolValue = animate;
		so.ApplyModifiedPropertiesWithoutUndo();
	}

	private static Mesh BuildMesh(Skeleton setup, Slot slot, Attachment attachment, Color color)
	{
		var mesh = new Mesh();
		if (attachment is RegionAttachment region)
		{
			mesh.vertices = new[]
			{
				new Vector3(region.Offset[0], region.Offset[1], 0f),
				new Vector3(region.Offset[6], region.Offset[7], 0f),
				new Vector3(region.Offset[2], region.Offset[3], 0f),
				new Vector3(region.Offset[4], region.Offset[5], 0f),
			};
			mesh.uv = new[]
			{
				new Vector2(region.UVs[0], region.UVs[1]),
				new Vector2(region.UVs[6], region.UVs[7]),
				new Vector2(region.UVs[2], region.UVs[3]),
				new Vector2(region.UVs[4], region.UVs[5]),
			};
			mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
			Color32 c = color;
			mesh.colors32 = new[] { c, c, c, c };
		}
		else if (attachment is MeshAttachment meshAttachment)
		{
			int count = meshAttachment.Vertices.Length / 2;
			var vertices = new Vector3[count];
			for (int i = 0; i < count; i++)
			{
				vertices[i] = new Vector3(meshAttachment.Vertices[i * 2], meshAttachment.Vertices[i * 2 + 1], 0f);
			}
			mesh.vertices = vertices;
			var uvs = new Vector2[count];
			for (int i = 0; i < count; i++)
			{
				uvs[i] = new Vector2(meshAttachment.UVs[i * 2], meshAttachment.UVs[i * 2 + 1]);
			}
			mesh.uv = uvs;
			mesh.triangles = (int[])meshAttachment.Triangles.Clone();
			Color32 c = color;
			var colors = new Color32[count];
			for (int i = 0; i < count; i++)
			{
				colors[i] = c;
			}
			mesh.colors32 = colors;
		}
		else
		{
			throw new InvalidOperationException("Unsupported attachment " + attachment.GetType().Name);
		}
		mesh.RecalculateBounds();
		return mesh;
	}

	private static float GetRed(Attachment attachment)
	{
		if (attachment is RegionAttachment region)
		{
			return region.R;
		}
		if (attachment is MeshAttachment mesh)
		{
			return mesh.R;
		}
		return 1f;
	}

	private static float GetGreen(Attachment attachment)
	{
		if (attachment is RegionAttachment region)
		{
			return region.G;
		}
		if (attachment is MeshAttachment mesh)
		{
			return mesh.G;
		}
		return 1f;
	}

	private static float GetBlue(Attachment attachment)
	{
		if (attachment is RegionAttachment region)
		{
			return region.B;
		}
		if (attachment is MeshAttachment mesh)
		{
			return mesh.B;
		}
		return 1f;
	}

	private static float GetAlpha(Attachment attachment)
	{
		if (attachment is RegionAttachment region)
		{
			return region.A;
		}
		if (attachment is MeshAttachment mesh)
		{
			return mesh.A;
		}
		return 1f;
	}

	internal static Material GetMaterial(Attachment attachment)
	{
		object rendererObject = null;
		if (attachment is RegionAttachment region)
		{
			rendererObject = region.RendererObject;
		}
		else if (attachment is MeshAttachment mesh)
		{
			rendererObject = mesh.RendererObject;
		}
		if (rendererObject is AtlasRegion atlasRegion)
		{
			return atlasRegion.page.rendererObject as Material;
		}
		return null;
	}

	internal static Color GetColor(Skeleton skeleton, Slot slot, Attachment attachment)
	{
		float a = skeleton.A * slot.A * GetAlpha(attachment);
		float r = skeleton.R * slot.R * GetRed(attachment);
		float g = skeleton.G * slot.G * GetGreen(attachment);
		float b = skeleton.B * slot.B * GetBlue(attachment);
		Color32 c = new Color32((byte)(r * 255f), (byte)(g * 255f), (byte)(b * 255f), (byte)(a * 255f));
		if (c.a == 0)
		{
			c = new Color32(0, 0, 0, 0);
		}
		else
		{
			c.r = (byte)(r * (float)c.a);
			c.g = (byte)(g * (float)c.a);
			c.b = (byte)(b * (float)c.a);
		}
		return c;
	}

	private static void BakeClips(Rig rig, SkeletonData data, SpineBakeOptions options, SpineBakeResult result)
	{
		string clipFolder = Path.Combine(options.OutputFolder, "Clips").Replace('\\', '/');
		EnsureFolder(clipFolder);
		foreach (Animation animation in data.Animations)
		{
			bool loop = options.Loop;
			var stats = new SpineBakeStats();
			AnimationClip clip = BuildClip(data, animation, options, stats, rig);
			clip.name = animation.Name;
			string clipPath = Path.Combine(clipFolder, Sanitize(animation.Name) + ".anim").Replace('\\', '/');
			AssetDatabase.CreateAsset(clip, clipPath);
			rig.ClipPaths.Add(clipPath);
			rig.ClipNames.Add(animation.Name);
			rig.ClipWraps.Add(loop ? PlaybackWrapMode.Loop : PlaybackWrapMode.Once);
			result.ClipPaths.Add(clipPath);
			result.WorstDecompositionError = Mathf.Max(result.WorstDecompositionError, stats.WorstDecompositionError);
			if (string.IsNullOrEmpty(options.DefaultAnimation) ? rig.DefaultClip == null : animation.Name == options.DefaultAnimation)
			{
				rig.DefaultClip = clip;
			}
		}
	}

	private static AnimationClip BuildClip(SkeletonData data, Animation animation, SpineBakeOptions options, SpineBakeStats stats, Rig rig = null)
	{
		Skin skin = FindSkin(data, options.SkinName);
		var skeleton = new Skeleton(data);
		skeleton.SetSkin(skin);
		skeleton.SetToSetupPose();
		skeleton.UpdateWorldTransform();
		float duration = animation.Duration;
		float step = 1f / Mathf.Max(1f, options.SampleRate);
		var times = new SortedSet<float>();
		times.Add(0f);
		times.Add(duration);
		for (float t = 0f; t < duration; t += step)
		{
			times.Add(t);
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
				if (frame < 0f || frame > duration)
				{
					continue;
				}
				times.Add(frame);
				if (frame > 0f)
				{
					times.Add(Mathf.Max(0f, frame - KeyEpsilon));
				}
				if (frame < duration)
				{
					times.Add(Mathf.Min(duration, frame + KeyEpsilon));
				}
			}
		}
		var sampleTimes = new List<float>(times);
		sampleTimes.Sort();
		var cache = new Dictionary<float, Sample>();
		foreach (float t in sampleTimes)
		{
			cache[t] = Evaluate(skeleton, animation, t, options.Loop);
		}
		// The 60 Hz grid is the base. A midpoint that the linear playback
		// cannot reach within RefineTolerance gets its own key, recursively.
		var extra = new List<float>();
		for (int i = 0; i < sampleTimes.Count - 1; i++)
		{
			Refine(skeleton, animation, options.Loop, sampleTimes[i], sampleTimes[i + 1], cache, extra, 0);
		}
		foreach (float t in extra)
		{
			times.Add(t);
		}
		sampleTimes = new List<float>(times);
		sampleTimes.Sort();
		foreach (float t in sampleTimes)
		{
			if (!cache.ContainsKey(t))
			{
				cache[t] = Evaluate(skeleton, animation, t, options.Loop);
			}
		}
		// Colour is judged on its own 1/255 per-channel budget. Add midpoint
		// keys where the linear clip would miss that budget; the vertex
		// refinement above is not a substitute for colour.
		var colorExtra = new List<float>();
		for (int i = 0; i < sampleTimes.Count - 1; i++)
		{
			RefineColor(skeleton, animation, options.Loop, sampleTimes[i], sampleTimes[i + 1], cache, colorExtra, 0);
		}
		foreach (float t in colorExtra)
		{
			times.Add(t);
		}
		sampleTimes = new List<float>(times);
		sampleTimes.Sort();
		foreach (float t in sampleTimes)
		{
			if (!cache.ContainsKey(t))
			{
				cache[t] = Evaluate(skeleton, animation, t, options.Loop);
			}
		}
		var boneFrames = new Dictionary<Bone, BoneFrame[]>();
		var slotAttachments = new Dictionary<int, string[]>();
		var slotColors = new Dictionary<int, Color[]>();
		var slotMatrices = new Dictionary<int, Matrix2x3[]>();
		var drawOrders = new Dictionary<int, int[]>();
		var events = new List<AnimationEvent>();
		CollectEvents(animation, events);
		var boneSteps = new Dictionary<string, BoneSteps>();
		var slotColorSteps = new Dictionary<int, HashSet<float>>();
		CollectStepTimes(animation, data, boneSteps, slotColorSteps);
		foreach (Bone bone in skeleton.Bones)
		{
			boneFrames[bone] = new BoneFrame[sampleTimes.Count];
		}
		for (int i = 0; i < data.Slots.Count; i++)
		{
			slotAttachments[i] = new string[sampleTimes.Count];
			slotColors[i] = new Color[sampleTimes.Count];
			slotMatrices[i] = new Matrix2x3[sampleTimes.Count];
			drawOrders[i] = new int[sampleTimes.Count];
		}
		for (int i = 0; i < sampleTimes.Count; i++)
		{
			Sample sample = cache[sampleTimes[i]];
			stats.Samples++;
			for (int b = 0; b < sample.Bones.Length; b++)
			{
				BoneFrame frame = sample.Bones[b];
				frame.Time = sampleTimes[i];
				boneFrames[skeleton.Bones.Items[b]][i] = frame;
			}
			for (int s = 0; s < data.Slots.Count; s++)
			{
				slotAttachments[s][i] = sample.Attachments[s] != null ? sample.Attachments[s].Name : null;
				slotColors[s][i] = sample.Colors[s];
				slotMatrices[s][i] = sample.Matrices[s];
				drawOrders[s][i] = sample.DrawOrders[s];
			}
		}
		var clip = new AnimationClip
		{
			frameRate = options.SampleRate,
			wrapMode = options.Loop ? WrapMode.Loop : WrapMode.Once,
		};
		clip.legacy = false;
		for (int b = 0; b < skeleton.Bones.Count; b++)
		{
			Bone bone = skeleton.Bones.Items[b];
			string path = rig != null ? AnimationUtility.CalculateTransformPath(rig.Bones[bone.Data.Name], rig.Root.transform) : bone.Data.Name;
			BoneFrame[] frames = boneFrames[bone];
			boneSteps.TryGetValue(bone.Data.Name, out BoneSteps steps);
			AddVectorCurve(clip, path, "m_LocalPosition.x", frames, f => f.Local.Tx, steps?.Translate);
			AddVectorCurve(clip, path, "m_LocalPosition.y", frames, f => f.Local.Ty, steps?.Translate);
			AddVectorCurve(clip, path, "m_LocalPosition.z", frames, f => 0f, steps?.Translate);
			float[] angles = new float[frames.Length];
			for (int i = 0; i < frames.Length; i++)
			{
				angles[i] = frames[i].Local.Rotation;
			}
			AddQuaternionCurves(clip, path, angles, sampleTimes, steps?.Rotate);
			AddVectorCurve(clip, path, "m_LocalScale.x", frames, f => f.Local.ScaleX, steps?.Scale);
			AddVectorCurve(clip, path, "m_LocalScale.y", frames, f => f.Local.ScaleY, steps?.Scale);
			AddVectorCurve(clip, path, "m_LocalScale.z", frames, f => 1f, steps?.Scale);
			for (int i = 0; i < frames.Length; i++)
			{
				if (frames[i].Local.Shear > ShearTolerance)
				{
					stats.WorstDecompositionError = Mathf.Max(stats.WorstDecompositionError, frames[i].Local.Shear);
				}
			}
		}
		if (rig != null)
		{
			for (int s = 0; s < data.Slots.Count; s++)
			{
				SlotData slotData = data.Slots.Items[s];
				if (!rig.AnimatedAttachment[s])
				{
					continue;
				}
				foreach (Attachment attachment in rig.Variants[s])
				{
					string attachmentName = attachment.Name ?? string.Empty;
					if (!rig.Renderers.TryGetValue(new SlotAttachment(s, attachmentName), out SpineBakedRenderer renderer))
					{
						continue;
					}
					string path = AnimationUtility.CalculateTransformPath(renderer.transform, rig.Root.transform);
					AddSteppedCurve(clip, path, "m_Enabled", sampleTimes, i => slotAttachments[s][i] == attachmentName ? 1f : 0f);
				}
			}
			for (int s = 0; s < data.Slots.Count; s++)
			{
				foreach (Attachment attachment in rig.Variants[s])
				{
					string attachmentName = attachment.Name ?? string.Empty;
					if (!rig.Renderers.TryGetValue(new SlotAttachment(s, attachmentName), out SpineBakedRenderer renderer))
					{
						continue;
					}
					string path = AnimationUtility.CalculateTransformPath(renderer.transform, rig.Root.transform);
					Matrix2x3[] matrices = slotMatrices[s];
					HashSet<float> matrixSteps = MatrixSteps(skeleton, s, boneSteps);
					AddCurve(clip, path, typeof(SpineBakedRenderer), "m_A", sampleTimes, i => matrices[i].A, stepTimes: matrixSteps);
					AddCurve(clip, path, typeof(SpineBakedRenderer), "m_B", sampleTimes, i => matrices[i].B, stepTimes: matrixSteps);
					AddCurve(clip, path, typeof(SpineBakedRenderer), "m_C", sampleTimes, i => matrices[i].C, stepTimes: matrixSteps);
					AddCurve(clip, path, typeof(SpineBakedRenderer), "m_D", sampleTimes, i => matrices[i].D, stepTimes: matrixSteps);
					AddCurve(clip, path, typeof(SpineBakedRenderer), "m_Tx", sampleTimes, i => matrices[i].Tx, stepTimes: matrixSteps);
					AddCurve(clip, path, typeof(SpineBakedRenderer), "m_Ty", sampleTimes, i => matrices[i].Ty, stepTimes: matrixSteps);
				}
			}
			for (int s = 0; s < data.Slots.Count; s++)
			{
				if (!rig.AnimatedColor[s])
				{
					continue;
				}
				slotColorSteps.TryGetValue(s, out HashSet<float> colorSteps);
				foreach (Attachment attachment in rig.Variants[s])
				{
					string attachmentName = attachment.Name ?? string.Empty;
					if (!rig.Renderers.TryGetValue(new SlotAttachment(s, attachmentName), out SpineBakedRenderer renderer))
					{
						continue;
					}
					string path = AnimationUtility.CalculateTransformPath(renderer.transform, rig.Root.transform);
					AddCurve(clip, path, typeof(SpineBakedRenderer), "m_Color.r", sampleTimes, i => slotColors[s][i].r, ColourTolerance, colorSteps);
					AddCurve(clip, path, typeof(SpineBakedRenderer), "m_Color.g", sampleTimes, i => slotColors[s][i].g, ColourTolerance, colorSteps);
					AddCurve(clip, path, typeof(SpineBakedRenderer), "m_Color.b", sampleTimes, i => slotColors[s][i].b, ColourTolerance, colorSteps);
					AddCurve(clip, path, typeof(SpineBakedRenderer), "m_Color.a", sampleTimes, i => slotColors[s][i].a, ColourTolerance, colorSteps);
				}
			}
		}
		AnimationUtility.SetAnimationEvents(clip, events.ToArray());
		// AddQuaternionCurves already flips signs so consecutive keys take
		// the short arc. Calling EnsureQuaternionContinuity here would rewrite
		// tangents after the step modes are set and turn stepped rotations
		// back into ramps.
		return clip;
	}

	private sealed class Sample
	{
		public BoneFrame[] Bones;
		public Attachment[] Attachments;
		public Color[] Colors;
		public Matrix2x3[] Matrices;
		public int[] DrawOrders;
	}

	private static Sample Evaluate(Skeleton skeleton, Animation animation, float time, bool loop)
	{
		skeleton.SetToSetupPose();
		animation.Apply(skeleton, Mathf.Max(0f, time - 1f / 60f), time, loop, null);
		skeleton.UpdateWorldTransform();
		var sample = new Sample
		{
			Bones = new BoneFrame[skeleton.Bones.Count],
			Attachments = new Attachment[skeleton.Slots.Count],
			Colors = new Color[skeleton.Slots.Count],
			Matrices = new Matrix2x3[skeleton.Slots.Count],
			DrawOrders = new int[skeleton.Slots.Count],
		};
		for (int b = 0; b < skeleton.Bones.Count; b++)
		{
			Bone bone = skeleton.Bones.Items[b];
			Bone parent = bone.Parent;
			sample.Bones[b] = new BoneFrame
			{
				Local = GetLocalMatrix(skeleton, bone, null),
			};
		}
		for (int s = 0; s < skeleton.Slots.Count; s++)
		{
			Slot slot = skeleton.Slots.Items[s];
			sample.Attachments[s] = slot.Attachment;
			sample.Colors[s] = GetColor(skeleton, slot, slot.Attachment);
			sample.Matrices[s] = GetRootMatrix(skeleton, slot.Bone);
			sample.DrawOrders[s] = skeleton.DrawOrder.IndexOf(slot);
		}
		return sample;
	}

	private static void Refine(Skeleton skeleton, Animation animation, bool loop, float t0, float t1, Dictionary<float, Sample> cache, List<float> extra, int depth)
	{
		if (depth >= 6)
		{
			return;
		}
		float middle = (t0 + t1) * 0.5f;
		if (middle <= t0 || middle >= t1)
		{
			return;
		}
		if (!cache.TryGetValue(middle, out Sample midpoint))
		{
			midpoint = Evaluate(skeleton, animation, middle, loop);
			cache[middle] = midpoint;
		}
		if (MaxVertexError(cache[t0], cache[t1], midpoint) <= RefineTolerance)
		{
			return;
		}
		extra.Add(middle);
		Refine(skeleton, animation, loop, t0, middle, cache, extra, depth + 1);
		Refine(skeleton, animation, loop, middle, t1, cache, extra, depth + 1);
	}

	private static void RefineColor(Skeleton skeleton, Animation animation, bool loop, float t0, float t1, Dictionary<float, Sample> cache, List<float> extra, int depth)
	{
		if (depth >= 8)
		{
			return;
		}
		float middle = (t0 + t1) * 0.5f;
		if (middle <= t0 || middle >= t1)
		{
			return;
		}
		if (!cache.TryGetValue(middle, out Sample midpoint))
		{
			midpoint = Evaluate(skeleton, animation, middle, loop);
			cache[middle] = midpoint;
		}
		if (MaxColorError(cache[t0], cache[t1], midpoint) <= SpineBakeAcceptance.ColorChannelLimit)
		{
			return;
		}
		extra.Add(middle);
		RefineColor(skeleton, animation, loop, t0, middle, cache, extra, depth + 1);
		RefineColor(skeleton, animation, loop, middle, t1, cache, extra, depth + 1);
	}

	private static float MaxColorError(Sample a, Sample b, Sample midpoint)
	{
		float worst = 0f;
		for (int i = 0; i < midpoint.Colors.Length; i++)
		{
			Color expected = (a.Colors[i] + b.Colors[i]) * 0.5f;
			Color actual = midpoint.Colors[i];
			worst = Mathf.Max(worst, Mathf.Abs(actual.r - expected.r), Mathf.Abs(actual.g - expected.g), Mathf.Abs(actual.b - expected.b), Mathf.Abs(actual.a - expected.a));
		}
		return worst;
	}

	private static float MaxVertexError(Sample a, Sample b, Sample midpoint)
	{
		float worst = 0f;
		for (int s = 0; s < midpoint.Attachments.Length; s++)
		{
			Attachment attachment = midpoint.Attachments[s];
			if (attachment == null)
			{
				continue;
			}
			if (attachment is RegionAttachment region)
			{
				float[] offset = region.Offset;
				for (int i = 0; i < 4; i++)
				{
					worst = Mathf.Max(worst, VertexError(offset[i * 2], offset[i * 2 + 1], a.Matrices[s], b.Matrices[s], midpoint.Matrices[s]));
				}
			}
			else if (attachment is MeshAttachment mesh && mesh.Bones == null)
			{
				float[] vertices = mesh.Vertices;
				for (int i = 0; i < vertices.Length; i += 2)
				{
					worst = Mathf.Max(worst, VertexError(vertices[i], vertices[i + 1], a.Matrices[s], b.Matrices[s], midpoint.Matrices[s]));
				}
			}
		}
		return worst;
	}

	private static float VertexError(float x, float y, Matrix2x3 a, Matrix2x3 b, Matrix2x3 midpoint)
	{
		float ax = a.A * x + a.B * y + a.Tx;
		float ay = a.C * x + a.D * y + a.Ty;
		float bx = b.A * x + b.B * y + b.Tx;
		float by = b.C * x + b.D * y + b.Ty;
		float mx = midpoint.A * x + midpoint.B * y + midpoint.Tx;
		float my = midpoint.C * x + midpoint.D * y + midpoint.Ty;
		float dx = mx - (ax + bx) * 0.5f;
		float dy = my - (ay + by) * 0.5f;
		return Mathf.Sqrt(dx * dx + dy * dy);
	}

	private sealed class BoneSteps
	{
		public readonly HashSet<float> Translate = new HashSet<float>();

		public readonly HashSet<float> Rotate = new HashSet<float>();

		public readonly HashSet<float> Scale = new HashSet<float>();

		public readonly HashSet<float> Shear = new HashSet<float>();
	}

	/// <summary>
	/// Collects the frame times whose segment Spine marks as stepped. The
	/// timeline applies the next frame's value at that time, so the segment
	/// before it must be constant.
	/// </summary>
	private static void CollectStepTimes(Animation animation, SkeletonData data, Dictionary<string, BoneSteps> boneSteps, Dictionary<int, HashSet<float>> colorSteps)
	{
		foreach (Timeline timeline in animation.Timelines)
		{
			if (timeline is ColorTimeline color)
			{
				if (!colorSteps.TryGetValue(color.SlotIndex, out HashSet<float> steps))
				{
					steps = new HashSet<float>();
					colorSteps[color.SlotIndex] = steps;
				}
				AddCurveSteps(color, color.Frames, 5, animation.Duration, steps);
			}
			else if (timeline is RotateTimeline rotate)
			{
				AddCurveSteps(rotate, rotate.Frames, 2, animation.Duration, GetBoneSteps(data, rotate.BoneIndex, boneSteps).Rotate);
			}
			else if (timeline is ScaleTimeline scale)
			{
				AddCurveSteps(scale, scale.Frames, 3, animation.Duration, GetBoneSteps(data, scale.BoneIndex, boneSteps).Scale);
			}
			else if (timeline is ShearTimeline shear)
			{
				AddCurveSteps(shear, shear.Frames, 3, animation.Duration, GetBoneSteps(data, shear.BoneIndex, boneSteps).Shear);
			}
			else if (timeline is TranslateTimeline translate)
			{
				AddCurveSteps(translate, translate.Frames, 3, animation.Duration, GetBoneSteps(data, translate.BoneIndex, boneSteps).Translate);
			}
		}
	}

	private static BoneSteps GetBoneSteps(SkeletonData data, int boneIndex, Dictionary<string, BoneSteps> boneSteps)
	{
		string name = data.Bones.Items[boneIndex].Name;
		if (!boneSteps.TryGetValue(name, out BoneSteps steps))
		{
			steps = new BoneSteps();
			boneSteps[name] = steps;
		}
		return steps;
	}

	private static void AddCurveSteps(CurveTimeline timeline, float[] frames, int stride, float duration, HashSet<float> steps)
	{
		for (int i = 0; i < timeline.FrameCount - 1; i++)
		{
			if (timeline.GetCurveType(i) != 1f)
			{
				continue;
			}
			float time = frames[(i + 1) * stride];
			if (time > 0f && time <= duration)
			{
				steps.Add(time);
			}
		}
	}

	private static HashSet<float> MatrixSteps(Skeleton skeleton, int slotIndex, Dictionary<string, BoneSteps> boneSteps)
	{
		var result = new HashSet<float>();
		for (Bone bone = skeleton.Slots.Items[slotIndex].Bone; bone != null; bone = bone.Parent)
		{
			if (!boneSteps.TryGetValue(bone.Data.Name, out BoneSteps steps))
			{
				continue;
			}
			result.UnionWith(steps.Translate);
			result.UnionWith(steps.Rotate);
			result.UnionWith(steps.Scale);
			result.UnionWith(steps.Shear);
		}
		return result;
	}

	private static void CollectEvents(Animation animation, List<AnimationEvent> events)
	{
		foreach (Timeline timeline in animation.Timelines)
		{
			if (!(timeline is EventTimeline eventTimeline))
			{
				continue;
			}
			SpineEvent[] items = eventTimeline.Events;
			for (int i = 0; i < items.Length; i++)
			{
				SpineEvent e = items[i];
				if (e == null)
				{
					continue;
				}
				events.Add(new AnimationEvent
				{
					functionName = e.Data.Name,
					time = e.Time,
					intParameter = e.Int,
					floatParameter = e.Float,
					stringParameter = e.String ?? string.Empty,
					messageOptions = SendMessageOptions.RequireReceiver,
				});
			}
		}
		events.Sort((a, b) => a.time.CompareTo(b.time));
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

	internal static Matrix2x3 GetRootMatrix(Skeleton skeleton, Bone bone)
	{
		Matrix2x3 world = Matrix2x3.FromBone(bone);
		world.Tx += skeleton.X;
		world.Ty += skeleton.Y;
		return world;
	}

	internal static Matrix2x3 GetLocalMatrix(Skeleton skeleton, Bone bone, BoneData parentData)
	{
		Matrix2x3 world = Matrix2x3.FromBone(bone);
		Matrix2x3 parentWorld = Matrix2x3.Identity;
		if (bone.Parent != null)
		{
			parentWorld = Matrix2x3.FromBone(bone.Parent);
		}
		else
		{
			world.Tx += skeleton.X;
			world.Ty += skeleton.Y;
		}
		return parentWorld.Inverse() * world;
	}

	internal static void ApplyLocal(Transform transform, Matrix2x3 local, string boneName, SpineBakeResult result)
	{
		if (local.Shear > ShearTolerance)
		{
			result.WorstDecompositionError = Mathf.Max(result.WorstDecompositionError, local.Shear);
		}
		transform.localPosition = new Vector3(local.Tx, local.Ty, 0f);
		transform.localRotation = Quaternion.Euler(0f, 0f, local.Rotation);
		transform.localScale = new Vector3(local.ScaleX, local.ScaleY, 1f);
	}

	private static void AddVectorCurve(AnimationClip clip, string path, string property, BoneFrame[] frames, Func<BoneFrame, float> value, ICollection<float> stepTimes = null)
	{
		var keys = new Keyframe[frames.Length];
		for (int i = 0; i < frames.Length; i++)
		{
			keys[i] = new Keyframe(frames[i].Time, value(frames[i]));
		}
		AddFloatCurve(clip, path, typeof(Transform), property, keys, PositionTolerance, stepTimes);
	}

	private static void AddQuaternionCurves(AnimationClip clip, string path, float[] angles, List<float> times, ICollection<float> stepTimes = null)
	{
		var x = new Keyframe[angles.Length];
		var y = new Keyframe[angles.Length];
		var z = new Keyframe[angles.Length];
		var w = new Keyframe[angles.Length];
		HashSet<float> steps = stepTimes != null ? new HashSet<float>(stepTimes) : new HashSet<float>();
		Quaternion previous = Quaternion.identity;
		for (int i = 0; i < angles.Length; i++)
		{
			Quaternion q = Quaternion.Euler(0f, 0f, angles[i]);
			if (i > 0 && Quaternion.Dot(previous, q) < 0f)
			{
				q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
			}
			previous = q;
			x[i] = new Keyframe(times[i], q.x);
			y[i] = new Keyframe(times[i], q.y);
			z[i] = new Keyframe(times[i], q.z);
			w[i] = new Keyframe(times[i], q.w);
			if (i > 0 && times[i] - times[i - 1] <= 2f * KeyEpsilon && Mathf.Abs(Mathf.DeltaAngle(angles[i - 1], angles[i])) > 1f)
			{
				steps.Add(times[i]);
			}
		}
		AddFloatCurve(clip, path, typeof(Transform), "m_LocalRotation.x", x, RotationTolerance, steps, false);
		AddFloatCurve(clip, path, typeof(Transform), "m_LocalRotation.y", y, RotationTolerance, steps, false);
		AddFloatCurve(clip, path, typeof(Transform), "m_LocalRotation.z", z, RotationTolerance, steps, false);
		AddFloatCurve(clip, path, typeof(Transform), "m_LocalRotation.w", w, RotationTolerance, steps, false);
	}

	private static void AddCurve(AnimationClip clip, string path, Type type, string property, List<float> times, Func<int, float> value, float tolerance = PositionTolerance, ICollection<float> stepTimes = null)
	{
		var keys = new Keyframe[times.Count];
		for (int i = 0; i < times.Count; i++)
		{
			keys[i] = new Keyframe(times[i], value(i));
		}
		AddFloatCurve(clip, path, type, property, keys, tolerance, stepTimes);
	}

	private static void AddFloatCurve(AnimationClip clip, string path, Type type, string property, Keyframe[] keys, float tolerance, ICollection<float> stepTimes, bool detectJumps = true)
	{
		var steps = stepTimes != null ? new HashSet<float>(stepTimes) : new HashSet<float>();
		if (detectJumps)
		{
			// Quaternion components can jump when a sign is flipped even
			// though the rotation is continuous, so rotation curves pass
			// false and rely on the angle/timeline steps instead.
			AddJumpSteps(keys, Mathf.Max(0.01f, tolerance * 10f), steps);
		}
		// Keep a key immediately before and after the step as well as the
		// step itself. Unity's constant tangent mode is a key-side flag and
		// keeping the two neighbouring samples bounds any flat hold to one
		// sample interval; without them a long segment can stay at the old
		// value while the source is already moving again.
		float duration = keys.Length > 0 ? keys[keys.Length - 1].time : 0f;
		var keep = new HashSet<float>(steps);
		foreach (float step in steps)
		{
			keep.Add(Mathf.Max(0f, step - KeyEpsilon));
			keep.Add(Mathf.Min(duration, step + KeyEpsilon));
		}
		var curve = LinearCurve(Reduce(keys, tolerance, keep));
		ApplyStepModes(curve, steps);
		AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, type, property), curve);
	}

	/// <summary>
	/// Detects a jump that is packed into a single sample interval. A Spine
	/// timeline can be stepped without its keys saying so (a duplicated frame
	/// or a colour alpha jump), and a ramp across such a tiny interval is
	/// visible as a half-transparent frame.
	/// </summary>
	private static void AddJumpSteps(Keyframe[] keys, float threshold, HashSet<float> steps)
	{
		for (int i = 1; i < keys.Length; i++)
		{
			if (keys[i].time - keys[i - 1].time <= 2f * KeyEpsilon && Mathf.Abs(keys[i].value - keys[i - 1].value) > threshold)
			{
				steps.Add(keys[i].time);
			}
		}
	}

	/// <summary>
	/// Holds the value before a step until the step key, instead of letting
	/// Unity's Hermite interpolation ramp between the two keys. Only that side
	/// of each key changes, so a following linear segment stays linear.
	/// </summary>
	private static void ApplyStepModes(AnimationCurve curve, IEnumerable<float> steps)
	{
		if (steps == null)
		{
			return;
		}
		Keyframe[] keys = curve.keys;
		foreach (float step in steps)
		{
			int after = -1;
			for (int i = 0; i < keys.Length; i++)
			{
				if (keys[i].time >= step - 1e-5f)
				{
					after = i;
					break;
				}
			}
			if (after <= 0)
			{
				continue;
			}
			AnimationUtility.SetKeyRightTangentMode(curve, after - 1, AnimationUtility.TangentMode.Constant);
			AnimationUtility.SetKeyLeftTangentMode(curve, after, AnimationUtility.TangentMode.Constant);
		}
	}

	private static AnimationCurve LinearCurve(Keyframe[] keys)
	{
		for (int i = 0; i < keys.Length; i++)
		{
			float left = i > 0 ? (keys[i].value - keys[i - 1].value) / (keys[i].time - keys[i - 1].time) : 0f;
			float right = i + 1 < keys.Length ? (keys[i + 1].value - keys[i].value) / (keys[i + 1].time - keys[i].time) : 0f;
			if (i == 0)
			{
				left = right;
			}
			if (i + 1 == keys.Length)
			{
				right = left;
			}
			// A sampled step produces a near-infinite slope between the two
			// keys around it. Hold the flat sides instead of overshooting.
			if (Mathf.Abs(left) > 1000f)
			{
				left = 0f;
			}
			if (Mathf.Abs(right) > 1000f)
			{
				right = 0f;
			}
			keys[i].inTangent = left;
			keys[i].outTangent = right;
			keys[i].weightedMode = WeightedMode.None;
		}
		return new AnimationCurve(keys);
	}

	/// <summary>
	/// Douglas-Peucker reduction. The playback interpolates linearly between
	/// keys, so a key is redundant when the segment between its neighbours is
	/// within <paramref name="tolerance"/> of its value. Stepped changes stay
	/// because the line across a jump misses by the jump height.
	/// </summary>
	private static Keyframe[] Reduce(Keyframe[] keys, float tolerance, HashSet<float> keepTimes = null)
	{
		if (keys == null || keys.Length <= 2)
		{
			return keys;
		}
		var keep = new bool[keys.Length];
		keep[0] = true;
		keep[keys.Length - 1] = true;
		if (keepTimes != null)
		{
			for (int i = 0; i < keys.Length; i++)
			{
				if (keepTimes.Contains(keys[i].time))
				{
					keep[i] = true;
				}
			}
		}
		var stack = new Stack<int[]>();
		stack.Push(new[] { 0, keys.Length - 1 });
		while (stack.Count > 0)
		{
			int[] range = stack.Pop();
			int first = range[0];
			int last = range[1];
			if (last - first < 2)
			{
				continue;
			}
			float x0 = keys[first].time;
			float x1 = keys[last].time;
			float y0 = keys[first].value;
			float y1 = keys[last].value;
			float dx = x1 - x0;
			float worst = -1f;
			int worstIndex = -1;
			for (int i = first + 1; i < last; i++)
			{
				float expected = dx <= 0f ? y0 : y0 + (y1 - y0) * (keys[i].time - x0) / dx;
				float deviation = Mathf.Abs(keys[i].value - expected);
				if (deviation > worst)
				{
					worst = deviation;
					worstIndex = i;
				}
			}
			if (worst > tolerance && worstIndex > first)
			{
				keep[worstIndex] = true;
				stack.Push(new[] { first, worstIndex });
				stack.Push(new[] { worstIndex, last });
			}
		}
		var reduced = new List<Keyframe>(keys.Length);
		for (int i = 0; i < keys.Length; i++)
		{
			if (keep[i])
			{
				reduced.Add(keys[i]);
			}
		}
		return reduced.ToArray();
	}

	private static void AddSteppedCurve(AnimationClip clip, string path, string property, List<float> times, Func<int, float> value)
	{
		var keys = new List<Keyframe>();
		float previous = float.NaN;
		for (int i = 0; i < times.Count; i++)
		{
			float current = value(i);
			if (i == 0 || !Mathf.Approximately(previous, current))
			{
				keys.Add(new Keyframe(times[i], current));
			}
			previous = current;
		}
		if (keys.Count == 0)
		{
			keys.Add(new Keyframe(0f, value(0)));
		}
		var curve = new AnimationCurve(keys.ToArray());
		for (int i = 0; i < keys.Count; i++)
		{
			AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
			AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
		}
		AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Renderer), property), curve);
	}

	private static void ConfigurePlayback(Rig rig, SpineBakeOptions options)
	{
		var so = new SerializedObject(rig.Playback);
		so.FindProperty("m_Clip").objectReferenceValue = options.AutoPlay ? rig.DefaultClip : null;
		SerializedProperty clips = so.FindProperty("m_Clips");
		clips.arraySize = rig.ClipPaths.Count;
		SerializedProperty names = so.FindProperty("m_ClipNames");
		names.arraySize = rig.ClipNames.Count;
		SerializedProperty wraps = so.FindProperty("m_ClipWrapModes");
		wraps.arraySize = rig.ClipWraps.Count;
		for (int i = 0; i < rig.ClipPaths.Count; i++)
		{
			clips.GetArrayElementAtIndex(i).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AnimationClip>(rig.ClipPaths[i]);
			names.GetArrayElementAtIndex(i).stringValue = rig.ClipNames[i];
			wraps.GetArrayElementAtIndex(i).enumValueIndex = (int)rig.ClipWraps[i];
		}
		so.FindProperty("m_PlayAutomatically").boolValue = options.AutoPlay && rig.DefaultClip != null;
		so.FindProperty("m_WrapMode").enumValueIndex = (int)PlaybackWrapMode.Default;
		so.FindProperty("m_Clock").enumValueIndex = (int)PlaybackClock.Normal;
		so.FindProperty("m_Culling").enumValueIndex = (int)PlaybackCulling.AlwaysAnimate;
		so.FindProperty("m_AnimatePhysics").boolValue = false;
		so.ApplyModifiedPropertiesWithoutUndo();
	}

	private static void PrepareFolders(string outputFolder)
	{
		EnsureFolder(outputFolder);
		EnsureFolder(Path.Combine(outputFolder, "Clips").Replace('\\', '/'));
		EnsureFolder(Path.Combine(outputFolder, "Meshes").Replace('\\', '/'));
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

	private static string Sanitize(string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return "None";
		}
		var builder = new StringBuilder(value.Length);
		foreach (char c in value)
		{
			builder.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
		}
		return builder.ToString();
	}

	private struct BoneFrame
	{
		public float Time;

		public Matrix2x3 Local;
	}

	internal struct Matrix2x3
	{
		public float A;

		public float B;

		public float C;

		public float D;

		public float Tx;

		public float Ty;

		public static Matrix2x3 Identity => new Matrix2x3 { A = 1f, B = 0f, C = 0f, D = 1f, Tx = 0f, Ty = 0f };

		public static Matrix2x3 FromBone(Bone bone)
		{
			return new Matrix2x3
			{
				A = bone.A,
				B = bone.B,
				C = bone.C,
				D = bone.D,
				Tx = bone.WorldX,
				Ty = bone.WorldY,
			};
		}

		public Matrix2x3 Inverse()
		{
			float determinant = A * D - B * C;
			if (Mathf.Abs(determinant) < 1e-12f)
			{
				return Identity;
			}
			float inv = 1f / determinant;
			return new Matrix2x3
			{
				A = D * inv,
				B = -B * inv,
				C = -C * inv,
				D = A * inv,
				Tx = (B * Ty - D * Tx) * inv,
				Ty = (C * Tx - A * Ty) * inv,
			};
		}

		public static Matrix2x3 operator *(Matrix2x3 left, Matrix2x3 right)
		{
			return new Matrix2x3
			{
				A = left.A * right.A + left.B * right.C,
				B = left.A * right.B + left.B * right.D,
				C = left.C * right.A + left.D * right.C,
				D = left.C * right.B + left.D * right.D,
				Tx = left.A * right.Tx + left.B * right.Ty + left.Tx,
				Ty = left.C * right.Tx + left.D * right.Ty + left.Ty,
			};
		}

		public float Rotation => Mathf.Atan2(C, A) * Mathf.Rad2Deg;

		public float ScaleX => Mathf.Sqrt(A * A + C * C);

		public float ScaleY
		{
			get
			{
				float sx = ScaleX;
				if (sx < 1e-8f)
				{
					return Mathf.Sqrt(B * B + D * D);
				}
				return (A * D - B * C) / sx;
			}
		}

		public float Shear
		{
			get
			{
				float sx = ScaleX;
				float sy = ScaleY;
				if (sx < 1e-8f || Mathf.Abs(sy) < 1e-8f)
				{
					return 0f;
				}
				float cos = A / sx;
				float sin = C / sx;
				float expectedB = -sy * sin;
				float expectedD = sy * cos;
				return Mathf.Max(Mathf.Abs(B - expectedB), Mathf.Abs(D - expectedD));
			}
		}
	}
}
