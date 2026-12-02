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
/// keys and the events. Each region attachment gets a data-only
/// SpineBakedRenderer parented to its slot bone (the hierarchy does the matrix
/// work) and the root draws them all as one mesh, as SkeletonRenderer did. The
/// baked prefab has no initial animation; the cutover copies the source's.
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
			SpineCompactConstraint[] constraints = BuildConstraints(data, skeleton, root, bones);
			var clips = new List<SpineCompactClipData>();
			foreach (Animation animation in data.Animations)
			{
				SpineCompactClipData clip = BuildClip(data, skeleton, animation, root, bones, constraints);
				clip.Geometry = geometry.ToArray();
				clips.Add(clip);
			}
			if (clips.Count == 0) throw new InvalidOperationException(dataAsset.name + " has no animations.");
			Object.DestroyImmediate(root.GetComponent<SpineCompactSetupHolder>());
			TextAsset asset = SaveClips(options, clips);
			var playback = root.AddComponent<SpineCompactPlayback>();
			playback.Configure(asset, string.Empty, false);
			playback.SetDefaultMix(dataAsset.defaultMix);
			MeshRenderer meshRenderer = root.GetComponent<MeshRenderer>();
			meshRenderer.sortingLayerID = options.SortingLayerId;
			meshRenderer.sortingOrder = options.SortingOrder;
			meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
			meshRenderer.receiveShadows = false;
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
			Transform parent = root.transform;
			if (boneData.Parent != null && bones.TryGetValue(boneData.Parent.Name, out Transform parentBone))
			{
				parent = parentBone;
			}
			transform.SetParent(parent, false);
			// Setup comes from BoneData, never from a decomposed Unity Transform:
			// the old SkeletonUtilityBone counter-scaling (Ear_R 1.003009 instead
			// of 0.846) must not leak into the baked setup.
			transform.localPosition = new Vector3(boneData.X, boneData.Y, 0f);
			transform.localRotation = Quaternion.Euler(0f, 0f, boneData.Rotation);
			transform.localScale = new Vector3(boneData.ScaleX, boneData.ScaleY, 1f);
			result.WorstDecompositionError = Mathf.Max(result.WorstDecompositionError, Mathf.Abs(boneData.ShearX) + Mathf.Abs(boneData.ShearY));
			if (!boneData.InheritRotation || !boneData.InheritScale)
			{
				SpineCompactSpecialBone marker = transform.gameObject.AddComponent<SpineCompactSpecialBone>();
				marker.InheritRotation = boneData.InheritRotation;
				marker.InheritScale = boneData.InheritScale;
				marker.ShearX = boneData.ShearX;
				marker.ShearY = boneData.ShearY;
			}
			clipSetup.Add(new SpineCompactBoneSetup
			{
				Path = AnimationUtility.CalculateTransformPath(transform, root.transform),
				Position = new Vector3(boneData.X, boneData.Y, 0f),
				Rotation = boneData.Rotation,
				Scale = new Vector3(boneData.ScaleX, boneData.ScaleY, 1f),
				InheritRotation = boneData.InheritRotation,
				InheritScale = boneData.InheritScale,
				ShearX = boneData.ShearX,
				ShearY = boneData.ShearY,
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
			if (slot.Attachment != null && !(slot.Attachment is RegionAttachment) && !(slot.Attachment is MeshAttachment) && !(slot.Attachment is PathAttachment))
			{
				throw new InvalidOperationException("Unsupported attachment type: " + slot.Attachment.GetType().Name);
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
				// A path attachment is the guide a PathConstraint follows, not a
				// drawable attachment; its vertices are baked into the constraint.
				if (attachment is PathAttachment) continue;
				bool isRegion = attachment is RegionAttachment;
				string key = isRegion ? MeshKey((RegionAttachment)attachment) : "mesh:" + attachment.Name + ":" + attachment.GetHashCode();
				if (!meshes.TryGetValue(key, out int meshIndex))
				{
					meshIndex = geometry.Count;
					geometry.Add(isRegion ? BuildUnitGeometry((RegionAttachment)attachment) : BuildMeshGeometry((MeshAttachment)attachment, data, root, bones));
					meshes[key] = meshIndex;
				}
				GameObject rendererObject = new GameObject("Baked_" + Sanitize(slotData.Name) + "_" + Sanitize(attachment.Name));
				rendererObject.transform.SetParent(bone, false);
				SpineBakedRenderer baked = rendererObject.AddComponent<SpineBakedRenderer>();
				baked.Material = SpineBaker.GetMaterial(attachment);
				baked.MeshIndex = meshIndex;
				baked.SlotIndex = s;
				baked.SlotName = slotData.Name;
				baked.BonePath = AnimationUtility.CalculateTransformPath(bone, root.transform);
				baked.AttachmentName = attachment.Name;
				baked.SetupEnabled = slot.Attachment == attachment;
				baked.SlotColor = new Color(slotData.R, slotData.G, slotData.B, slotData.A);
				if (isRegion)
				{
					RegionAttachment region = (RegionAttachment)attachment;
					Rect rect = RegionRect(region);
					rendererObject.transform.localPosition = new Vector3(rect.x + rect.width * 0.5f, rect.y + rect.height * 0.5f, 0f);
					rendererObject.transform.localScale = new Vector3(rect.width, rect.height, 1f);
					baked.AttachmentColor = new Color(region.R, region.G, region.B, region.A);
					result.VertexCount += 4;
				}
				else
				{
					MeshAttachment mesh = (MeshAttachment)attachment;
					baked.AttachmentColor = new Color(mesh.R, mesh.G, mesh.B, mesh.A);
					result.VertexCount += mesh.Vertices.Length / 2;
				}
				count++;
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

	private static SpineCompactClipData BuildClip(SkeletonData data, Skeleton skeleton, Animation animation, GameObject root, Dictionary<string, Transform> bones, SpineCompactConstraint[] constraints)
	{
		var clip = new SpineCompactClipData
		{
			Name = animation.Name,
			Duration = animation.Duration,
			SlotCount = data.Slots.Count,
			Setup = root.GetComponent<SpineCompactSetupHolder>().Setup,
			Constraints = constraints,
			ConstraintTracks = Array.Empty<SpineCompactConstraintTrack>(),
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
		var constraintTracks = new List<SpineCompactConstraintTrack>();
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
			else if (timeline is ShearTimeline shear)
			{
				BoneData boneData = data.Bones.Items[shear.BoneIndex];
				string path = BonePath(root, bones, boneData.Name);
				AddBoneTrack(boneTracks, shear, path, 3, boneData.ShearX, 0f, 0f, catalog);
				AddBoneTrack(boneTracks, shear, path, 4, boneData.ShearY, 0f, 0f, catalog);
			}
			else if (timeline is TranslateTimeline translate)
			{
				BoneData boneData = data.Bones.Items[translate.BoneIndex];
				AddBoneTrack(boneTracks, translate, BonePath(root, bones, boneData.Name), 0, 0f, boneData.X, boneData.Y, catalog);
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
			else if (timeline is IkConstraintTimeline ikConstraint)
			{
				constraintTracks.Add(BuildIkTrack(ikConstraint, catalog));
			}
			else if (timeline is TransformConstraintTimeline transformConstraint)
			{
				constraintTracks.Add(BuildTransformConstraintTrack(transformConstraint, catalog));
			}
			else if (timeline is PathConstraintSpacingTimeline pathSpacing)
			{
				constraintTracks.Add(BuildPathPositionTrack(pathSpacing, 2, catalog));
			}
			else if (timeline is PathConstraintPositionTimeline pathPosition)
			{
				constraintTracks.Add(BuildPathPositionTrack(pathPosition, 1, catalog));
			}
			else if (timeline is PathConstraintMixTimeline pathMix)
			{
				constraintTracks.Add(BuildPathMixTrack(pathMix, catalog));
			}
			else
			{
				// Never skip a timeline silently: an unsupported kind would bake a
				// pose that only the source SkeletonAnimation ever produced.
				throw new InvalidOperationException(animation.Name + " has an unsupported " + timeline.GetType().Name + " timeline.");
			}
		}
		clip.Bones = boneTracks.ToArray();
		clip.ConstraintTracks = constraintTracks.ToArray();
		clip.Ears = Array.Empty<SpineCompactEarTrack>();
		clip.Slots = slotTracks.ToArray();
		clip.Colors = colorTracks.ToArray();
		clip.CurveCatalog = catalog.Data.ToArray();
		clip.Events = eventRecords.ToArray();
		return clip;
	}

	private static SpineCompactConstraint[] BuildConstraints(SkeletonData data, Skeleton skeleton, GameObject root, Dictionary<string, Transform> bones)
	{
		var constraints = new SpineCompactConstraint[data.IkConstraints.Count + data.TransformConstraints.Count + data.PathConstraints.Count];
		int index = 0;
		foreach (IkConstraintData source in data.IkConstraints)
		{
			var constraint = new SpineCompactConstraint
			{
				Kind = 2,
				Name = source.Name,
				BonePaths = new string[source.Bones.Count],
				TargetPath = BonePath(root, bones, source.Target.Name),
				Mix = source.Mix,
				BendDirection = source.BendDirection,
			};
			for (int i = 0; i < source.Bones.Count; i++) constraint.BonePaths[i] = BonePath(root, bones, source.Bones[i].Name);
			constraints[index++] = constraint;
		}
		foreach (TransformConstraintData source in data.TransformConstraints)
		{
			var constraint = new SpineCompactConstraint
			{
				Kind = 0,
				Name = source.Name,
				BonePaths = new string[source.Bones.Count],
				TargetPath = BonePath(root, bones, source.Target.Name),
				OffsetRotation = source.OffsetRotation,
				OffsetX = source.OffsetX,
				OffsetY = source.OffsetY,
				OffsetScaleX = source.OffsetScaleX,
				OffsetScaleY = source.OffsetScaleY,
				OffsetShearY = source.OffsetShearY,
				RotateMix = source.RotateMix,
				TranslateMix = source.TranslateMix,
				ScaleMix = source.ScaleMix,
				ShearMix = source.ShearMix,
			};
			for (int i = 0; i < source.Bones.Count; i++) constraint.BonePaths[i] = BonePath(root, bones, source.Bones.Items[i].Name);
			constraints[index++] = constraint;
		}
		foreach (PathConstraintData source in data.PathConstraints)
		{
			Slot targetSlot = skeleton.Slots.Items[source.Target.Index];
			PathAttachment path = targetSlot.Attachment as PathAttachment;
			if (path == null) throw new InvalidOperationException("Path constraint " + source.Name + " target " + source.Target.Name + " has no PathAttachment.");
			if (path.Bones != null) throw new InvalidOperationException("Path constraint " + source.Name + " has a weighted path; only the unweighted form is baked.");
			var constraint = new SpineCompactConstraint
			{
				Kind = 1,
				Name = source.Name,
				BonePaths = new string[source.Bones.Count],
				TargetPath = BonePath(root, bones, source.Target.BoneData.Name),
				TargetSlotIndex = source.Target.Index,
				PathName = path.Name,
				OffsetRotation = source.OffsetRotation,
				Position = source.Position,
				Spacing = source.Spacing,
				PositionMode = (int)source.PositionMode,
				SpacingMode = (int)source.SpacingMode,
				RotateMode = (int)source.RotateMode,
				RotateMix = source.RotateMix,
				TranslateMix = source.TranslateMix,
				PathVertices = (float[])path.Vertices.Clone(),
				PathLengths = (float[])path.Lengths.Clone(),
				PathClosed = path.Closed,
				PathConstantSpeed = path.ConstantSpeed,
			};
			for (int i = 0; i < source.Bones.Count; i++) constraint.BonePaths[i] = BonePath(root, bones, source.Bones.Items[i].Name);
			constraints[index++] = constraint;
		}
		return constraints;
	}

	private static SpineCompactConstraintTrack BuildIkTrack(IkConstraintTimeline timeline, CurveCatalog catalog)
	{
		float[] frames = timeline.Frames;
		int count = frames.Length / 3;
		var track = new SpineCompactConstraintTrack
		{
			Kind = 4,
			ConstraintIndex = timeline.IkConstraintIndex,
			Times = new float[count],
			Values = new float[count * 2],
			CurveTypes = new byte[Math.Max(0, count - 1)],
			CurveOffsets = new int[Math.Max(0, count - 1)],
		};
		for (int i = 0; i < count; i++)
		{
			track.Times[i] = frames[i * 3];
			track.Values[i * 2] = frames[i * 3 + 1];
			track.Values[i * 2 + 1] = frames[i * 3 + 2];
			AddCurve(track.CurveTypes, track.CurveOffsets, timeline, i, count, catalog);
		}
		return track;
	}

	private static SpineCompactConstraintTrack BuildTransformConstraintTrack(TransformConstraintTimeline timeline, CurveCatalog catalog)
	{
		float[] frames = timeline.Frames;
		int count = frames.Length / 5;
		var track = new SpineCompactConstraintTrack
		{
			Kind = 0,
			ConstraintIndex = timeline.TransformConstraintIndex,
			Times = new float[count],
			Values = new float[count * 4],
			CurveTypes = new byte[Math.Max(0, count - 1)],
			CurveOffsets = new int[Math.Max(0, count - 1)],
		};
		for (int i = 0; i < count; i++)
		{
			track.Times[i] = frames[i * 5];
			track.Values[i * 4] = frames[i * 5 + 1];
			track.Values[i * 4 + 1] = frames[i * 5 + 2];
			track.Values[i * 4 + 2] = frames[i * 5 + 3];
			track.Values[i * 4 + 3] = frames[i * 5 + 4];
			AddCurve(track.CurveTypes, track.CurveOffsets, timeline, i, count, catalog);
		}
		return track;
	}

	private static SpineCompactConstraintTrack BuildPathPositionTrack(PathConstraintPositionTimeline timeline, int kind, CurveCatalog catalog)
	{
		float[] frames = timeline.Frames;
		int count = frames.Length / 2;
		var track = new SpineCompactConstraintTrack
		{
			Kind = kind,
			ConstraintIndex = timeline.PathConstraintIndex,
			Times = new float[count],
			Values = new float[count],
			CurveTypes = new byte[Math.Max(0, count - 1)],
			CurveOffsets = new int[Math.Max(0, count - 1)],
		};
		for (int i = 0; i < count; i++)
		{
			track.Times[i] = frames[i * 2];
			track.Values[i] = frames[i * 2 + 1];
			AddCurve(track.CurveTypes, track.CurveOffsets, timeline, i, count, catalog);
		}
		return track;
	}

	private static SpineCompactConstraintTrack BuildPathMixTrack(PathConstraintMixTimeline timeline, CurveCatalog catalog)
	{
		float[] frames = timeline.Frames;
		int count = frames.Length / 3;
		var track = new SpineCompactConstraintTrack
		{
			Kind = 3,
			ConstraintIndex = timeline.PathConstraintIndex,
			Times = new float[count],
			Values = new float[count * 2],
			CurveTypes = new byte[Math.Max(0, count - 1)],
			CurveOffsets = new int[Math.Max(0, count - 1)],
		};
		for (int i = 0; i < count; i++)
		{
			track.Times[i] = frames[i * 3];
			track.Values[i * 2] = frames[i * 3 + 1];
			track.Values[i * 2 + 1] = frames[i * 3 + 2];
			AddCurve(track.CurveTypes, track.CurveOffsets, timeline, i, count, catalog);
		}
		return track;
	}

	private static void AddCurve(byte[] types, int[] offsets, CurveTimeline timeline, int frame, int count, CurveCatalog catalog)
	{
		if (frame >= count - 1) return;
		types[frame] = (byte)timeline.GetCurveType(frame);
		offsets[frame] = -1;
		if (types[frame] == 2) offsets[frame] = catalog.Add(timeline, frame);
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

	private static SpineCompactGeometry BuildMeshGeometry(MeshAttachment mesh, SkeletonData data, GameObject root, Dictionary<string, Transform> bones)
	{
		var geometry = new SpineCompactGeometry
		{
			Vertices = new Vector3[mesh.UVs.Length / 2],
			UVs = new Vector2[mesh.UVs.Length / 2],
			Triangles = (int[])mesh.Triangles.Clone(),
		};
		for (int i = 0; i < geometry.UVs.Length; i++) geometry.UVs[i] = new Vector2(mesh.UVs[i * 2], mesh.UVs[i * 2 + 1]);
		if (mesh.Bones == null)
		{
			for (int i = 0; i < geometry.Vertices.Length; i++) geometry.Vertices[i] = new Vector3(mesh.Vertices[i * 2], mesh.Vertices[i * 2 + 1], 0f);
			return geometry;
		}
		geometry.BonePaths = new string[geometry.Vertices.Length][];
		geometry.BoneWeights = new float[geometry.Vertices.Length][];
		geometry.BoneOffsets = new Vector2[geometry.Vertices.Length][];
		int bone = 0;
		int value = 0;
		for (int i = 0; i < geometry.Vertices.Length; i++)
		{
			int count = mesh.Bones[bone++];
			var paths = new string[count];
			var weights = new float[count];
			var offsets = new Vector2[count];
			for (int j = 0; j < count; j++)
			{
				int boneIndex = mesh.Bones[bone++];
				paths[j] = AnimationUtility.CalculateTransformPath(bones[data.Bones.Items[boneIndex].Name], root.transform);
				offsets[j] = new Vector2(mesh.Vertices[value], mesh.Vertices[value + 1]);
				weights[j] = mesh.Vertices[value + 2];
				value += 3;
			}
			geometry.BonePaths[i] = paths;
			geometry.BoneWeights[i] = weights;
			geometry.BoneOffsets[i] = offsets;
		}
		return geometry;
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
