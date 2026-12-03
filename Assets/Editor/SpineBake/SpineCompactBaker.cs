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
/// CurveTimeline easing tables, the slot attachment keys, colour and
/// draw-order keys, the events and every skin. Each drawn attachment of every
/// skin gets a data-only SpineBakedRenderer under its slot bone, and the root
/// draws the current ones as one mesh from the raw region offsets and mesh
/// vertices, as SkeletonRenderer did. The baked prefab has no initial
/// animation or skin; the cutover copies the source's.
/// </summary>
public static class SpineCompactBaker
{
	private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

	public static SpineBakeResult BakeRig(SkeletonDataAsset dataAsset, SpineBakeOptions options)
	{
		SkeletonData data = Load(dataAsset);
		PrepareFolders(options.OutputFolder);
		var result = new SpineBakeResult();
		GameObject root = BuildRig(data, string.IsNullOrEmpty(options.PrefabName) ? dataAsset.name + "_Baked" : options.PrefabName, result, out SpineCompactClipData[] clips, options.BoneRootName);
		try
		{
			if (clips.Length == 0) throw new InvalidOperationException(dataAsset.name + " has no animations.");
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
			return result;
		}
		finally
		{
			Object.DestroyImmediate(root);
		}
	}

	/// <summary>
	/// The bake without assets: the bone hierarchy with every skin's
	/// renderers, and one clip per animation. The caller owns the GameObject.
	/// SpineBakeParity bakes its synthetic rigs with it.
	/// </summary>
	internal static GameObject BuildRig(SkeletonData data, string name, SpineBakeResult result, out SpineCompactClipData[] clips, string boneRootName = null)
	{
		var root = new GameObject(name);
		try
		{
			// The skeleton has no skin, as a new SkeletonRenderer's has: the
			// player sets its initial skin at run time.
			var skeleton = new Skeleton(data);
			skeleton.SetToSetupPose();
			skeleton.UpdateWorldTransform();
			Transform boneRoot = root.transform;
			if (!string.IsNullOrEmpty(boneRootName))
			{
				boneRoot = new GameObject(boneRootName).transform;
				boneRoot.SetParent(root.transform, false);
			}
			var bones = CreateHierarchy(root, boneRoot, skeleton, data, result);
			var geometry = new List<SpineCompactGeometry>();
			var meshes = new Dictionary<MeshAttachment, int>();
			result.RendererCount = CreateRenderers(root, data, result, bones, geometry, meshes, out SpineCompactSkin[] skins);
			SpineCompactConstraint[] constraints = BuildConstraints(data, root, bones);
			var slotAttachments = new string[data.Slots.Count];
			for (int i = 0; i < slotAttachments.Length; i++)
			{
				slotAttachments[i] = data.Slots.Items[i].AttachmentName;
			}
			var built = new List<SpineCompactClipData>();
			foreach (Animation animation in data.Animations)
			{
				SpineCompactClipData clip = BuildClip(data, animation, root, bones, constraints, meshes);
				clip.SlotAttachments = slotAttachments;
				clip.Skins = skins;
				clip.Geometry = geometry.ToArray();
				built.Add(clip);
			}
			Object.DestroyImmediate(root.GetComponent<SpineCompactSetupHolder>());
			clips = built.ToArray();
			return root;
		}
		catch
		{
			Object.DestroyImmediate(root);
			throw;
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

	private static Dictionary<string, Transform> CreateHierarchy(GameObject root, Transform boneRoot, Skeleton skeleton, SkeletonData data, SpineBakeResult result)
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
			Transform parent = boneRoot;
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
				Length = boneData.Length,
			});
		}
		// Keep the setup list on the root component for the clip builder.
		var holder = root.AddComponent<SpineCompactSetupHolder>();
		holder.Setup = clipSetup.ToArray();
		return bones;
	}

	/// <summary>
	/// One renderer per drawn attachment of every skin, under the slot's
	/// bone, and the skin tables that map each (slot, key) to its attachment.
	/// Two skins can hold attachments of the same name for a slot; the later
	/// one's object name gets its skin appended, so every renderer keeps a
	/// unique path.
	/// </summary>
	private static int CreateRenderers(GameObject root, SkeletonData data, SpineBakeResult result, Dictionary<string, Transform> bones, List<SpineCompactGeometry> geometry, Dictionary<MeshAttachment, int> meshes, out SpineCompactSkin[] skins)
	{
		var regions = new Dictionary<string, int>(StringComparer.Ordinal);
		var names = new HashSet<string>(StringComparer.Ordinal);
		var compactSkins = new List<SpineCompactSkin>();
		int count = 0;
		foreach (Skin skin in data.Skins)
		{
			var slots = new List<int>();
			var keys = new List<string>();
			var attachmentNames = new List<string>();
			var kinds = new List<byte>();
			var owned = new HashSet<string>(StringComparer.Ordinal);
			foreach (KeyValuePair<Skin.AttachmentKeyTuple, Attachment> pair in skin.Attachments)
			{
				int s = pair.Key.slotIndex;
				Attachment attachment = pair.Value;
				SlotData slotData = data.Slots.Items[s];
				slots.Add(s);
				keys.Add(pair.Key.name);
				attachmentNames.Add(attachment.Name);
				if (attachment is PathAttachment)
				{
					// The guide a PathConstraint follows; its vertices are baked
					// into the constraint, which checks it is this attachment.
					kinds.Add(1);
					continue;
				}
				kinds.Add(0);
				if (!(attachment is RegionAttachment) && !(attachment is MeshAttachment))
				{
					throw new InvalidOperationException("Unsupported attachment type " + attachment.GetType().Name + " in skin " + skin.Name + " slot " + slotData.Name);
				}
				if (!owned.Add(s + "\n" + attachment.Name))
				{
					throw new InvalidOperationException("Skin " + skin.Name + " slot " + slotData.Name + " has two attachments named " + attachment.Name + "; the baked renderers are keyed by name.");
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
				int meshIndex;
				if (attachment is RegionAttachment region)
				{
					string key = RegionKey(region);
					if (!regions.TryGetValue(key, out meshIndex))
					{
						meshIndex = geometry.Count;
						geometry.Add(BuildRegionGeometry(region));
						regions[key] = meshIndex;
					}
				}
				else if (!meshes.TryGetValue((MeshAttachment)attachment, out meshIndex))
				{
					meshIndex = geometry.Count;
					geometry.Add(BuildMeshGeometry((MeshAttachment)attachment, data, root, bones));
					meshes[(MeshAttachment)attachment] = meshIndex;
				}
				string objectName = "Baked_" + Sanitize(slotData.Name) + "_" + Sanitize(attachment.Name);
				string bonePath = AnimationUtility.CalculateTransformPath(bone, root.transform);
				if (!names.Add(bonePath + "/" + objectName))
				{
					objectName += "_" + Sanitize(skin.Name);
					if (!names.Add(bonePath + "/" + objectName))
					{
						throw new InvalidOperationException("Two baked renderers would be named " + bonePath + "/" + objectName);
					}
				}
				GameObject rendererObject = new GameObject(objectName);
				rendererObject.transform.SetParent(bone, false);
				SpineBakedRenderer baked = rendererObject.AddComponent<SpineBakedRenderer>();
				baked.Material = SpineBaker.GetMaterial(attachment);
				baked.MeshIndex = meshIndex;
				baked.SlotIndex = s;
				baked.SlotName = slotData.Name;
				baked.BonePath = bonePath;
				baked.AttachmentName = attachment.Name;
				baked.Skin = skin.Name;
				baked.SetupEnabled = skin == data.DefaultSkin && pair.Key.name == slotData.AttachmentName;
				baked.SlotColor = new Color(slotData.R, slotData.G, slotData.B, slotData.A);
				if (attachment is RegionAttachment drawnRegion)
				{
					baked.AttachmentColor = new Color(drawnRegion.R, drawnRegion.G, drawnRegion.B, drawnRegion.A);
					result.VertexCount += 4;
				}
				else
				{
					MeshAttachment mesh = (MeshAttachment)attachment;
					baked.AttachmentColor = new Color(mesh.R, mesh.G, mesh.B, mesh.A);
					result.VertexCount += mesh.UVs.Length / 2;
				}
				count++;
			}
			compactSkins.Add(new SpineCompactSkin
			{
				Name = skin.Name,
				Slots = slots.ToArray(),
				Keys = keys.ToArray(),
				Names = attachmentNames.ToArray(),
				Kinds = kinds.ToArray(),
			});
		}
		skins = compactSkins.ToArray();
		return count;
	}

	private static SpineCompactClipData BuildClip(SkeletonData data, Animation animation, GameObject root, Dictionary<string, Transform> bones, SpineCompactConstraint[] constraints, Dictionary<MeshAttachment, int> meshes)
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
			Followers = Array.Empty<SpineCompactFollowerTrack>(),
			Slots = Array.Empty<SpineCompactSlotTrack>(),
			Colors = Array.Empty<SpineCompactColorTrack>(),
			FollowerSetup = Array.Empty<SpineCompactTransformSetup>(),
			Events = Array.Empty<SpineCompactEvent>(),
		};
		var catalog = new CurveCatalog();
		var boneTracks = new List<SpineCompactBoneTrack>();
		var slotTracks = new List<SpineCompactSlotTrack>();
		var colorTracks = new List<SpineCompactColorTrack>();
		var deformTracks = new List<SpineCompactDeformTrack>();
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
				// One track for both axes, each with its own setup shear, as
				// ShearTimeline adds bone.data.shearX and shearY.
				AddBoneTrack(boneTracks, shear, BonePath(root, bones, boneData.Name), 3, 0f, boneData.ShearX, boneData.ShearY, catalog);
			}
			else if (timeline is TranslateTimeline translate)
			{
				BoneData boneData = data.Bones.Items[translate.BoneIndex];
				AddBoneTrack(boneTracks, translate, BonePath(root, bones, boneData.Name), 0, 0f, boneData.X, boneData.Y, catalog);
			}
			else if (timeline is AttachmentTimeline attachment)
			{
				slotTracks.Add(BuildAttachmentTrack(attachment));
			}
			else if (timeline is ColorTimeline color)
			{
				colorTracks.Add(BuildColorTrack(color, catalog));
			}
			else if (timeline is DeformTimeline deform && deform.Attachment is MeshAttachment mesh)
			{
				deformTracks.Add(BuildDeformTrack(deform, mesh, meshes, catalog));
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
		clip.Slots = slotTracks.ToArray();
		clip.Colors = colorTracks.ToArray();
		clip.Deforms = deformTracks.ToArray();
		clip.CurveCatalog = catalog.Data.ToArray();
		clip.Events = eventRecords.ToArray();
		return clip;
	}

	private static SpineCompactDeformTrack BuildDeformTrack(DeformTimeline timeline, MeshAttachment mesh, Dictionary<MeshAttachment, int> meshes, CurveCatalog catalog)
	{
		var indices = new List<int>();
		foreach (var pair in meshes)
		{
			// Linked meshes can inherit their parent's deform. Match attachment
			// identity in the source instead of treating names as interchangeable.
			if (pair.Key.ApplyDeform(mesh)) indices.Add(pair.Value);
		}
		if (indices.Count == 0) throw new InvalidOperationException("No baked mesh accepts deform for " + mesh.Name + ".");
		int count = timeline.FrameCount;
		var track = new SpineCompactDeformTrack
		{
			SlotIndex = timeline.SlotIndex,
			MeshIndices = indices.ToArray(),
			Times = timeline.Frames,
			Vertices = timeline.Vertices,
			CurveTypes = new byte[count - 1],
			CurveOffsets = new int[count - 1],
		};
		int vertexCount = mesh.Bones == null ? mesh.Vertices.Length : mesh.Vertices.Length / 3 * 2;
		for (int i = 0; i < count; i++)
		{
			if (track.Vertices[i].Length != vertexCount)
			{
				throw new InvalidOperationException(mesh.Name + " has an invalid deform vertex count.");
			}
			AddCurve(track.CurveTypes, track.CurveOffsets, timeline, i, count, catalog);
		}
		return track;
	}

	private static SpineCompactConstraint[] BuildConstraints(SkeletonData data, GameObject root, Dictionary<string, Transform> bones)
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
			PathAttachment path = TargetPath(data, source);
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

	/// <summary>
	/// The one path attachment the target slot can show: the constraint bakes
	/// its vertices, so no skin may hold another one for that slot.
	/// </summary>
	private static PathAttachment TargetPath(SkeletonData data, PathConstraintData source)
	{
		PathAttachment found = null;
		foreach (Skin skin in data.Skins)
		{
			foreach (KeyValuePair<Skin.AttachmentKeyTuple, Attachment> pair in skin.Attachments)
			{
				if (pair.Key.slotIndex != source.Target.Index || !(pair.Value is PathAttachment path)) continue;
				if (found != null && found != path) throw new InvalidOperationException("Path constraint " + source.Name + ": slot " + source.Target.Name + " has more than one path attachment.");
				found = path;
			}
		}
		if (found == null) throw new InvalidOperationException("Path constraint " + source.Name + " target " + source.Target.Name + " has no PathAttachment.");
		return found;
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
	/// The timeline's own keys: playback resolves them through its current
	/// skin and the default skin, as AttachmentTimeline.Apply does with
	/// Skeleton.GetAttachment.
	/// </summary>
	private static SpineCompactSlotTrack BuildAttachmentTrack(AttachmentTimeline timeline)
	{
		return new SpineCompactSlotTrack
		{
			SlotIndex = timeline.SlotIndex,
			Times = (float[])timeline.Frames.Clone(),
			AttachmentNames = (string[])timeline.AttachmentNames.Clone(),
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
			DataX = kind == 0 || kind == 3 ? dataScaleX : 0f,
			DataY = kind == 0 || kind == 3 ? dataScaleY : 0f,
			DataRotation = kind == 1 ? dataRotation : 0f,
			DataScaleX = kind == 2 ? dataScaleX : 1f,
			DataScaleY = kind == 2 ? dataScaleY : 1f,
			Times = times,
			X = x,
			Y = y,
			CurveTypes = types,
			CurveOffsets = offsets,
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
		};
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

	/// <summary>Regions share geometry only when their offsets and UVs are the same floats, bit for bit.</summary>
	private static string RegionKey(RegionAttachment region)
	{
		var builder = new StringBuilder();
		foreach (float value in region.Offset)
		{
			builder.Append(BitConverter.SingleToInt32Bits(value).ToString("x8", System.Globalization.CultureInfo.InvariantCulture)).Append(',');
		}
		foreach (float value in region.UVs)
		{
			builder.Append(BitConverter.SingleToInt32Bits(value).ToString("x8", System.Globalization.CultureInfo.InvariantCulture)).Append(',');
		}
		return builder.ToString();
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

	/// <summary>
	/// A region keeps RegionAttachment.offset as Spine computed it, so the
	/// player can run ComputeWorldVertices on the same floats; the UVs are in
	/// FillVerts' vertex order (corners 1, 4, 2, 3).
	/// </summary>
	private static SpineCompactGeometry BuildRegionGeometry(RegionAttachment region)
	{
		int[] order = { 0, 6, 2, 4 };
		var geometry = new SpineCompactGeometry
		{
			Offsets = (float[])region.Offset.Clone(),
			Vertices = Array.Empty<Vector3>(),
			UVs = new Vector2[4],
			Triangles = Array.Empty<int>(),
		};
		for (int i = 0; i < 4; i++)
		{
			geometry.UVs[i] = new Vector2(region.UVs[order[i]], region.UVs[order[i] + 1]);
		}
		return geometry;
	}

	private static TextAsset SaveClips(SpineBakeOptions options, SpineCompactClipData[] clips)
	{
		string clipFolder = Path.Combine(options.OutputFolder, "Clips").Replace('\\', '/');
		EnsureFolder(clipFolder);
		string path = Path.Combine(clipFolder, Sanitize(options.PrefabName ?? clips[0].Name) + "_Compact.bytes").Replace('\\', '/');
		File.WriteAllBytes(path, SpineCompactFormat.Pack(clips));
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
