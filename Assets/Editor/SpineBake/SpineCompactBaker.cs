using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Spine;
using Spine.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Animation = Spine.Animation;
using Object = UnityEngine.Object;

/// <summary>
/// Parsed-timeline compact baker. Ordinary bones keep Unity's Transform
/// hierarchy; a compact clip stores the authored local channels, the exact
/// CurveTimeline easing tables, the slot attachment, colour and draw-order
/// keys and the events. Region renderers share unit quads by UV set and are
/// parented to their slot bone, so the hierarchy does the matrix work. Every
/// renderer keeps one sorting order; the draw order is a local depth step
/// (SpineCompactSkeleton.DrawOrderDepth). The baked prefab has no initial
/// animation; the cutover copies the source's.
/// </summary>
public static class SpineCompactBaker
{
	private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

	public static SpineBakeResult BakeRig(SkeletonDataAsset dataAsset, SpineBakeOptions options)
	{
		SkeletonData data = Load(dataAsset);
		PrepareFolders(options.OutputFolder);
		var result = new SpineBakeResult();
		var root = new GameObject(string.IsNullOrEmpty(options.PrefabName) ? dataAsset.name + "_Baked" : options.PrefabName);
		try
		{
			var skeleton = new Skeleton(data);
			skeleton.SetSkin(FindSkin(data, options.SkinName));
			skeleton.SetToSetupPose();
			skeleton.UpdateWorldTransform();
			var bones = CreateHierarchy(root, skeleton, data, result);
			var geometry = new List<SpineCompactGeometry>();
			int renderers = CreateRenderers(root, skeleton, data, options, result, bones, geometry);
			var clips = new List<SpineCompactClipData>();
			foreach (Animation animation in data.Animations)
			{
				SpineCompactClipData clip = BuildClip(data, skeleton, animation, root, bones, Array.Empty<string>());
				clip.Geometry = geometry.ToArray();
				clips.Add(clip);
			}
			if (clips.Count == 0) throw new InvalidOperationException(dataAsset.name + " has no animations.");
			Object.DestroyImmediate(root.GetComponent<SpineCompactSetupHolder>());
			TextAsset asset = SaveClips(options, clips);
			var playback = root.AddComponent<SpineCompactPlayback>();
			playback.Configure(asset, string.Empty, false);
			playback.SetDefaultMix(dataAsset.defaultMix);
			string prefabPath = Path.Combine(options.OutputFolder, root.name + ".prefab").Replace('\\', '/');
			PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
			AssetDatabase.SaveAssets();
			result.PrefabPath = prefabPath;
			result.ClipPaths.Add(AssetDatabase.GetAssetPath(asset));
			result.RendererCount = renderers;
			return result;
		}
		finally
		{
			Object.DestroyImmediate(root);
		}
	}

	public static SpineBakeResult BakeElPorkado(SkeletonDataAsset dataAsset, SpineBakeOptions options)
	{
		SkeletonData data = Load(dataAsset);
		PrepareFolders(options.OutputFolder);
		var result = new SpineBakeResult();
		var root = new GameObject(string.IsNullOrEmpty(options.PrefabName) ? "ElPorkado_Baked" : options.PrefabName);
		try
		{
			var skeleton = new Skeleton(data);
			skeleton.SetSkin(FindSkin(data, options.SkinName));
			skeleton.SetToSetupPose();
			skeleton.UpdateWorldTransform();
			var bones = CreateHierarchy(root, skeleton, data, result);
			var geometry = new List<SpineCompactGeometry>();
			var renderers = CreateRenderers(root, skeleton, data, options, result, bones, geometry);
			Animation animation = data.FindAnimation(options.DefaultAnimation);
			if (animation == null)
			{
				animation = data.Animations.Count > 0 ? data.Animations.Items[0] : null;
			}
			if (animation == null)
			{
				throw new InvalidOperationException("ElPorkado has no animation.");
			}
			SpineCompactClipData clip = BuildClip(data, skeleton, animation, root, bones, "Ear_L", "Ear_R");
			clip.Geometry = geometry.ToArray();
			Object.DestroyImmediate(root.GetComponent<SpineCompactSetupHolder>());
			TextAsset asset = SaveClip(options, clip);
			var playback = root.AddComponent<SpineCompactPlayback>();
			playback.Configure(asset, string.Empty, false);
			playback.SetDefaultMix(dataAsset.defaultMix);
			string prefabPath = Path.Combine(options.OutputFolder, root.name + ".prefab").Replace('\\', '/');
			PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
			AssetDatabase.SaveAssets();
			result.PrefabPath = prefabPath;
			result.ClipPaths.Add(AssetDatabase.GetAssetPath(asset));
			result.RendererCount = renderers;
			return result;
		}
		finally
		{
			Object.DestroyImmediate(root);
		}
	}

	public static SpineBakeResult BakeWheelOnto(GameObject root, SkeletonDataAsset dataAsset, SpineBakeOptions options, IDictionary<string, Transform> boneMap)
	{
		SkeletonData data = Load(dataAsset);
		PrepareFolders(options.OutputFolder);
		var result = new SpineBakeResult();
		var skeleton = new Skeleton(data);
		skeleton.SetSkin(FindSkin(data, options.SkinName));
		skeleton.SetToSetupPose();
		skeleton.UpdateWorldTransform();

		Transform rootFollower = boneMap["root"];
		Transform shakeFollower = boneMap["BN_Shake"];
		var followerSetup = new[]
		{
			Setup(rootFollower), Setup(shakeFollower),
		};
		SpineCompactClipData popUp = BuildWheelClip(data, "PopUp", rootFollower, shakeFollower);
		SpineCompactClipData shake = BuildWheelClip(data, "Shake", rootFollower, shakeFollower);
		string clipFolder = Path.Combine(options.OutputFolder, "Clips").Replace('\\', '/');
		EnsureFolder(clipFolder);
		string clipPath = Path.Combine(clipFolder, "Wheel_Parent_Compact.bytes").Replace('\\', '/');

		var renderers = new List<SpineBakedRenderer>();
		Attachment bg = skeleton.FindSlot("bg")?.Attachment;
		if (!(bg is RegionAttachment region))
		{
			throw new InvalidOperationException("Wheel bg attachment is not a region.");
		}
		SpineCompactGeometry geometry = BuildUnitGeometry(region);
		popUp.Geometry = new[] { geometry };
		shake.Geometry = new[] { geometry };
		File.WriteAllBytes(clipPath, SpineCompactFormat.Pack(new[] { popUp, shake }));
		AssetDatabase.ImportAsset(clipPath);
		TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(clipPath);
		GameObject bgObject = new GameObject("Baked_bg_bg");
		bgObject.transform.SetParent(shakeFollower, false);
		Rect rect = RegionRect(region);
		bgObject.transform.localPosition = new Vector3(rect.x + rect.width * 0.5f, rect.y + rect.height * 0.5f, 0f);
		bgObject.transform.localScale = new Vector3(rect.width, rect.height, 1f);
		MeshFilter filter = bgObject.AddComponent<MeshFilter>();
		filter.sharedMesh = null;
		MeshRenderer renderer = bgObject.AddComponent<MeshRenderer>();
		renderer.sharedMaterial = SpineBaker.GetMaterial(bg);
		renderer.shadowCastingMode = ShadowCastingMode.Off;
		renderer.receiveShadows = false;
		renderer.sortingOrder = options.SortingOrder;
		SpineBakedRenderer baked = bgObject.AddComponent<SpineBakedRenderer>();
		baked.MeshIndex = 0;
		baked.SlotIndex = 0;
		baked.SlotName = "bg";
		baked.AttachmentName = "bg";
		baked.SetupEnabled = true;
		SetRendererColors(baked, skeleton.Slots.Items[0], region, false);
		renderers.Add(baked);

		// Remove the old root region renderer and the old playback.
		MeshFilter rootFilter = root.GetComponent<MeshFilter>();
		if (rootFilter != null)
		{
			Object.DestroyImmediate(rootFilter);
		}
		MeshRenderer rootRenderer = root.GetComponent<MeshRenderer>();
		if (rootRenderer != null)
		{
			Object.DestroyImmediate(rootRenderer);
		}
		RiseAndSwine.Modding.AnimationPlayback oldPlayback = root.GetComponent<RiseAndSwine.Modding.AnimationPlayback>();
		if (oldPlayback != null)
		{
			Object.DestroyImmediate(oldPlayback);
		}
		var playback = root.AddComponent<SpineCompactPlayback>();
		playback.Configure(asset, string.Empty, false);
		playback.SetDefaultMix(dataAsset.defaultMix);
		result.ClipPaths.Add(clipPath);
		result.RendererCount = renderers.Count;
		string prefabPath = Path.Combine(options.OutputFolder, root.name + ".prefab").Replace('\\', '/');
		PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
		AssetDatabase.SaveAssets();
		result.PrefabPath = prefabPath;
		return result;
	}

	/// <summary>Set the follower setup before the compact tracks run.</summary>
	private static SpineCompactTransformSetup Setup(Transform transform)
	{
		return new SpineCompactTransformSetup
		{
			Path = AnimationUtility.CalculateTransformPath(transform, transform.root),
			Position = transform.localPosition,
			Rotation = transform.localRotation,
			Scale = transform.localScale,
		};
	}

	private static SkeletonData Load(SkeletonDataAsset dataAsset)
	{
		if (dataAsset == null)
		{
			throw new ArgumentNullException(nameof(dataAsset));
		}
		SkeletonData data = dataAsset.GetSkeletonData(false);
		if (data == null)
		{
			throw new InvalidOperationException("Could not load " + dataAsset.name + ".");
		}
		return data;
	}

	private static Skin FindSkin(SkeletonData data, string skinName)
	{
		Skin skin = string.IsNullOrEmpty(skinName) ? data.DefaultSkin : data.FindSkin(skinName);
		if (skin == null)
		{
			throw new InvalidOperationException("Skin '" + skinName + "' was not found.");
		}
		return skin;
	}

	private static Dictionary<string, Transform> CreateHierarchy(GameObject root, Skeleton skeleton, SkeletonData data, SpineBakeResult result)
	{
		var bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
		var transforms = new Transform[data.Bones.Count];
		for (int i = 0; i < data.Bones.Count; i++)
		{
			BoneData boneData = data.Bones.Items[i];
			var gameObject = new GameObject(boneData.Name);
			transforms[i] = gameObject.transform;
			bones[boneData.Name] = gameObject.transform;
		}
		var clipSetup = new List<SpineCompactBoneSetup>();
		for (int i = 0; i < data.Bones.Count; i++)
		{
			BoneData boneData = data.Bones.Items[i];
			Bone bone = skeleton.Bones.Items[i];
			Transform transform = transforms[i];
			bool ear = boneData.Name == "Ear_L" || boneData.Name == "Ear_R";
			if (ear)
			{
				transform.SetParent(root.transform, false);
				SpineBaker.Matrix2x3 world = SpineBaker.GetRootMatrix(skeleton, bone);
				transform.localPosition = new Vector3(world.Tx, world.Ty, 0f);
				transform.localRotation = Quaternion.Euler(0f, 0f, world.Rotation);
				transform.localScale = new Vector3(world.ScaleX, world.ScaleY, 1f);
				result.WorstDecompositionError = Mathf.Max(result.WorstDecompositionError, world.Shear);
			}
			else
			{
				Transform parent = root.transform;
				if (boneData.Parent != null && bones.TryGetValue(boneData.Parent.Name, out Transform parentBone))
				{
					parent = parentBone;
				}
				transform.SetParent(parent, false);
				SpineBaker.Matrix2x3 local = SpineBaker.GetLocalMatrix(skeleton, bone, boneData.Parent);
				transform.localPosition = new Vector3(local.Tx, local.Ty, 0f);
				transform.localRotation = Quaternion.Euler(0f, 0f, local.Rotation);
				transform.localScale = new Vector3(local.ScaleX, local.ScaleY, 1f);
				result.WorstDecompositionError = Mathf.Max(result.WorstDecompositionError, local.Shear);
			}
			clipSetup.Add(new SpineCompactBoneSetup
			{
				Path = AnimationUtility.CalculateTransformPath(transform, root.transform),
				Position = transform.localPosition,
				Rotation = transform.localRotation.eulerAngles.z,
				Scale = transform.localScale,
			});
		}
		// Keep the setup list on the root component for the clip builder.
		var holder = root.AddComponent<SpineCompactSetupHolder>();
		holder.Setup = clipSetup.ToArray();
		return bones;
	}

	private static int CreateRenderers(GameObject root, Skeleton skeleton, SkeletonData data, SpineBakeOptions options, SpineBakeResult result, Dictionary<string, Transform> bones, List<SpineCompactGeometry> geometry)
	{
		var meshes = new Dictionary<string, int>(StringComparer.Ordinal);
		int count = 0;
		for (int s = 0; s < data.Slots.Count; s++)
		{
			Slot slot = skeleton.Slots.Items[s];
			SlotData slotData = data.Slots.Items[s];
			if (slot.Attachment != null && !(slot.Attachment is RegionAttachment))
			{
				throw new InvalidOperationException("Only region attachments are supported by the compact pilot: " + slot.Attachment.GetType().Name);
			}
			if (!bones.TryGetValue(slotData.BoneData.Name, out Transform bone))
			{
				throw new InvalidOperationException("Missing bone for slot " + slotData.Name);
			}
			if (slotData.BlendMode != Spine.BlendMode.normal)
			{
				// FillVerts zeroes the alpha of additive slots; no baked rig
				// needs it yet, so refuse rather than draw it wrong.
				throw new InvalidOperationException("Slot " + slotData.Name + " uses blend mode " + slotData.BlendMode + "; only normal slots are baked.");
			}
			foreach (Attachment attachment in CollectVariants(skeleton, data, s))
			{
				if (!(attachment is RegionAttachment region))
				{
					throw new InvalidOperationException("Only region attachments are supported by the compact pilot.");
				}
				string key = MeshKey(region);
				if (!meshes.TryGetValue(key, out int meshIndex))
				{
					meshIndex = geometry.Count;
					geometry.Add(BuildUnitGeometry(region));
					meshes[key] = meshIndex;
				}
				GameObject rendererObject = new GameObject("Baked_" + Sanitize(slotData.Name) + "_" + Sanitize(attachment.Name));
				rendererObject.transform.SetParent(bone, false);
				Rect rect = RegionRect(region);
				rendererObject.transform.localPosition = new Vector3(rect.x + rect.width * 0.5f, rect.y + rect.height * 0.5f, SpineCompactSkeleton.DrawDepth(s, data.Slots.Count));
				rendererObject.transform.localScale = new Vector3(rect.width, rect.height, 1f);
				MeshFilter filter = rendererObject.AddComponent<MeshFilter>();
				filter.sharedMesh = null;
				MeshRenderer renderer = rendererObject.AddComponent<MeshRenderer>();
				renderer.sharedMaterial = SpineBaker.GetMaterial(attachment);
				renderer.shadowCastingMode = ShadowCastingMode.Off;
				renderer.receiveShadows = false;
				renderer.sortingLayerID = options.SortingLayerId;
				renderer.sortingOrder = options.SortingOrder;
				SpineBakedRenderer baked = rendererObject.AddComponent<SpineBakedRenderer>();
				baked.MeshIndex = meshIndex;
				baked.SlotIndex = s;
				baked.SlotName = slotData.Name;
				baked.AttachmentName = attachment.Name;
				baked.SetupEnabled = slot.Attachment == attachment;
				SetRendererColors(baked, slot, region, HasColor(data, s));
				count++;
				result.VertexCount += 4;
			}
		}
		return count;
	}

	private static List<Attachment> CollectVariants(Skeleton skeleton, SkeletonData data, int slotIndex)
	{
		var variants = new List<Attachment>();
		var seen = new HashSet<string>(StringComparer.Ordinal);
		Skin skin = skeleton.Skin;
		skin?.FindAttachmentsForSlot(slotIndex, variants);
		if (data.DefaultSkin != null && data.DefaultSkin != skin)
		{
			data.DefaultSkin.FindAttachmentsForSlot(slotIndex, variants);
		}
		Slot slot = skeleton.Slots.Items[slotIndex];
		if (slot.Attachment != null)
		{
			variants.Add(slot.Attachment);
		}
		foreach (Animation animation in data.Animations)
		{
			foreach (Timeline timeline in animation.Timelines)
			{
				if (timeline is AttachmentTimeline attachment)
				{
					if (attachment.SlotIndex != slotIndex)
					{
						continue;
					}
					foreach (string name in attachment.AttachmentNames)
					{
						if (!string.IsNullOrEmpty(name))
						{
							Attachment found = skeleton.GetAttachment(slotIndex, name);
							if (found != null)
							{
								variants.Add(found);
							}
						}
					}
				}
			}
		}
		var unique = new List<Attachment>();
		foreach (Attachment attachment in variants)
		{
			if (attachment == null || !seen.Add(attachment.Name ?? string.Empty))
			{
				continue;
			}
			unique.Add(attachment);
		}
		return unique;
	}

	private static bool HasColor(SkeletonData data, int slotIndex)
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

	/// <summary>
	/// The slot's setup colour and the attachment's colour, which the runtime
	/// multiplies per frame. A renderer gets its own colour mesh only when the
	/// product can differ from opaque white.
	/// </summary>
	private static void SetRendererColors(SpineBakedRenderer baked, Slot slot, RegionAttachment region, bool animated)
	{
		baked.SlotColor = new Color(slot.Data.R, slot.Data.G, slot.Data.B, slot.Data.A);
		baked.AttachmentColor = new Color(region.R, region.G, region.B, region.A);
		Color32 setup = SpineCompactSkeleton.VertexColor(baked.SlotColor, baked.AttachmentColor);
		bool white = setup.r == 255 && setup.g == 255 && setup.b == 255 && setup.a == 255;
		SetAnimateColor(baked, animated || !white);
	}

	private static SpineCompactClipData BuildClip(SkeletonData data, Skeleton skeleton, Animation animation, GameObject root, Dictionary<string, Transform> bones, params string[] earBones)
	{
		var clip = new SpineCompactClipData
		{
			Name = animation.Name,
			Duration = animation.Duration,
			SlotCount = data.Slots.Count,
			Setup = root.GetComponent<SpineCompactSetupHolder>().Setup,
			Bones = Array.Empty<SpineCompactBoneTrack>(),
			Ears = Array.Empty<SpineCompactEarTrack>(),
			Followers = Array.Empty<SpineCompactFollowerTrack>(),
			Slots = Array.Empty<SpineCompactSlotTrack>(),
			Colors = Array.Empty<SpineCompactColorTrack>(),
			FollowerSetup = Array.Empty<SpineCompactTransformSetup>(),
			Events = Array.Empty<SpineCompactEvent>(),
		};
		var catalog = new CurveCatalog();
		var boneTracks = new List<SpineCompactBoneTrack>();
		var earTracks = new List<SpineCompactEarTrack>();
		var slotTracks = new List<SpineCompactSlotTrack>();
		var colorTracks = new List<SpineCompactColorTrack>();
		var eventRecords = new List<SpineCompactEvent>();
		foreach (Timeline timeline in animation.Timelines)
		{
			if (timeline is RotateTimeline rotate)
			{
				BoneData boneData = data.Bones.Items[rotate.BoneIndex];
				AddBoneTrack(boneTracks, rotate, BonePath(root, bones, boneData.Name), 1, boneData.Rotation, 0f, 0f, catalog);
			}
			else if (timeline is ScaleTimeline scale)
			{
				BoneData boneData = data.Bones.Items[scale.BoneIndex];
				AddBoneTrack(boneTracks, scale, BonePath(root, bones, boneData.Name), 2, 0f, boneData.ScaleX, boneData.ScaleY, catalog);
			}
			else if (timeline is TranslateTimeline translate)
			{
				BoneData boneData = data.Bones.Items[translate.BoneIndex];
				AddBoneTrack(boneTracks, translate, BonePath(root, bones, boneData.Name), 0, 0f, boneData.X, boneData.Y, catalog);
			}
			else if (timeline is ShearTimeline)
			{
				throw new InvalidOperationException("Shear timelines are not supported by the compact pilot.");
			}
			else if (timeline is AttachmentTimeline attachment)
			{
				slotTracks.Add(BuildAttachmentTrack(skeleton, attachment));
			}
			else if (timeline is ColorTimeline color)
			{
				colorTracks.Add(BuildColorTrack(color, catalog));
			}
			else if (timeline is DrawOrderTimeline drawOrder)
			{
				clip.DrawOrder = new SpineCompactDrawOrderTrack
				{
					Times = (float[])drawOrder.Frames.Clone(),
					Orders = (int[][])drawOrder.DrawOrders.Clone(),
				};
			}
			else if (timeline is EventTimeline eventTimeline)
			{
				// Keep the timeline's own order: same-time events fire in it.
				foreach (Spine.Event record in eventTimeline.Events)
				{
					eventRecords.Add(new SpineCompactEvent
					{
						Time = record.Time,
						Name = record.Data.Name,
						Int = record.Int,
						Float = record.Float,
						String = record.String,
					});
				}
			}
		}
		clip.Bones = boneTracks.ToArray();
		if (earBones != null)
		{
			foreach (string name in earBones)
			{
				AddEarTracks(earTracks, data, animation, root, bones, name, catalog);
			}
		}
		clip.Ears = earTracks.ToArray();
		clip.Slots = slotTracks.ToArray();
		clip.Colors = colorTracks.ToArray();
		clip.CurveCatalog = catalog.Data.ToArray();
		clip.Events = eventRecords.ToArray();
		return clip;
	}

	/// <summary>
	/// Resolves each key through the baked skin and the default skin, as
	/// AttachmentTimeline.Apply does with Skeleton.GetAttachment, so the clip
	/// names the attachment the renderer was built for.
	/// </summary>
	private static SpineCompactSlotTrack BuildAttachmentTrack(Skeleton skeleton, AttachmentTimeline timeline)
	{
		var names = new string[timeline.AttachmentNames.Length];
		for (int i = 0; i < names.Length; i++)
		{
			string key = timeline.AttachmentNames[i];
			names[i] = key != null ? skeleton.GetAttachment(timeline.SlotIndex, key)?.Name : null;
		}
		return new SpineCompactSlotTrack
		{
			SlotIndex = timeline.SlotIndex,
			Times = (float[])timeline.Frames.Clone(),
			AttachmentNames = names,
		};
	}

	private static string BonePath(GameObject root, Dictionary<string, Transform> bones, string boneName)
	{
		return bones.TryGetValue(boneName, out Transform transform) ? AnimationUtility.CalculateTransformPath(transform, root.transform) : boneName;
	}

	private static void AddBoneTrack(List<SpineCompactBoneTrack> tracks, CurveTimeline timeline, string boneName, int kind, float dataRotation, float dataScaleX, float dataScaleY, CurveCatalog catalog)
	{
		float[] frames = GetFrames(timeline);
		int stride = kind == 1 ? 2 : 3;
		int count = frames.Length / stride;
		var times = new float[count];
		var x = new float[count];
		var y = new float[count];
		var types = new byte[Math.Max(0, count - 1)];
		var offsets = new int[Math.Max(0, count - 1)];
		for (int i = 0; i < count; i++)
		{
			times[i] = frames[i * stride];
			x[i] = frames[i * stride + 1];
			if (kind != 1)
			{
				y[i] = frames[i * stride + 2];
			}
			if (i < count - 1)
			{
				types[i] = (byte)timeline.GetCurveType(i);
				offsets[i] = -1;
				if (types[i] == 2)
				{
					offsets[i] = catalog.Add(timeline, i);
				}
			}
		}
		tracks.Add(new SpineCompactBoneTrack
		{
			Path = boneName,
			Kind = kind,
			DataX = kind == 0 ? dataScaleX : 0f,
			DataY = kind == 0 ? dataScaleY : 0f,
			DataRotation = kind == 1 ? dataRotation : 0f,
			DataScaleX = kind == 2 ? dataScaleX : 1f,
			DataScaleY = kind == 2 ? dataScaleY : 1f,
			Times = times,
			X = x,
			Y = y,
			CurveTypes = types,
			CurveOffsets = offsets,
			Curves = Array.Empty<float>(),
		});
	}

	/// <summary>The slot's own RGBA keys; the attachment colour is applied at render time.</summary>
	private static SpineCompactColorTrack BuildColorTrack(ColorTimeline timeline, CurveCatalog catalog)
	{
		float[] frames = timeline.Frames;
		int count = timeline.FrameCount;
		var times = new float[count];
		var colors = new Color[count];
		var types = new byte[count - 1];
		var offsets = new int[count - 1];
		for (int i = 0; i < count; i++)
		{
			times[i] = frames[i * 5];
			colors[i] = new Color(frames[i * 5 + 1], frames[i * 5 + 2], frames[i * 5 + 3], frames[i * 5 + 4]);
			if (i < count - 1)
			{
				types[i] = (byte)timeline.GetCurveType(i);
				offsets[i] = -1;
				if (types[i] == 2)
				{
					offsets[i] = catalog.Add(timeline, i);
				}
			}
		}
		return new SpineCompactColorTrack
		{
			SlotIndex = timeline.SlotIndex,
			Times = times,
			Colors = colors,
			CurveTypes = types,
			CurveOffsets = offsets,
			Curves = Array.Empty<float>(),
		};
	}

	private static void AddEarTracks(List<SpineCompactEarTrack> tracks, SkeletonData data, Animation animation, GameObject root, Dictionary<string, Transform> bones, string earName, CurveCatalog catalog)
	{
		BoneData ear = data.FindBone(earName);
		if (ear == null || ear.Parent == null)
		{
			return;
		}
		var chain = new List<string>();
		for (BoneData parent = ear.Parent; parent != null; parent = parent.Parent)
		{
			chain.Add(BonePath(root, bones, parent.Name));
		}
		chain.Reverse();
		string facePath = BonePath(root, bones, ear.Parent.Name);
		string earPath = BonePath(root, bones, ear.Name);
		AddEarTrack(tracks, animation, earPath, facePath, chain.ToArray(), 0, ear, catalog);
		AddEarTrack(tracks, animation, earPath, facePath, chain.ToArray(), 1, ear, catalog);
		AddEarTrack(tracks, animation, earPath, facePath, chain.ToArray(), 2, ear, catalog);
	}

	private static void AddEarTrack(List<SpineCompactEarTrack> tracks, Animation animation, string earPath, string facePath, string[] chain, int kind, BoneData ear, CurveCatalog catalog)
	{
		CurveTimeline timeline = null;
		foreach (Timeline candidate in animation.Timelines)
		{
			if (kind == 1 && candidate is RotateTimeline rotate && rotate.BoneIndex == ear.Index)
			{
				timeline = rotate;
				break;
			}
			if (kind == 0 && candidate is TranslateTimeline translate && !(candidate is ScaleTimeline) && translate.BoneIndex == ear.Index)
			{
				timeline = translate;
				break;
			}
			if (kind == 2 && candidate is ScaleTimeline scale && scale.BoneIndex == ear.Index)
			{
				timeline = scale;
				break;
			}
		}
		float[] times;
		float[] x;
		float[] y;
		byte[] types;
		int[] offsets;
		if (timeline != null)
		{
			float[] frames = GetFrames(timeline);
			int stride = kind == 1 ? 2 : 3;
			int count = frames.Length / stride;
			times = new float[count];
			x = new float[count];
			y = new float[count];
			types = new byte[Math.Max(0, count - 1)];
			offsets = new int[Math.Max(0, count - 1)];
			for (int i = 0; i < count; i++)
			{
				times[i] = frames[i * stride];
				x[i] = frames[i * stride + 1];
				if (kind != 1)
				{
					y[i] = frames[i * stride + 2];
				}
				if (i < count - 1)
				{
					types[i] = (byte)timeline.GetCurveType(i);
					offsets[i] = -1;
					if (types[i] == 2)
					{
						offsets[i] = catalog.Add(timeline, i);
					}
				}
			}
		}
		else
		{
			float duration = animation.Duration > 0f ? animation.Duration : 0.0001f;
			times = new[] { 0f, duration };
			x = new[] { kind == 2 ? 1f : 0f, kind == 2 ? 1f : 0f };
			y = new[] { kind == 2 ? 1f : 0f, kind == 2 ? 1f : 0f };
			types = new byte[1];
			offsets = new[] { -1 };
		}
		tracks.Add(new SpineCompactEarTrack
		{
			Path = earPath,
			FacePath = facePath,
			RotationChain = chain,
			Kind = kind,
			DataX = ear.X,
			DataY = ear.Y,
			DataRotation = ear.Rotation,
			DataScaleX = ear.ScaleX,
			DataScaleY = ear.ScaleY,
			Times = times,
			X = x,
			Y = y,
			CurveTypes = types,
			CurveOffsets = offsets,
		});
	}

	private static SpineCompactClipData BuildWheelClip(SkeletonData data, string name, Transform rootFollower, Transform shakeFollower)
	{
		Animation animation = data.FindAnimation(name);
		if (animation == null)
		{
			throw new InvalidOperationException("Wheel animation " + name + " not found.");
		}
		var catalog = new CurveCatalog();
		var tracks = new List<SpineCompactFollowerTrack>();
		foreach (Timeline timeline in animation.Timelines)
		{
			if (timeline is EventTimeline || timeline is DrawOrderTimeline)
			{
				throw new InvalidOperationException("Wheel compact clip does not store events or draw order: " + name);
			}
		}
		AddFollowerTracks(tracks, data, animation, "root", rootFollower, catalog);
		AddFollowerTracks(tracks, data, animation, "BN_Shake", shakeFollower, catalog);
		return new SpineCompactClipData
		{
			Name = name,
			Duration = animation.Duration,
			SlotCount = data.Slots.Count,
			Setup = Array.Empty<SpineCompactBoneSetup>(),
			Bones = Array.Empty<SpineCompactBoneTrack>(),
			Ears = Array.Empty<SpineCompactEarTrack>(),
			Followers = tracks.ToArray(),
			Slots = Array.Empty<SpineCompactSlotTrack>(),
			Colors = Array.Empty<SpineCompactColorTrack>(),
			FollowerSetup = new[]
			{
				Setup(rootFollower),
				Setup(shakeFollower),
			},
			CurveCatalog = catalog.Data.ToArray(),
			Events = Array.Empty<SpineCompactEvent>(),
		};
	}

	private static void AddFollowerTracks(List<SpineCompactFollowerTrack> tracks, SkeletonData data, Animation animation, string boneName, Transform target, CurveCatalog catalog)
	{
		BoneData boneData = data.FindBone(boneName);
		if (boneData == null)
		{
			throw new InvalidOperationException("Wheel follower bone " + boneName + " not found.");
		}
		TranslateTimeline translate = null;
		ScaleTimeline scale = null;
		foreach (Timeline timeline in animation.Timelines)
		{
			if (timeline is ScaleTimeline scaleTimeline && scaleTimeline.BoneIndex == boneData.Index)
			{
				scale = scaleTimeline;
			}
			else if (timeline is TranslateTimeline translateTimeline && !(timeline is ScaleTimeline) && translateTimeline.BoneIndex == boneData.Index)
			{
				translate = translateTimeline;
			}
		}
		string path = AnimationUtility.CalculateTransformPath(target, target.root);
		if (translate != null)
		{
			AddFollowerTrack(tracks, data, animation, boneName, path, 0, translate, catalog);
		}
		if (scale != null)
		{
			AddFollowerTrack(tracks, data, animation, boneName, path, 2, scale, catalog);
		}
	}

	private static void AddFollowerTrack(List<SpineCompactFollowerTrack> tracks, SkeletonData data, Animation animation, string boneName, string path, int kind, CurveTimeline timeline, CurveCatalog catalog)
	{
		float duration = animation.Duration > 0f ? animation.Duration : 0.0001f;
		int count = 2;
		float[] times;
		if (timeline != null)
		{
			float[] frames = GetFrames(timeline);
			int stride = kind == 1 ? 2 : 3;
			count = frames.Length / stride;
			times = new float[count];
			for (int i = 0; i < count; i++)
			{
				times[i] = frames[i * stride];
			}
		}
		else
		{
			times = new[] { 0f, duration };
		}
		var x = new float[count];
		var y = new float[count];
		for (int i = 0; i < count; i++)
		{
			if (timeline != null)
			{
				float[] frames = GetFrames(timeline);
				int stride = kind == 1 ? 2 : 3;
				x[i] = frames[i * stride + 1];
				if (kind != 1)
				{
					y[i] = frames[i * stride + 2];
				}
			}
			else
			{
				x[i] = kind == 2 ? 1f : 0f;
				y[i] = kind == 2 ? 1f : 0f;
			}
		}
		var types = new byte[Math.Max(0, count - 1)];
		var offsets = new int[Math.Max(0, count - 1)];
		for (int i = 0; i < count - 1; i++)
		{
			offsets[i] = -1;
			if (timeline != null)
			{
				types[i] = (byte)timeline.GetCurveType(i);
				if (types[i] == 2)
				{
					offsets[i] = catalog.Add(timeline, i);
				}
			}
		}
		BoneData boneData = data.FindBone(boneName);
		tracks.Add(new SpineCompactFollowerTrack
		{
			Path = path,
			HasX = kind == 0,
			HasY = kind == 0,
			HasRotation = kind == 1,
			HasScaleX = kind == 2,
			HasScaleY = kind == 2,
			HasScaleZ = kind == 2,
			DataX = boneData != null ? boneData.X : 0f,
			DataY = boneData != null ? boneData.Y : 0f,
			DataRotation = boneData != null ? boneData.Rotation : 0f,
			DataScaleX = boneData != null ? boneData.ScaleX : 1f,
			DataScaleY = boneData != null ? boneData.ScaleY : 1f,
			DataScaleZ = 1f,
			Times = times,
			X = x,
			Y = y,
			Rotation = Array.Empty<float>(),
			ScaleX = Array.Empty<float>(),
			ScaleY = Array.Empty<float>(),
			ScaleZ = Array.Empty<float>(),
			CurveTypes = types,
			CurveOffsets = offsets,
			Curves = Array.Empty<float>(),
		});
	}

	private static float[] GetFrames(Timeline timeline)
	{
		switch (timeline)
		{
			case RotateTimeline rotate:
				return rotate.Frames;
			case TranslateTimeline translate:
				return translate.Frames;
			case ColorTimeline color:
				return color.Frames;
			default:
				return null;
		}
	}

	private sealed class CurveCatalog
	{
		public readonly List<float> Data = new List<float>();
		private readonly Dictionary<string, int> m_Index = new Dictionary<string, int>(StringComparer.Ordinal);

		public int Add(CurveTimeline timeline, int frameIndex)
		{
			FieldInfo field = typeof(CurveTimeline).GetField("curves", PrivateInstance);
			float[] curves = (float[])field.GetValue(timeline);
			int source = frameIndex * 19;
			var builder = new StringBuilder(19 * 12);
			for (int i = 0; i < 19; i++)
			{
				builder.Append(curves[source + i].ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(',');
			}
			string key = builder.ToString();
			if (m_Index.TryGetValue(key, out int index))
			{
				return index;
			}
			index = Data.Count / 19;
			for (int i = 0; i < 19; i++)
			{
				Data.Add(curves[source + i]);
			}
			m_Index[key] = index;
			return index;
		}
	}

	private static string MeshKey(RegionAttachment region)
	{
		var builder = new StringBuilder();
		for (int i = 0; i < region.UVs.Length; i++)
		{
			builder.Append(region.UVs[i].ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(',');
		}
		Rect rect = RegionRect(region);
		int[] order = { 0, 6, 2, 4 };
		for (int i = 0; i < order.Length; i++)
		{
			float x = (region.Offset[order[i]] - rect.x) / rect.width;
			float y = (region.Offset[order[i] + 1] - rect.y) / rect.height;
			builder.Append(Mathf.Round(x * 10000f).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(',');
			builder.Append(Mathf.Round(y * 10000f).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(',');
		}
		return builder.ToString();
	}

	private static Rect RegionRect(RegionAttachment region)
	{
		float[] offset = region.Offset;
		float minX = Mathf.Min(Mathf.Min(offset[0], offset[2]), Mathf.Min(offset[4], offset[6]));
		float maxX = Mathf.Max(Mathf.Max(offset[0], offset[2]), Mathf.Max(offset[4], offset[6]));
		float minY = Mathf.Min(Mathf.Min(offset[1], offset[3]), Mathf.Min(offset[5], offset[7]));
		float maxY = Mathf.Max(Mathf.Max(offset[1], offset[3]), Mathf.Max(offset[5], offset[7]));
		return new Rect(minX, minY, maxX - minX, maxY - minY);
	}

	private static SpineCompactGeometry BuildUnitGeometry(RegionAttachment region)
	{
		Rect rect = RegionRect(region);
		int[] order = { 0, 6, 2, 4 };
		var geometry = new SpineCompactGeometry
		{
			Vertices = new Vector3[4],
			UVs = new Vector2[4],
		};
		for (int i = 0; i < 4; i++)
		{
			geometry.Vertices[i] = new Vector3(
				(region.Offset[order[i]] - rect.x) / rect.width - 0.5f,
				(region.Offset[order[i] + 1] - rect.y) / rect.height - 0.5f,
				0f);
			geometry.UVs[i] = new Vector2(region.UVs[order[i]], region.UVs[order[i] + 1]);
		}
		return geometry;
	}

	private static TextAsset SaveClips(SpineBakeOptions options, IList<SpineCompactClipData> clips)
	{
		string clipFolder = Path.Combine(options.OutputFolder, "Clips").Replace('\\', '/');
		EnsureFolder(clipFolder);
		string path = Path.Combine(clipFolder, Sanitize(options.PrefabName ?? clips[0].Name) + "_Compact.bytes").Replace('\\', '/');
		File.WriteAllBytes(path, SpineCompactFormat.Pack(new List<SpineCompactClipData>(clips).ToArray()));
		AssetDatabase.ImportAsset(path);
		return AssetDatabase.LoadAssetAtPath<TextAsset>(path);
	}

	private static TextAsset SaveClip(SpineBakeOptions options, SpineCompactClipData data)
	{
		string clipFolder = Path.Combine(options.OutputFolder, "Clips").Replace('\\', '/');
		EnsureFolder(clipFolder);
		string path = Path.Combine(clipFolder, Sanitize(data.Name) + "_Compact.bytes").Replace('\\', '/');
		File.WriteAllBytes(path, SpineCompactFormat.Pack(new[] { data }));
		AssetDatabase.ImportAsset(path);
		return AssetDatabase.LoadAssetAtPath<TextAsset>(path);
	}

	private static void SetAnimateColor(SpineBakedRenderer renderer, bool animate)
	{
		var serialized = new SerializedObject(renderer);
		serialized.FindProperty("m_AnimateColor").boolValue = animate;
		serialized.ApplyModifiedPropertiesWithoutUndo();
	}

	private static void PrepareFolders(string outputFolder)
	{
		EnsureFolder(outputFolder);
		EnsureFolder(Path.Combine(outputFolder, "Clips").Replace('\\', '/'));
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

	private static string Sanitize(string name)
	{
		var builder = new StringBuilder();
		foreach (char c in name)
		{
			builder.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
		}
		return builder.ToString();
	}
}

/// <summary>Transient builder holder for the setup list; removed before saving.</summary>
public sealed class SpineCompactSetupHolder : MonoBehaviour
{
	public SpineCompactBoneSetup[] Setup;
}
