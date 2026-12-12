using System;
using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.SpineBake
{
	// The pose of one baked rig: what Spine 3.4 keeps in a Skeleton. Bones are the
	// native Transform hierarchy under the player; slots keep the current
	// attachment, the float RGBA colour and the draw order. Apply is
	// Animation.Apply/Mix: it evaluates the baked timelines with the runtime's
	// interval search, curve table and float order, and writes only what a
	// timeline keys, so anything a clip does not touch keeps its last value
	// (SetAnimation never resets it).
	//
	// Bone values live here, as on Spine's Bone. UpdateWorldTransform runs
	// Skeleton.UpdateCache's list (bones and IK, path and transform constraints
	// interleaved exactly as Spine sorts them), and the values reach the
	// Transforms only in UpdateTransforms, which the player calls after
	// AnimationState.Apply has dispatched the events, as SkeletonUtility updated
	// its followers after Apply. An event listener therefore sees last frame's
	// Transforms, as before.
	//
	// Skins are Spine's: an attachment key resolves through the current skin and
	// then the default skin (Skeleton.GetAttachment), SetSkin is Skeleton.SetSkin,
	// and every expression that produces a world value (bones, constraints,
	// region and mesh vertices) is the runtime's own, term for term, so the baked
	// rig is bit-exact against Spine.
	//
	// UpdateMesh is SkeletonRenderer.LateUpdate: one mesh on the source
	// MeshRenderer, one quad or mesh per drawn slot in draw order, a new submesh
	// where the material changes, vertex colours from FillVerts. Sorting against
	// other objects, tie-breaks and consumers toggling that MeshRenderer therefore
	// work exactly as with the source skeleton.
	public sealed class SpineCompactSkeleton
	{
		// Spine 3.4 converts between degrees and radians with 180/pi rounded to
		// float. Mathf.Rad2Deg is one ULP higher, so the literal value stays.
		private const float RadiansToDegrees = 57.2957764f;
		private const float QuarterTurnDegrees = 90f;
		private const float HalfTurnDegrees = 180f;
		private const float FullTurnDegrees = 360f;

		// PathConstraint.ComputeWorldPositions packs three values per bone
		// position, six per Bezier curve (three x/y points), four per segment
		// (two points) and eight for the two-curve world scratch. prevCurve
		// marks the before-path and after-path cases with -2 and -3.
		private const int PositionValues = 3;
		private const int CurveValues = 6;
		private const int CurveSegmentValues = 4;
		private const int TwoCurveValues = 8;
		private const int BeforePath = 2;
		private const int AfterPath = 3;

		// A flat run of x/y points: the second point starts at float 2, the
		// third at 4, the fourth at 6, each y one float after its x.
		private const int SecondPointX = 2;
		private const int SecondPointY = 3;
		private const int ThirdPointX = 4;
		private const int ThirdPointY = 5;
		private const int FourthPointX = 6;
		private const int FourthPointY = 7;

		// The Bezier arc-length integration: with t steps of 1/4 the first,
		// second and third differences carry 3/4, 3/16 and 3/32, and the third
		// difference enters the first as 1/6. The constant-speed pass samples
		// in tenths, so its factors are 3/10, 3/100 and 6/1000.
		private const float BezierFirstDifference = 0.75f;
		private const float BezierSecondDifference = 0.1875f;
		private const float BezierThirdDifference = 0.09375f;
		private const float BezierThirdTerm = 0.166666672f;
		private const float CubicWeight = 3f;
		private const float CurveFirstDifference = 0.3f;
		private const float CurveSecondDifference = 0.03f;
		private const float CurveThirdDifference = 0.006f;
		private const float CurveStep = 0.1f;
		private const float MinimumCurvePercent = 0.0001f;
		private const int LastSegment = 9;

		// Timeline kinds and their key layouts: a transform key holds rotate,
		// translate, scale and shear, and the curve catalog stores 19 values
		// per key. The bone tracks are translate, rotate, scale and shear.
		private const int TransformConstraintTrack = 0;
		private const int PathPositionTrack = 1;
		private const int PathSpacingTrack = 2;
		private const int IkConstraintTrack = 4;
		private const int RotateBoneTrack = 1;
		private const int ScaleBoneTrack = 2;
		private const int ShearBoneTrack = 3;
		private const int TransformTrackValues = 4;
		private const int ShearValueIndex = 3;
		private const int CurveTableStride = 19;

		// A region's offset array holds four corners, x then y.
		private const int CornerCount = 4;

		// A bone shorter than this has no direction to scale.
		private const float MinimumBoneLength = 1E-05f;

		private sealed class BoneState
		{
			public Transform Transform;
			public BoneState Parent;
			public string ParentPath;
			public readonly List<BoneState> Children = new List<BoneState>();
			public bool Sorted;
			public float Length;
			public Vector3 Position;
			public float Rotation;
			public Vector3 Scale;
			public float ShearX;
			public float ShearY;
			public bool InheritRotation = true;
			public bool InheritScale = true;
			public float AppliedRotation;
			public float A;
			public float B;
			public float C;
			public float D;
			public float WorldX;
			public float WorldY;
			public float WorldSignX;
			public float WorldSignY;
			public bool PositionDirty;
			public bool RotationDirty;
			public bool ScaleDirty;
		}

		private sealed class FollowerState
		{
			public float X;
			public float Y;
			public float Rotation;
			public float ScaleX;
			public float ScaleY;
			public float ScaleZ;
		}

		private sealed class ConstraintState
		{
			// PathConstraint.ComputeWorldPositions samples a curve in nine segments.
			private const int SegmentCount = 10;

			public SpineCompactConstraint Data;
			public BoneState[] Bones;
			public BoneState Target;
			public int Level;
			public float RotateMix;
			public float TranslateMix;
			public float ScaleMix;
			public float ShearMix;
			public float Mix;
			public int BendDirection;
			public float Position;
			public float Spacing;
			public float[] Spaces = Array.Empty<float>();
			public float[] Positions = Array.Empty<float>();
			public float[] World = Array.Empty<float>();
			public float[] Curves = Array.Empty<float>();
			public float[] Lengths = Array.Empty<float>();
			public readonly float[] Segments = new float[SegmentCount];
		}

		/// <summary>One skin entry's attachment: a drawn attachment has a renderer, a path attachment has none.</summary>
		private sealed class AttachmentEntry
		{
			public string Name;
			public SpineBakedRenderer Renderer;
			public bool IsPath;
		}

		private readonly struct SkinKey : IEquatable<SkinKey>
		{
			private const int HashMultiplier = 397;

			public readonly int Slot;
			public readonly string Key;

			public SkinKey(int slot, string key)
			{
				Slot = slot;
				Key = key;
			}

			public bool Equals(SkinKey other) => Slot == other.Slot && string.Equals(Key, other.Key, StringComparison.Ordinal);

			public override bool Equals(object obj) => obj is SkinKey other && Equals(other);

			public override int GetHashCode() => Slot * HashMultiplier ^ StringComparer.Ordinal.GetHashCode(Key);
		}

		private sealed class SkinState
		{
			public string Name;
			public readonly Dictionary<SkinKey, AttachmentEntry> Attachments = new Dictionary<SkinKey, AttachmentEntry>();

			// A skin without that attachment: null, as Spine's Skin.GetAttachment.
			public AttachmentEntry Get(int slot, string key) => Attachments.TryGetValue(new SkinKey(slot, key), out AttachmentEntry entry) ? entry : null;
		}

		private const string DefaultSkinName = "default";

		private readonly Transform m_Root;

		private readonly SpineCompactClipData m_SetupClip;

		private readonly Dictionary<string, Transform> m_Transforms = new Dictionary<string, Transform>(StringComparer.Ordinal);
		private readonly Dictionary<string, SpineCompactBoneOverride> m_Overrides = new Dictionary<string, SpineCompactBoneOverride>(StringComparer.Ordinal);

		private readonly Dictionary<string, BoneState> m_Bones = new Dictionary<string, BoneState>(StringComparer.Ordinal);

		/// <summary>SkeletonData.bones order.</summary>
		private readonly List<BoneState> m_BoneOrder = new List<BoneState>();

		private readonly List<ConstraintState> m_IkConstraints = new List<ConstraintState>();
		private readonly List<ConstraintState> m_IkConstraintsSorted = new List<ConstraintState>();
		private readonly List<ConstraintState> m_TransformConstraints = new List<ConstraintState>();
		private readonly List<ConstraintState> m_PathConstraints = new List<ConstraintState>();

		/// <summary>Skeleton.updateCache: BoneState and ConstraintState items in update order.</summary>
		private readonly List<object> m_UpdateCache = new List<object>();

		private readonly Dictionary<string, FollowerState> m_FollowerStates = new Dictionary<string, FollowerState>(StringComparer.Ordinal);

		private readonly SpineBakedRenderer[] m_Renderers;

		private readonly List<SkinState> m_Skins = new List<SkinState>();

		private readonly SkinState m_DefaultSkin;

		private SkinState m_Skin;

		/// <summary>SlotData.attachmentName per slot.</summary>
		private readonly string[] m_SetupKeys;

		private readonly Color[] m_SetupColors;

		private readonly AttachmentEntry[] m_Attachments;

		private readonly SpineCompactExposedList<float>[] m_Deforms;

		private readonly Color[] m_Colors;

		private readonly int[] m_DrawOrder;

		private readonly Dictionary<SpineCompactClipData, float[]> m_EventTimes = new Dictionary<SpineCompactClipData, float[]>();

		private readonly Dictionary<SpineCompactGeometry, BoneState[][]> m_WeightedBones = new Dictionary<SpineCompactGeometry, BoneState[][]>();

		private readonly MeshFilter m_Filter;

		private readonly MeshRenderer m_MeshRenderer;

		private readonly List<SpineBakedRenderer> m_Drawn = new List<SpineBakedRenderer>();

		private readonly List<Vector3> m_Vertices = new List<Vector3>();

		private readonly List<Vector2> m_Uvs = new List<Vector2>();

		private readonly List<Color32> m_VertexColors = new List<Color32>();

		private readonly List<List<int>> m_Triangles = new List<List<int>>();

		private readonly List<Material> m_Materials = new List<Material>();

		private Material[] m_SharedMaterials;

		private Mesh m_Mesh;

		/// <param name="writeSetupPose">False for the Edit-mode preview, which must not move the Transforms.</param>
		public SpineCompactSkeleton(Transform root, SpineCompactClipData[] clips, bool writeSetupPose = true)
		{
			if (clips == null || clips.Length == 0)
			{
				throw new ArgumentException("A compact skeleton needs at least one clip.", nameof(clips));
			}
			m_Root = root;
			m_SetupClip = clips[0];
			m_Transforms[string.Empty] = root;
			if (root.TryGetComponent(out SpineCompactBoneOverride rootOverride)) m_Overrides[string.Empty] = rootOverride;
			foreach (Transform child in OwnDescendants(root))
			{
				string path = AnimationPath(root, child);
				m_Transforms[path] = child;
				SpineCompactBoneOverride over = child.GetComponent<SpineCompactBoneOverride>();
				if (over != null) m_Overrides[path] = over;
			}
			m_Filter = root.GetComponent<MeshFilter>();
			m_MeshRenderer = root.GetComponent<MeshRenderer>();
			m_SharedMaterials = m_MeshRenderer != null ? m_MeshRenderer.sharedMaterials : Array.Empty<Material>();
			m_Renderers = CollectOwnRenderers(root);
			int slotCount = 0;
			foreach (SpineCompactClipData clip in clips)
			{
				slotCount = Mathf.Max(slotCount, clip.SlotCount);
			}
			foreach (SpineBakedRenderer renderer in m_Renderers)
			{
				slotCount = Mathf.Max(slotCount, renderer.SlotIndex + 1);
			}
			m_SetupKeys = new string[slotCount];
			m_SetupColors = new Color[slotCount];
			for (int i = 0; i < slotCount; i++)
			{
				m_SetupColors[i] = Color.white;
			}
			foreach (SpineBakedRenderer renderer in m_Renderers)
			{
				m_SetupColors[renderer.SlotIndex] = renderer.SlotColor;
			}
			m_Attachments = new AttachmentEntry[slotCount];
			m_Deforms = new SpineCompactExposedList<float>[slotCount];
			m_Colors = new Color[slotCount];
			m_DrawOrder = new int[slotCount];
			m_Mesh = new Mesh { name = root.name + " (Baked Spine)", hideFlags = HideFlags.DontSave };
			m_Mesh.MarkDynamic();
			foreach (SpineCompactBoneSetup setup in m_SetupClip.Setup)
			{
				Transform transform = Find(setup.Path);
				if (transform == null) continue;
				var bone = new BoneState
				{
					Transform = transform,
					ParentPath = AnimationPath(root, transform.parent),
					InheritRotation = setup.InheritRotation,
					InheritScale = setup.InheritScale,
					ShearX = setup.ShearX,
					ShearY = setup.ShearY,
					Length = setup.Length,
				};
				m_Bones[setup.Path] = bone;
				m_BoneOrder.Add(bone);
			}
			foreach (BoneState bone in m_BoneOrder)
			{
				// The root bone has no parent.
				bone.Parent = m_Bones.TryGetValue(bone.ParentPath, out BoneState parent) ? parent : null;
				bone.Parent?.Children.Add(bone);
			}
			m_DefaultSkin = BuildSkins();
			BuildConstraints();
			UpdateCache();
			// new Skeleton(data): the slots take their setup attachments before
			// the first world transform, which a path constraint reads.
			SetSlotsToSetupPose();
			SetBonesToSetupPose(writeSetupPose);
		}

		public int SlotCount => m_Attachments.Length;

		/// <summary>The baked setup pose, in Spine bone order.</summary>
		public IReadOnlyList<SpineCompactBoneSetup> Setup => m_SetupClip.Setup;

		public IReadOnlyList<SpineBakedRenderer> Renderers => m_Renderers;

		/// <summary>The renderers drawn by the last UpdateMesh, in draw order; quad i is vertices 4i to 4i+3.</summary>
		public IReadOnlyList<SpineBakedRenderer> Drawn => m_Drawn;

		public Mesh Mesh => m_Mesh;

		/// <summary>The current skin's name, or null (Skeleton.Skin).</summary>
		public string SkinName => m_Skin?.Name;

		/// <summary>The slot's current attachment name, or null when the slot is empty.</summary>
		public string GetAttachment(int slotIndex) => m_Attachments[slotIndex]?.Name;

		public ReadOnlySpan<float> GetSlotDeform(int slotIndex)
		{
			SpineCompactExposedList<float> deform = m_Deforms[slotIndex];
			return deform == null ? ReadOnlySpan<float>.Empty : deform.Items.AsSpan(0, deform.Count);
		}

		public Color GetSlotColor(int slotIndex) => m_Colors[slotIndex];

		/// <summary>Slot indices from back to front.</summary>
		public IReadOnlyList<int> DrawOrder => m_DrawOrder;

		/// <summary>
		/// The skin tables, keyed by slot and skin key. A rig baked before skins
		/// (the loot wheel pilot) has none in its data: its renderers form the
		/// default skin under their own names, and SetupEnabled marks the setup.
		/// </summary>
		private SkinState BuildSkins()
		{
			var renderers = new Dictionary<string, SpineBakedRenderer>(StringComparer.Ordinal);
			foreach (SpineBakedRenderer renderer in m_Renderers)
			{
				string skin = string.IsNullOrEmpty(renderer.Skin) ? DefaultSkinName : renderer.Skin;
				renderers[skin + "\n" + renderer.SlotIndex + "\n" + (renderer.AttachmentName ?? string.Empty)] = renderer;
			}
			SpineCompactSkin[] skins = m_SetupClip.Skins;
			if (skins == null || skins.Length == 0)
			{
				var legacy = new SkinState { Name = DefaultSkinName };
				foreach (SpineBakedRenderer renderer in m_Renderers)
				{
					string name = renderer.AttachmentName ?? string.Empty;
					legacy.Attachments[new SkinKey(renderer.SlotIndex, name)] = new AttachmentEntry { Name = name, Renderer = renderer };
					if (renderer.SetupEnabled)
					{
						m_SetupKeys[renderer.SlotIndex] = name;
					}
				}
				foreach (SpineCompactConstraint constraint in m_SetupClip.Constraints)
				{
					if (constraint.Kind != 1) continue;
					int slot = constraint.TargetSlotIndex;
					string name = constraint.PathName;
					legacy.Attachments[new SkinKey(slot, name)] = new AttachmentEntry { Name = name, IsPath = true };
					m_SetupKeys[slot] = name;
				}
				m_Skins.Add(legacy);
				return legacy;
			}
			SkinState defaultSkin = null;
			foreach (SpineCompactSkin source in skins)
			{
				var skin = new SkinState { Name = source.Name };
				for (int i = 0; i < source.Slots.Length; i++)
				{
					var entry = new AttachmentEntry { Name = source.Names[i], IsPath = source.Kinds[i] == 1 };
					if (!entry.IsPath && !renderers.TryGetValue(source.Name + "\n" + source.Slots[i] + "\n" + source.Names[i], out entry.Renderer))
					{
						throw new InvalidOperationException("Baked Spine skeleton " + m_Root.name + " has no renderer for skin " + source.Name + " slot " + source.Slots[i] + " attachment " + source.Names[i] + "; rebake it.");
					}
					skin.Attachments[new SkinKey(source.Slots[i], source.Keys[i])] = entry;
				}
				m_Skins.Add(skin);
				if (source.Name == DefaultSkinName) defaultSkin = skin;
			}
			string[] keys = m_SetupClip.SlotAttachments ?? Array.Empty<string>();
			for (int i = 0; i < keys.Length && i < m_SetupKeys.Length; i++)
			{
				m_SetupKeys[i] = keys[i];
			}
			return defaultSkin;
		}

		/// <summary>Skeleton.SetSkin(string): throws when the skin does not exist, as Spine does.</summary>
		public void SetSkin(string skinName)
		{
			SkinState skin = m_Skins.Find(candidate => candidate.Name == skinName);
			if (skin == null)
			{
				throw new ArgumentException("Skin not found: " + skinName, nameof(skinName));
			}
			SetSkin(skin);
		}

		/// <summary>Skeleton.SetSkin(Skin) with Skin.AttachAll.</summary>
		private void SetSkin(SkinState newSkin)
		{
			if (newSkin != null)
			{
				if (m_Skin != null)
				{
					foreach (KeyValuePair<SkinKey, AttachmentEntry> pair in m_Skin.Attachments)
					{
						int slot = pair.Key.Slot;
						if (m_Attachments[slot] == pair.Value)
						{
							AttachmentEntry attachment = newSkin.Get(slot, pair.Key.Key);
							if (attachment != null) SetAttachment(slot, attachment);
						}
					}
				}
				else
				{
					for (int i = 0; i < m_Attachments.Length; i++)
					{
						string attachmentName = m_SetupKeys[i];
						if (attachmentName != null)
						{
							AttachmentEntry attachment = newSkin.Get(i, attachmentName);
							if (attachment != null) SetAttachment(i, attachment);
						}
					}
				}
			}
			m_Skin = newSkin;
		}

		private void SetAttachment(int slot, AttachmentEntry attachment)
		{
			if (m_Attachments[slot] == attachment) return;
			m_Attachments[slot] = attachment;
			if (m_Deforms[slot] != null) m_Deforms[slot].Count = 0;
		}

		/// <summary>Skeleton.GetAttachment(int, string): the current skin first, then the default skin.</summary>
		private AttachmentEntry GetAttachment(int slotIndex, string attachmentName)
		{
			if (attachmentName == null)
			{
				throw new ArgumentNullException(nameof(attachmentName));
			}
			if (m_Skin != null)
			{
				AttachmentEntry attachment = m_Skin.Get(slotIndex, attachmentName);
				if (attachment != null)
				{
					return attachment;
				}
			}
			return m_DefaultSkin?.Get(slotIndex, attachmentName);
		}

		private void BuildConstraints()
		{
			SpineCompactConstraint[] data = m_SetupClip.Constraints;
			if (data == null || data.Length == 0) return;
			foreach (SpineCompactConstraint source in data)
			{
				var state = new ConstraintState
				{
					Data = source,
					Bones = new BoneState[source.BonePaths.Length],
					RotateMix = source.RotateMix,
					TranslateMix = source.TranslateMix,
					ScaleMix = source.ScaleMix,
					ShearMix = source.ShearMix,
					Mix = source.Mix,
					BendDirection = source.BendDirection,
					Position = source.Position,
					Spacing = source.Spacing,
				};
				for (int i = 0; i < source.BonePaths.Length; i++)
				{
					if (!m_Bones.TryGetValue(source.BonePaths[i], out state.Bones[i]))
					{
						throw new InvalidOperationException("Constraint " + source.Name + " has no bone " + source.BonePaths[i]);
					}
				}
				if (!m_Bones.TryGetValue(source.TargetPath, out state.Target))
				{
					throw new InvalidOperationException("Constraint " + source.Name + " has no target " + source.TargetPath);
				}
				// Timelines index the constraint lists of their own kind, as
				// IkConstraintTimeline, TransformConstraintTimeline and the path
				// timelines index skeleton.ikConstraints, transformConstraints and
				// pathConstraints.
				if (source.Kind == 2)
				{
					if (state.Bones.Length != 1)
					{
						throw new InvalidOperationException("IK constraint " + source.Name + " has " + state.Bones.Length + " bones; only one-bone IK is baked.");
					}
					m_IkConstraints.Add(state);
				}
				else if (source.Kind == 0)
				{
					m_TransformConstraints.Add(state);
				}
				else
				{
					m_PathConstraints.Add(state);
				}
			}
		}

		/// <summary>
		/// Skeleton.UpdateCache. IK constraints are sorted by the depth of their
		/// first bone's parent (an insertion sort that puts a later constraint
		/// before an earlier one of the same depth), then come the path and the
		/// transform constraints; each constraint's bones and target are sorted in
		/// before it and its bones' children are reset, so they update again after
		/// it. A path constraint sorts its target slot's bone first: every baked
		/// path attachment is unweighted (SortPathConstraintAttachment).
		/// </summary>
		private void UpdateCache()
		{
			m_UpdateCache.Clear();
			for (int i = 0; i < m_BoneOrder.Count; i++)
			{
				m_BoneOrder[i].Sorted = false;
			}
			List<ConstraintState> ikConstraints = m_IkConstraintsSorted;
			ikConstraints.Clear();
			ikConstraints.AddRange(m_IkConstraints);
			int ikCount = ikConstraints.Count;
			for (int i = 0; i < ikCount; i++)
			{
				ConstraintState ik = ikConstraints[i];
				BoneState parent = ik.Bones[0].Parent;
				int level = 0;
				while (parent != null)
				{
					parent = parent.Parent;
					level++;
				}
				ik.Level = level;
			}
			for (int i = 1; i < ikCount; i++)
			{
				ConstraintState ik = ikConstraints[i];
				int level = ik.Level;
				int ii;
				for (ii = i - 1; ii >= 0; ii--)
				{
					ConstraintState other = ikConstraints[ii];
					if (other.Level < level) break;
					ikConstraints[ii + 1] = other;
				}
				ikConstraints[ii + 1] = ik;
			}
			for (int i = 0; i < ikCount; i++)
			{
				ConstraintState constraint = ikConstraints[i];
				SortBone(constraint.Target);
				BoneState bone = constraint.Bones[0];
				SortBone(bone);
				m_UpdateCache.Add(constraint);
				SortReset(bone.Children);
				constraint.Bones[constraint.Bones.Length - 1].Sorted = true;
			}
			for (int i = 0; i < m_PathConstraints.Count; i++)
			{
				ConstraintState constraint = m_PathConstraints[i];
				SortBone(constraint.Target);
				BoneState[] constrained = constraint.Bones;
				for (int ii = 0; ii < constrained.Length; ii++) SortBone(constrained[ii]);
				m_UpdateCache.Add(constraint);
				for (int ii = 0; ii < constrained.Length; ii++) SortReset(constrained[ii].Children);
				for (int ii = 0; ii < constrained.Length; ii++) constrained[ii].Sorted = true;
			}
			for (int i = 0; i < m_TransformConstraints.Count; i++)
			{
				ConstraintState constraint = m_TransformConstraints[i];
				SortBone(constraint.Target);
				BoneState[] constrained = constraint.Bones;
				for (int ii = 0; ii < constrained.Length; ii++) SortBone(constrained[ii]);
				m_UpdateCache.Add(constraint);
				for (int ii = 0; ii < constrained.Length; ii++) SortReset(constrained[ii].Children);
				for (int ii = 0; ii < constrained.Length; ii++) constrained[ii].Sorted = true;
			}
			for (int i = 0; i < m_BoneOrder.Count; i++)
			{
				SortBone(m_BoneOrder[i]);
			}
		}

		private void SortBone(BoneState bone)
		{
			if (bone.Sorted) return;
			BoneState parent = bone.Parent;
			if (parent != null) SortBone(parent);
			bone.Sorted = true;
			m_UpdateCache.Add(bone);
		}

		private static void SortReset(List<BoneState> bones)
		{
			for (int i = 0; i < bones.Count; i++)
			{
				BoneState bone = bones[i];
				if (bone.Sorted) SortReset(bone.Children);
				bone.Sorted = false;
			}
		}

		public void SetToSetupPose()
		{
			SetBonesToSetupPose();
			SetSlotsToSetupPose();
		}

		public void SetBonesToSetupPose(bool writeTransforms = true)
		{
			foreach (SpineCompactBoneSetup setup in m_SetupClip.Setup)
			{
				if (!m_Bones.TryGetValue(setup.Path, out BoneState bone))
				{
					Debug.LogError("SpineCompactSkeleton: no bone for the setup path '" + setup.Path + "'; rebake it.");
					continue;
				}
				bone.Position = setup.Position;
				bone.Rotation = setup.Rotation;
				bone.Scale = setup.Scale;
				bone.ShearX = setup.ShearX;
				bone.ShearY = setup.ShearY;
				if (writeTransforms)
				{
					bone.Transform.localPosition = setup.Position;
					bone.Transform.localRotation = Quaternion.Euler(0f, 0f, setup.Rotation);
					bone.Transform.localScale = setup.Scale;
				}
				bone.PositionDirty = bone.RotationDirty = bone.ScaleDirty = false;
			}
			foreach (ConstraintState constraint in m_IkConstraints)
			{
				constraint.BendDirection = constraint.Data.BendDirection;
				constraint.Mix = constraint.Data.Mix;
			}
			foreach (ConstraintState constraint in m_TransformConstraints)
			{
				constraint.RotateMix = constraint.Data.RotateMix;
				constraint.TranslateMix = constraint.Data.TranslateMix;
				constraint.ScaleMix = constraint.Data.ScaleMix;
				constraint.ShearMix = constraint.Data.ShearMix;
			}
			foreach (ConstraintState constraint in m_PathConstraints)
			{
				constraint.Position = constraint.Data.Position;
				constraint.Spacing = constraint.Data.Spacing;
				constraint.RotateMix = constraint.Data.RotateMix;
				constraint.TranslateMix = constraint.Data.TranslateMix;
			}
			UpdateWorldTransform();
			m_FollowerStates.Clear();
			foreach (SpineCompactTransformSetup setup in m_SetupClip.FollowerSetup)
			{
				Transform transform = Find(setup.Path);
				if (transform == null)
				{
					continue;
				}
				transform.localPosition = setup.Position;
				transform.localRotation = setup.Rotation;
				transform.localScale = setup.Scale;
				m_FollowerStates[setup.Path] = new FollowerState
				{
					X = setup.Position.x,
					Y = setup.Position.y,
					Rotation = setup.Rotation.eulerAngles.z,
					ScaleX = setup.Scale.x,
					ScaleY = setup.Scale.y,
					ScaleZ = setup.Scale.z,
				};
			}
		}

		/// <summary>Skeleton.SetSlotsToSetupPose: setup draw order, then Slot.SetToSetupPose through the current skin.</summary>
		public void SetSlotsToSetupPose()
		{
			for (int i = 0; i < m_Attachments.Length; i++)
			{
				m_DrawOrder[i] = i;
			}
			for (int i = 0; i < m_Attachments.Length; i++)
			{
				m_Colors[i] = m_SetupColors[i];
				string attachmentName = m_SetupKeys[i];
				// A named setup attachment resets deform even if it is already on
				// the slot. Slot.SetToSetupPose clears the old attachment first.
				if (attachmentName != null) m_Attachments[i] = null;
				SetAttachment(i, attachmentName == null ? null : GetAttachment(i, attachmentName));
			}
		}

		/// <summary>
		/// Animation.Apply (alpha 1) and Animation.Mix. Events between lastTime
		/// (exclusive) and time (inclusive) are added to events when it is not null.
		/// </summary>
		public void Apply(SpineCompactClipData clip, float lastTime, float time, bool loop, SpineCompactExposedList<SpineCompactEvent> events, float alpha)
		{
			if (clip == null) throw new System.InvalidOperationException("SpineCompactSkeleton.Apply: null clip");
			if (clip.Bones == null) throw new System.InvalidOperationException("SpineCompactSkeleton.Apply: clip " + clip.Name + " has null Bones");
			if (loop && clip.Duration != 0f)
			{
				time %= clip.Duration;
				if (lastTime > 0f)
				{
					lastTime %= clip.Duration;
				}
			}
			for (int i = 0; i < clip.Bones.Length; i++)
			{
				if (clip.Bones[i] == null) throw new System.InvalidOperationException("SpineCompactSkeleton.Apply: clip " + clip.Name + " bone track " + i + " is null");
				ApplyBone(clip, clip.Bones[i], time, alpha);
			}
			ApplyConstraintTracks(clip, time, alpha);
			for (int i = 0; i < clip.Followers.Length; i++)
			{
				ApplyFollower(clip, clip.Followers[i], time, alpha);
			}
			for (int i = 0; i < clip.Slots.Length; i++)
			{
				ApplyAttachment(clip.Slots[i], time);
			}
			for (int i = 0; i < clip.Colors.Length; i++)
			{
				ApplyColor(clip, clip.Colors[i], time, alpha);
			}
			foreach (SpineCompactDeformTrack track in clip.Deforms)
			{
				ApplyDeform(clip, track, time, alpha);
			}
			if (clip.DrawOrder != null)
			{
				ApplyDrawOrder(clip.DrawOrder, time);
			}
			if (events != null && clip.Events.Length > 0)
			{
				ApplyEvents(clip, EventTimes(clip), lastTime, time, events);
			}
		}

		/// <summary>Writes this frame's bone and follower values to their Transforms.</summary>
		public void UpdateTransforms()
		{
			UpdateBoneTransforms();
			foreach (KeyValuePair<string, FollowerState> pair in m_FollowerStates)
			{
				Transform transform = Find(pair.Key);
				if (transform == null)
				{
					continue;
				}
				FollowerState state = pair.Value;
				transform.localPosition = new Vector3(state.X, state.Y, 0f);
				transform.localRotation = Quaternion.Euler(0f, 0f, state.Rotation);
				transform.localScale = new Vector3(state.ScaleX, state.ScaleY, state.ScaleZ);
			}
		}

		private void ApplyOverrides()
		{
			foreach (var pair in m_Overrides)
			{
				if (!m_Bones.TryGetValue(pair.Key, out BoneState bone))
				{
					Debug.LogError("SpineCompactSkeleton: no bone for the override path '" + pair.Key + "'; rebake it.");
					continue;
				}
				if (bone.Transform == null) continue;
				SpineCompactBoneOverride over = pair.Value;
				// The original Override follower reads its own Transform (the game
				// moves that driver); the bone Transform is only the fallback.
				Transform source = over.Source != null ? over.Source : over.transform;
				if (over.Position)
				{
					Vector3 target = over.ParentReference != null ? over.ParentReference.InverseTransformPoint(source.position) : source.localPosition;
					bone.Position.x = Mathf.Lerp(bone.Position.x, target.x, over.Alpha);
					bone.Position.y = Mathf.Lerp(bone.Position.y, target.y, over.Alpha);
					bone.PositionDirty = true;
				}
				if (over.Rotation)
				{
					float target = over.ParentReference != null
						? Quaternion.LookRotation(over.FlipX ? Vector3.back : Vector3.forward, over.ParentReference.InverseTransformDirection(source.up)).eulerAngles.z
						: source.localRotation.eulerAngles.z;
					bone.Rotation = Mathf.LerpAngle(bone.Rotation, target, over.Alpha);
					bone.AppliedRotation = bone.Rotation;
					bone.RotationDirty = true;
				}
				if (over.Scale)
				{
					bone.Scale.x = Mathf.Lerp(bone.Scale.x, source.localScale.x, over.Alpha);
					bone.Scale.y = Mathf.Lerp(bone.Scale.y, source.localScale.y, over.Alpha);
					bone.ScaleDirty = true;
				}
			}
		}

		private void UpdateBoneTransforms()
		{
			ApplyOverrides();
			UpdateWorldTransform();
			foreach (BoneState bone in m_BoneOrder)
			{
				// SkeletonUtilityBone Follow mode: position is the bone's local
				// x/y, rotation the applied rotation (what IK left), a
				// non-inheriting rotation is written in world space, and the z
				// scale carries WorldSignX (the collider under a negative-scale
				// follower depends on it).
				bool dirty = bone.PositionDirty || bone.RotationDirty || bone.ScaleDirty;
				if (dirty) bone.Transform.localPosition = bone.Position;
				if (!bone.InheritRotation)
				{
					// The parent can rotate even when the animation did not touch this bone.
					Vector3 eulerAngles = m_Root.rotation.eulerAngles;
					bone.Transform.rotation = Quaternion.Euler(eulerAngles.x, eulerAngles.y, eulerAngles.z + SpineCompactMath.Atan2(bone.C, bone.A) * RadiansToDegrees * 1f);
				}
				else if (dirty)
				{
					bone.Transform.localRotation = Quaternion.Euler(0f, 0f, bone.AppliedRotation);
				}
				Vector3 scale = dirty ? bone.Scale : bone.Transform.localScale;
				bone.Transform.localScale = new Vector3(scale.x, scale.y, bone.WorldSignX);
				bone.PositionDirty = bone.RotationDirty = bone.ScaleDirty = false;
			}
		}

		/// <summary>Skeleton.UpdateWorldTransform: every bone and constraint in update-cache order.</summary>
		private void UpdateWorldTransform()
		{
			List<object> items = m_UpdateCache;
			for (int i = 0; i < items.Count; i++)
			{
				object item = items[i];
				if (item is BoneState bone)
				{
					UpdateBoneMatrix(bone, bone.Position.x, bone.Position.y, bone.Rotation, bone.Scale.x, bone.Scale.y, bone.ShearX, bone.ShearY);
					continue;
				}
				var constraint = (ConstraintState)item;
				if (constraint.Data.Kind == 2) ApplyIkConstraint(constraint);
				else if (constraint.Data.Kind == 0) ApplyTransformConstraint(constraint);
				else ApplyPathConstraint(constraint);
			}
		}

		/// <summary>Bone.UpdateWorldTransform(x, y, rotation, scaleX, scaleY, shearX, shearY); the skeleton is never flipped.</summary>
		private static void UpdateBoneMatrix(BoneState bone, float x, float y, float rotation, float scaleX, float scaleY, float shearX, float shearY)
		{
			bone.AppliedRotation = rotation;
			float degrees = rotation + QuarterTurnDegrees + shearY;
			float matrixA = SpineCompactMath.CosDeg(rotation + shearX) * scaleX;
			float matrixB = SpineCompactMath.CosDeg(degrees) * scaleY;
			float matrixC = SpineCompactMath.SinDeg(rotation + shearX) * scaleX;
			float matrixD = SpineCompactMath.SinDeg(degrees) * scaleY;
			BoneState parent = bone.Parent;
			if (parent == null)
			{
				bone.A = matrixA;
				bone.B = matrixB;
				bone.C = matrixC;
				bone.D = matrixD;
				bone.WorldX = x;
				bone.WorldY = y;
				bone.WorldSignX = (float)Math.Sign(scaleX);
				bone.WorldSignY = (float)Math.Sign(scaleY);
				return;
			}
			float parentA = parent.A;
			float parentB = parent.B;
			float parentC = parent.C;
			float parentD = parent.D;
			bone.WorldX = parentA * x + parentB * y + parent.WorldX;
			bone.WorldY = parentC * x + parentD * y + parent.WorldY;
			bone.WorldSignX = parent.WorldSignX * (float)Math.Sign(scaleX);
			bone.WorldSignY = parent.WorldSignY * (float)Math.Sign(scaleY);
			if (bone.InheritRotation && bone.InheritScale)
			{
				bone.A = parentA * matrixA + parentB * matrixC;
				bone.B = parentA * matrixB + parentB * matrixD;
				bone.C = parentC * matrixA + parentD * matrixC;
				bone.D = parentC * matrixB + parentD * matrixD;
			}
			else if (bone.InheritRotation)
			{
				parentA = 1f;
				parentB = 0f;
				parentC = 0f;
				parentD = 1f;
				BoneState ancestor = parent;
				do
				{
					float cos = SpineCompactMath.CosDeg(ancestor.AppliedRotation);
					float sin = SpineCompactMath.SinDeg(ancestor.AppliedRotation);
					float rotationTemp = parentA * cos + parentB * sin;
					parentB = parentB * cos - parentA * sin;
					parentA = rotationTemp;
					rotationTemp = parentC * cos + parentD * sin;
					parentD = parentD * cos - parentC * sin;
					parentC = rotationTemp;
					if (!ancestor.InheritRotation) break;
					ancestor = ancestor.Parent;
				}
				while (ancestor != null);
				bone.A = parentA * matrixA + parentB * matrixC;
				bone.B = parentA * matrixB + parentB * matrixD;
				bone.C = parentC * matrixA + parentD * matrixC;
				bone.D = parentC * matrixB + parentD * matrixD;
			}
			else if (bone.InheritScale)
			{
				parentA = 1f;
				parentB = 0f;
				parentC = 0f;
				parentD = 1f;
				BoneState ancestor = parent;
				do
				{
					float cos = SpineCompactMath.CosDeg(ancestor.AppliedRotation);
					float sin = SpineCompactMath.SinDeg(ancestor.AppliedRotation);
					float ancestorScaleX = ancestor.Scale.x;
					float ancestorScaleY = ancestor.Scale.y;
					float cosScaleX = cos * ancestorScaleX;
					float sinScaleY = sin * ancestorScaleY;
					float sinScaleX = sin * ancestorScaleX;
					float cosScaleY = cos * ancestorScaleY;
					float temp = parentA * cosScaleX + parentB * sinScaleX;
					parentB = parentB * cosScaleY - parentA * sinScaleY;
					parentA = temp;
					temp = parentC * cosScaleX + parentD * sinScaleX;
					parentD = parentD * cosScaleY - parentC * sinScaleY;
					parentC = temp;
					if (ancestorScaleX >= 0f) sin = -sin;
					temp = parentA * cos + parentB * sin;
					parentB = parentB * cos - parentA * sin;
					parentA = temp;
					temp = parentC * cos + parentD * sin;
					parentD = parentD * cos - parentC * sin;
					parentC = temp;
					if (!ancestor.InheritScale) break;
					ancestor = ancestor.Parent;
				}
				while (ancestor != null);
				bone.A = parentA * matrixA + parentB * matrixC;
				bone.B = parentA * matrixB + parentB * matrixD;
				bone.C = parentC * matrixA + parentD * matrixC;
				bone.D = parentC * matrixB + parentD * matrixD;
			}
			else
			{
				bone.A = matrixA;
				bone.B = matrixB;
				bone.C = matrixC;
				bone.D = matrixD;
			}
		}

		/// <summary>IkConstraint.Apply(bone, targetX, targetY, alpha), the one-bone form; it runs at any mix, as Spine's does.</summary>
		private static void ApplyIkConstraint(ConstraintState constraint)
		{
			BoneState target = constraint.Target;
			BoneState bone = constraint.Bones[0];
			float targetX = target.WorldX;
			float targetY = target.WorldY;
			float alpha = constraint.Mix;
			BoneState parent = bone.Parent;
			float inverseDeterminant = 1f / (parent.A * parent.D - parent.B * parent.C);
			float deltaTargetX = targetX - parent.WorldX;
			float deltaTargetY = targetY - parent.WorldY;
			float localX = (deltaTargetX * parent.D - deltaTargetY * parent.B) * inverseDeterminant - bone.Position.x;
			float localY = (deltaTargetY * parent.A - deltaTargetX * parent.C) * inverseDeterminant - bone.Position.y;
			float rotationDelta = SpineCompactMath.Atan2(localY, localX) * RadiansToDegrees - bone.ShearX - bone.Rotation;
			if (bone.Scale.x < 0f)
			{
				rotationDelta += HalfTurnDegrees;
			}
			if (rotationDelta > HalfTurnDegrees)
			{
				rotationDelta -= FullTurnDegrees;
			}
			else if (rotationDelta < -HalfTurnDegrees)
			{
				rotationDelta += FullTurnDegrees;
			}
			UpdateBoneMatrix(bone, bone.Position.x, bone.Position.y, bone.Rotation + rotationDelta * alpha, bone.Scale.x, bone.Scale.y, bone.ShearX, bone.ShearY);
			// The follower writes the applied rotation, which IK changed.
			bone.RotationDirty = true;
		}

		/// <summary>TransformConstraint.Update, exactly as Spine 3.4 applies it.</summary>
		private static void ApplyTransformConstraint(ConstraintState constraint)
		{
			float rotateMix = constraint.RotateMix;
			float translateMix = constraint.TranslateMix;
			float scaleMix = constraint.ScaleMix;
			float shearMix = constraint.ShearMix;
			BoneState target = constraint.Target;
			float a = target.A;
			float b = target.B;
			float c = target.C;
			float d = target.D;
			SpineCompactConstraint data = constraint.Data;
			for (int i = 0; i < constraint.Bones.Length; i++)
			{
				BoneState bone = constraint.Bones[i];
				if (rotateMix > 0f)
				{
					float a2 = bone.A;
					float b2 = bone.B;
					float c2 = bone.C;
					float d2 = bone.D;
					float rotation = (float)Math.Atan2(c, a) - (float)Math.Atan2(c2, a2) + data.OffsetRotation * Mathf.Deg2Rad;
					if (rotation > Mathf.PI) rotation -= 2f * Mathf.PI;
					else if (rotation < -Mathf.PI) rotation += 2f * Mathf.PI;
					rotation *= rotateMix;
					float cos = SpineCompactMath.Cos(rotation);
					float sin = SpineCompactMath.Sin(rotation);
					bone.A = cos * a2 - sin * c2;
					bone.B = cos * b2 - sin * d2;
					bone.C = sin * a2 + cos * c2;
					bone.D = sin * b2 + cos * d2;
				}
				if (translateMix > 0f)
				{
					// Bone.LocalToWorld on the target.
					float worldX = data.OffsetX * target.A + data.OffsetY * target.B + target.WorldX;
					float worldY = data.OffsetX * target.C + data.OffsetY * target.D + target.WorldY;
					bone.WorldX += (worldX - bone.WorldX) * translateMix;
					bone.WorldY += (worldY - bone.WorldY) * translateMix;
				}
				if (scaleMix > 0f)
				{
					float length = (float)Math.Sqrt(bone.A * bone.A + bone.C * bone.C);
					float targetLength = (float)Math.Sqrt(a * a + c * c);
					float scale = length <= MinimumBoneLength ? 0f : (length + (targetLength - length + data.OffsetScaleX) * scaleMix) / length;
					bone.A *= scale;
					bone.C *= scale;
					length = (float)Math.Sqrt(bone.B * bone.B + bone.D * bone.D);
					targetLength = (float)Math.Sqrt(b * b + d * d);
					scale = length <= MinimumBoneLength ? 0f : (length + (targetLength - length + data.OffsetScaleY) * scaleMix) / length;
					bone.B *= scale;
					bone.D *= scale;
				}
				if (shearMix > 0f)
				{
					float b2 = bone.B;
					float d2 = bone.D;
					float angle = SpineCompactMath.Atan2(d2, b2);
					float delta = SpineCompactMath.Atan2(d, b) - SpineCompactMath.Atan2(c, a) - (angle - SpineCompactMath.Atan2(bone.C, bone.A));
					if (delta > Mathf.PI) delta -= 2f * Mathf.PI;
					else if (delta < -Mathf.PI) delta += 2f * Mathf.PI;
					delta = angle + (delta + data.OffsetShearY * Mathf.Deg2Rad) * shearMix;
					float length = (float)Math.Sqrt(b2 * b2 + d2 * d2);
					bone.B = SpineCompactMath.Cos(delta) * length;
					bone.D = SpineCompactMath.Sin(delta) * length;
				}
			}
		}

		/// <summary>
		/// PathConstraint.Update, exactly as Spine 3.4 applies it. The Length
		/// spacing, ChainScale and the chain-end correction read BoneData.length.
		/// It does nothing while the target slot shows no path attachment.
		/// </summary>
		private void ApplyPathConstraint(ConstraintState constraint)
		{
			AttachmentEntry attachment = m_Attachments[constraint.Data.TargetSlotIndex];
			if (attachment == null || !attachment.IsPath)
			{
				return;
			}
			float rotateMix = constraint.RotateMix;
			float translateMix = constraint.TranslateMix;
			bool translate = translateMix > 0f;
			bool rotate = rotateMix > 0f;
			if (!translate && !rotate)
			{
				return;
			}
			SpineCompactConstraint data = constraint.Data;
			int spacingMode = data.SpacingMode;
			bool lengthSpacing = spacingMode == 0;
			int rotateMode = data.RotateMode;
			bool tangents = rotateMode == 0;
			bool scale = rotateMode == 2;
			int boneCount = constraint.Bones.Length;
			int spacesCount = !tangents ? boneCount + 1 : boneCount;
			BoneState[] bones = constraint.Bones;
			float[] spaces = Resize(ref constraint.Spaces, spacesCount);
			float[] lengths = null;
			float spacing = constraint.Spacing;
			if (scale || lengthSpacing)
			{
				if (scale)
				{
					lengths = Resize(ref constraint.Lengths, boneCount);
				}
				int i = 0;
				int n = spacesCount - 1;
				while (i < n)
				{
					BoneState bone = bones[i];
					float length = bone.Length;
					float x = length * bone.A;
					float y = length * bone.C;
					length = (float)Math.Sqrt(x * x + y * y);
					if (scale)
					{
						lengths[i] = length;
					}
					spaces[++i] = !lengthSpacing ? spacing : Math.Max(0f, length + spacing);
				}
			}
			else
			{
				for (int i = 1; i < spacesCount; i++)
				{
					spaces[i] = spacing;
				}
			}
			float[] positions = ComputeWorldPositions(constraint, spacesCount, tangents, data.PositionMode == 1, spacingMode == 2);
			float skeletonX = 0f;
			float skeletonY = 0f;
			float boneX = positions[0];
			float boneY = positions[1];
			float offsetRotation = data.OffsetRotation;
			bool tip = rotateMode == 1 && offsetRotation == 0f;
			int k = 0;
			int p = PositionValues;
			while (k < boneCount)
			{
				BoneState bone = bones[k];
				bone.WorldX += (boneX - skeletonX - bone.WorldX) * translateMix;
				bone.WorldY += (boneY - skeletonY - bone.WorldY) * translateMix;
				float x = positions[p];
				float y = positions[p + 1];
				float dx = x - boneX;
				float dy = y - boneY;
				if (scale)
				{
					float length = lengths[k];
					if (length != 0f)
					{
						float s = ((float)Math.Sqrt(dx * dx + dy * dy) / length - 1f) * rotateMix + 1f;
						bone.A *= s;
						bone.C *= s;
					}
				}
				boneX = x;
				boneY = y;
				if (rotate)
				{
					float a = bone.A;
					float b = bone.B;
					float c = bone.C;
					float d = bone.D;
					float r;
					if (tangents)
					{
						r = positions[p - 1];
					}
					else if (spaces[k + 1] == 0f)
					{
						r = positions[p + 2];
					}
					else
					{
						r = SpineCompactMath.Atan2(dy, dx);
					}
					r -= SpineCompactMath.Atan2(c, a) - offsetRotation * Mathf.Deg2Rad;
					float cos;
					float sin;
					if (tip)
					{
						cos = SpineCompactMath.Cos(r);
						sin = SpineCompactMath.Sin(r);
						float length = bone.Length;
						boneX += (length * (cos * a - sin * c) - dx) * rotateMix;
						boneY += (length * (sin * a + cos * c) - dy) * rotateMix;
					}
					if (r > Mathf.PI)
					{
						r -= 2f * Mathf.PI;
					}
					else if (r < -Mathf.PI)
					{
						r += 2f * Mathf.PI;
					}
					r *= rotateMix;
					cos = SpineCompactMath.Cos(r);
					sin = SpineCompactMath.Sin(r);
					bone.A = cos * a - sin * c;
					bone.B = cos * b - sin * d;
					bone.C = sin * a + cos * c;
					bone.D = sin * b + cos * d;
				}
				k++;
				p += PositionValues;
			}
		}

		/// <summary>PathConstraint.ComputeWorldPositions for an unweighted path attachment.</summary>
		private float[] ComputeWorldPositions(ConstraintState constraint, int spacesCount, bool tangents, bool percentPosition, bool percentSpacing)
		{
			SpineCompactConstraint data = constraint.Data;
			float position = constraint.Position;
			float[] spaces = constraint.Spaces;
			float[] output = Resize(ref constraint.Positions, spacesCount * PositionValues + 2);
			bool closed = data.PathClosed;
			int verticesLength = data.PathVertices.Length;
			int curveCount = verticesLength / CurveValues;
			int prevCurve = -1;
			float pathLength;
			float[] world;
			if (!data.PathConstantSpeed)
			{
				float[] lengths = data.PathLengths;
				curveCount -= !closed ? 2 : 1;
				pathLength = lengths[curveCount];
				if (percentPosition)
				{
					position *= pathLength;
				}
				if (percentSpacing)
				{
					for (int i = 0; i < spacesCount; i++)
					{
						spaces[i] *= pathLength;
					}
				}
				world = Resize(ref constraint.World, TwoCurveValues);
				int j = 0;
				int o = 0;
				int curve = 0;
				while (j < spacesCount)
				{
					float space = spaces[j];
					position += space;
					float p = position;
					if (closed)
					{
						p %= pathLength;
						if (p < 0f)
						{
							p += pathLength;
						}
						curve = 0;
					}
					else if (p < 0f)
					{
						if (prevCurve != -BeforePath)
						{
							prevCurve = -BeforePath;
							GetPathWorldVertices(constraint, SecondPointX, CurveSegmentValues, world, 0);
						}
						AddBeforePosition(p, world, 0, output, o);
						j++;
						o += PositionValues;
						continue;
					}
					else if (p > pathLength)
					{
						if (prevCurve != -AfterPath)
						{
							prevCurve = -AfterPath;
							GetPathWorldVertices(constraint, verticesLength - CurveValues, CurveSegmentValues, world, 0);
						}
						AddAfterPosition(p - pathLength, world, 0, output, o);
						j++;
						o += PositionValues;
						continue;
					}
					float length;
					for (;;)
					{
						length = lengths[curve];
						if (p <= length)
						{
							break;
						}
						curve++;
					}
					if (curve == 0)
					{
						p /= length;
					}
					else
					{
						float prev = lengths[curve - 1];
						p = (p - prev) / (length - prev);
					}
					if (curve != prevCurve)
					{
						prevCurve = curve;
						if (closed && curve == curveCount)
						{
							GetPathWorldVertices(constraint, verticesLength - CurveSegmentValues, CurveSegmentValues, world, 0);
							GetPathWorldVertices(constraint, 0, CurveSegmentValues, world, CurveSegmentValues);
						}
						else
						{
							GetPathWorldVertices(constraint, curve * CurveValues + SecondPointX, TwoCurveValues, world, 0);
						}
					}
					AddCurvePosition(p, world[0], world[1], world[SecondPointX], world[SecondPointY], world[ThirdPointX], world[ThirdPointY], world[FourthPointX], world[FourthPointY], output, o, tangents || (j > 0 && space == 0f));
					j++;
					o += PositionValues;
				}
				return output;
			}
			if (closed)
			{
				verticesLength += 2;
				world = Resize(ref constraint.World, verticesLength);
				GetPathWorldVertices(constraint, SecondPointX, verticesLength - CurveSegmentValues, world, 0);
				GetPathWorldVertices(constraint, 0, 2, world, verticesLength - CurveSegmentValues);
				world[verticesLength - 2] = world[0];
				world[verticesLength - 1] = world[1];
			}
			else
			{
				curveCount--;
				verticesLength -= CurveSegmentValues;
				world = Resize(ref constraint.World, verticesLength);
				GetPathWorldVertices(constraint, 2, verticesLength, world, 0);
			}
			float[] curves = Resize(ref constraint.Curves, curveCount);
			pathLength = 0f;
			float x1 = world[0];
			float y1 = world[1];
			float cx1 = 0f, cy1 = 0f, cx2 = 0f, cy2 = 0f, x2 = 0f, y2 = 0f;
			float tmpx, tmpy, dddfx, dddfy, ddfx, ddfy, dfx, dfy;
			for (int i = 0, w = SecondPointX; i < curveCount; i++, w += CurveValues)
			{
				cx1 = world[w];
				cy1 = world[w + 1];
				cx2 = world[w + 2];
				cy2 = world[w + SecondPointY];
				x2 = world[w + ThirdPointX];
				y2 = world[w + ThirdPointY];
				tmpx = (x1 - cx1 * 2f + cx2) * BezierSecondDifference;
				tmpy = (y1 - cy1 * 2f + cy2) * BezierSecondDifference;
				dddfx = ((cx1 - cx2) * CubicWeight - x1 + x2) * BezierThirdDifference;
				dddfy = ((cy1 - cy2) * CubicWeight - y1 + y2) * BezierThirdDifference;
				ddfx = tmpx * 2f + dddfx;
				ddfy = tmpy * 2f + dddfy;
				dfx = (cx1 - x1) * BezierFirstDifference + tmpx + dddfx * BezierThirdTerm;
				dfy = (cy1 - y1) * BezierFirstDifference + tmpy + dddfy * BezierThirdTerm;
				pathLength += (float)Math.Sqrt(dfx * dfx + dfy * dfy);
				dfx += ddfx;
				dfy += ddfy;
				ddfx += dddfx;
				ddfy += dddfy;
				pathLength += (float)Math.Sqrt(dfx * dfx + dfy * dfy);
				dfx += ddfx;
				dfy += ddfy;
				pathLength += (float)Math.Sqrt(dfx * dfx + dfy * dfy);
				dfx += ddfx + dddfx;
				dfy += ddfy + dddfy;
				pathLength += (float)Math.Sqrt(dfx * dfx + dfy * dfy);
				curves[i] = pathLength;
				x1 = x2;
				y1 = y2;
			}
			if (percentPosition)
			{
				position *= pathLength;
			}
			if (percentSpacing)
			{
				for (int i = 0; i < spacesCount; i++)
				{
					spaces[i] *= pathLength;
				}
			}
			float[] segments = constraint.Segments;
			float curveLength = 0f;
			// The segment index carries over between spaces and restarts only
			// when the curve changes, as in Spine.
			for (int i = 0, o = 0, curve = 0, segment = 0; i < spacesCount; i++, o += PositionValues)
			{
				float space = spaces[i];
				position += space;
				float p = position;
				if (closed)
				{
					p %= pathLength;
					if (p < 0f)
					{
						p += pathLength;
					}
					curve = 0;
				}
				else if (p < 0f)
				{
					AddBeforePosition(p, world, 0, output, o);
					continue;
				}
				else if (p > pathLength)
				{
					AddAfterPosition(p - pathLength, world, verticesLength - CurveSegmentValues, output, o);
					continue;
				}
				float length;
				for (;;)
				{
					length = curves[curve];
					if (p <= length)
					{
						break;
					}
					curve++;
				}
				if (curve == 0)
				{
					p /= length;
				}
				else
				{
					float prev = curves[curve - 1];
					p = (p - prev) / (length - prev);
				}
				if (curve != prevCurve)
				{
					prevCurve = curve;
					int ii = curve * CurveValues;
					x1 = world[ii];
					y1 = world[ii + 1];
					cx1 = world[ii + 2];
					cy1 = world[ii + SecondPointY];
					cx2 = world[ii + ThirdPointX];
					cy2 = world[ii + ThirdPointY];
					x2 = world[ii + FourthPointX];
					y2 = world[ii + FourthPointY];
					tmpx = (x1 - cx1 * 2f + cx2) * CurveSecondDifference;
					tmpy = (y1 - cy1 * 2f + cy2) * CurveSecondDifference;
					dddfx = ((cx1 - cx2) * CubicWeight - x1 + x2) * CurveThirdDifference;
					dddfy = ((cy1 - cy2) * CubicWeight - y1 + y2) * CurveThirdDifference;
					ddfx = tmpx * 2f + dddfx;
					ddfy = tmpy * 2f + dddfy;
					dfx = (cx1 - x1) * CurveFirstDifference + tmpx + dddfx * BezierThirdTerm;
					dfy = (cy1 - y1) * CurveFirstDifference + tmpy + dddfy * BezierThirdTerm;
					curveLength = (float)Math.Sqrt(dfx * dfx + dfy * dfy);
					segments[0] = curveLength;
					for (ii = 1; ii < LastSegment - 1; ii++)
					{
						dfx += ddfx;
						dfy += ddfy;
						ddfx += dddfx;
						ddfy += dddfy;
						curveLength += (float)Math.Sqrt(dfx * dfx + dfy * dfy);
						segments[ii] = curveLength;
					}
					dfx += ddfx;
					dfy += ddfy;
					curveLength += (float)Math.Sqrt(dfx * dfx + dfy * dfy);
					segments[LastSegment - 1] = curveLength;
					dfx += ddfx + dddfx;
					dfy += ddfy + dddfy;
					curveLength += (float)Math.Sqrt(dfx * dfx + dfy * dfy);
					segments[LastSegment] = curveLength;
					segment = 0;
				}
				p *= curveLength;
				for (;;)
				{
					length = segments[segment];
					if (p <= length)
					{
						break;
					}
					segment++;
				}
				if (segment == 0)
				{
					p /= length;
				}
				else
				{
					float prev = segments[segment - 1];
					p = (float)segment + (p - prev) / (length - prev);
				}
				AddCurvePosition(p * CurveStep, x1, y1, cx1, cy1, cx2, cy2, x2, y2, output, o, tangents || (i > 0 && space == 0f));
			}
			return output;
		}

		/// <summary>VertexAttachment.ComputeWorldVertices for an unweighted, undeformed path on the target slot's bone.</summary>
		private static void GetPathWorldVertices(ConstraintState constraint, int start, int count, float[] worldVertices, int offset)
		{
			count += offset;
			float x = 0f;
			float y = 0f;
			float[] vertices = constraint.Data.PathVertices;
			BoneState bone = constraint.Target;
			x += bone.WorldX;
			y += bone.WorldY;
			float a = bone.A;
			float b = bone.B;
			float c = bone.C;
			float d = bone.D;
			int v = start;
			for (int w = offset; w < count; w += 2)
			{
				float vx = vertices[v];
				float vy = vertices[v + 1];
				worldVertices[w] = vx * a + vy * b + x;
				worldVertices[w + 1] = vx * c + vy * d + y;
				v += 2;
			}
		}

		private static void AddBeforePosition(float p, float[] temp, int i, float[] output, int o)
		{
			float x1 = temp[i];
			float y1 = temp[i + 1];
			float x2 = temp[i + SecondPointX] - x1;
			float y2 = temp[i + SecondPointY] - y1;
			float angle = SpineCompactMath.Atan2(y2, x2);
			output[o] = x1 + p * SpineCompactMath.Cos(angle);
			output[o + 1] = y1 + p * SpineCompactMath.Sin(angle);
			output[o + 2] = angle;
		}

		private static void AddAfterPosition(float p, float[] temp, int i, float[] output, int o)
		{
			float x1 = temp[i + SecondPointX];
			float y1 = temp[i + SecondPointY];
			float x2 = x1 - temp[i];
			float y2 = y1 - temp[i + 1];
			float angle = SpineCompactMath.Atan2(y2, x2);
			output[o] = x1 + p * SpineCompactMath.Cos(angle);
			output[o + 1] = y1 + p * SpineCompactMath.Sin(angle);
			output[o + 2] = angle;
		}

		private static void AddCurvePosition(float p, float x1, float y1, float cx1, float cy1, float cx2, float cy2, float x2, float y2, float[] output, int o, bool tangents)
		{
			if (p == 0f) p = MinimumCurvePercent;
			float p2 = p * p;
			float p3 = p2 * p;
			float q = 1f - p;
			float q2 = q * q;
			float q3 = q2 * q;
			float qp = q * p;
			float qp3 = qp * CubicWeight;
			float qp3q = q * qp3;
			float qp3p = qp3 * p;
			float x = x1 * q3 + cx1 * qp3q + cx2 * qp3p + x2 * p3;
			float y = y1 * q3 + cy1 * qp3q + cy2 * qp3p + y2 * p3;
			output[o] = x;
			output[o + 1] = y;
			if (tangents) output[o + 2] = (float)Math.Atan2(y - (y1 * q2 + cy1 * qp * 2f + cy2 * p2), x - (x1 * q2 + cx1 * qp * 2f + cx2 * p2));
		}

		/// <summary>ExposedList.Resize: the items keep their values; only a larger size reallocates.</summary>
		private static float[] Resize(ref float[] array, int size)
		{
			if (array == null || array.Length < size)
			{
				var grown = new float[size];
				if (array != null) Array.Copy(array, grown, array.Length);
				array = grown;
			}
			return array;
		}

		/// <summary>
		/// The constraint timelines, each with the runtime's own expression. A
		/// track's ConstraintIndex indexes the list of its kind.
		/// </summary>
		private void ApplyConstraintTracks(SpineCompactClipData clip, float time, float alpha)
		{
			if (clip.ConstraintTracks == null || clip.ConstraintTracks.Length == 0) return;
			for (int t = 0; t < clip.ConstraintTracks.Length; t++)
			{
				SpineCompactConstraintTrack track = clip.ConstraintTracks[t];
				float[] times = track.Times;
				if (time < times[0]) continue;
				float[] values = track.Values;
				int last = times.Length - 1;
				if (track.Kind == IkConstraintTrack)
				{
					// IkConstraintTimeline: the mix interpolates, the bend direction
					// is the previous key's, never interpolated.
					ConstraintState ik = m_IkConstraints[track.ConstraintIndex];
					if (time >= times[last])
					{
						ik.Mix += (values[last * 2] - ik.Mix) * alpha;
						ik.BendDirection = (int)values[last * 2 + 1];
						continue;
					}
					int index = Frame(times, time);
					float mix = values[index * 2];
					float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, Percent(times, index, time));
					ik.Mix += (mix + (values[(index + 1) * 2] - mix) * curve - ik.Mix) * alpha;
					ik.BendDirection = (int)values[index * 2 + 1];
				}
				else if (track.Kind == TransformConstraintTrack)
				{
					ConstraintState transform = m_TransformConstraints[track.ConstraintIndex];
					if (time >= times[last])
					{
						int n = last * TransformTrackValues;
						transform.RotateMix += (values[n] - transform.RotateMix) * alpha;
						transform.TranslateMix += (values[n + 1] - transform.TranslateMix) * alpha;
						transform.ScaleMix += (values[n + 2] - transform.ScaleMix) * alpha;
						transform.ShearMix += (values[n + ShearValueIndex] - transform.ShearMix) * alpha;
						continue;
					}
					int index = Frame(times, time);
					float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, Percent(times, index, time));
					int from = index * TransformTrackValues;
					int to = from + TransformTrackValues;
					float rotate = values[from];
					float translate = values[from + 1];
					float scale = values[from + 2];
					float shear = values[from + ShearValueIndex];
					transform.RotateMix += (rotate + (values[to] - rotate) * curve - transform.RotateMix) * alpha;
					transform.TranslateMix += (translate + (values[to + 1] - translate) * curve - transform.TranslateMix) * alpha;
					transform.ScaleMix += (scale + (values[to + 2] - scale) * curve - transform.ScaleMix) * alpha;
					transform.ShearMix += (shear + (values[to + ShearValueIndex] - shear) * curve - transform.ShearMix) * alpha;
				}
				else if (track.Kind == PathPositionTrack || track.Kind == PathSpacingTrack)
				{
					ConstraintState path = m_PathConstraints[track.ConstraintIndex];
					if (time >= times[last])
					{
						if (track.Kind == PathPositionTrack) path.Position += (values[last] - path.Position) * alpha;
						else path.Spacing += (values[last] - path.Spacing) * alpha;
						continue;
					}
					int index = Frame(times, time);
					float value = values[index];
					float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, Percent(times, index, time));
					if (track.Kind == PathPositionTrack) path.Position += (value + (values[index + 1] - value) * curve - path.Position) * alpha;
					else path.Spacing += (value + (values[index + 1] - value) * curve - path.Spacing) * alpha;
				}
				else
				{
					ConstraintState path = m_PathConstraints[track.ConstraintIndex];
					if (time >= times[last])
					{
						path.RotateMix += (values[last * 2] - path.RotateMix) * alpha;
						path.TranslateMix += (values[last * 2 + 1] - path.TranslateMix) * alpha;
						continue;
					}
					int index = Frame(times, time);
					float rotate = values[index * 2];
					float translate = values[index * 2 + 1];
					float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, Percent(times, index, time));
					path.RotateMix += (rotate + (values[(index + 1) * 2] - rotate) * curve - path.RotateMix) * alpha;
					path.TranslateMix += (translate + (values[(index + 1) * 2 + 1] - translate) * curve - path.TranslateMix) * alpha;
				}
			}
		}

		/// <summary>The baked bone's world matrix, for parity against Spine.</summary>
		public bool GetBoneWorld(string path, out float a, out float b, out float c, out float d,
			out float worldX, out float worldY, out float worldSignX, out float worldSignY)
		{
			// A path the skeleton has no bone for: false, which the caller handles.
			if (m_Bones.TryGetValue(path, out BoneState bone))
			{
				a = bone.A;
				b = bone.B;
				c = bone.C;
				d = bone.D;
				worldX = bone.WorldX;
				worldY = bone.WorldY;
				worldSignX = bone.WorldSignX;
				worldSignY = bone.WorldSignY;
				return true;
			}
			a = b = c = d = worldX = worldY = worldSignX = worldSignY = 0f;
			return false;
		}

		/// <summary>
		/// The update cache as names, for parity against Skeleton.UpdateCacheList:
		/// a bone by its own name, a constraint by its data name.
		/// </summary>
		public string[] UpdateCacheNames()
		{
			var names = new string[m_UpdateCache.Count];
			for (int i = 0; i < names.Length; i++)
			{
				names[i] = m_UpdateCache[i] is BoneState bone ? bone.Transform.name : ((ConstraintState)m_UpdateCache[i]).Data.Name;
			}
			return names;
		}

		/// <summary>An IK constraint's current mix and bend direction, by its index in the IK list.</summary>
		public void GetIkConstraint(int index, out float mix, out int bendDirection)
		{
			ConstraintState constraint = m_IkConstraints[index];
			mix = constraint.Mix;
			bendDirection = constraint.BendDirection;
		}

		private static Matrix4x4 BoneMatrix(BoneState bone)
		{
			var matrix = Matrix4x4.identity;
			matrix.m00 = bone.A;
			matrix.m01 = bone.B;
			matrix.m03 = bone.WorldX;
			matrix.m10 = bone.C;
			matrix.m11 = bone.D;
			matrix.m13 = bone.WorldY;
			return matrix;
		}

		/// <summary>
		/// SkeletonRenderer.LateUpdate. It does nothing while the MeshRenderer is
		/// disabled and rebuilds once it is enabled again, as the source did.
		/// </summary>
		public void UpdateMesh()
		{
			if (m_MeshRenderer == null || m_Filter == null || !m_MeshRenderer.enabled)
			{
				return;
			}
			m_Drawn.Clear();
			m_Vertices.Clear();
			m_Uvs.Clear();
			m_VertexColors.Clear();
			m_Materials.Clear();
			int submesh = -1;
			SpineCompactGeometry[] geometry = m_SetupClip.Geometry;
			for (int i = 0; i < m_DrawOrder.Length; i++)
			{
				int slot = m_DrawOrder[i];
				AttachmentEntry attachment = m_Attachments[slot];
				// A path attachment is the guide a PathConstraint follows, not a drawable.
				if (attachment == null || attachment.IsPath)
				{
					continue;
				}
				SpineBakedRenderer renderer = attachment.Renderer;
				if (submesh < 0 || m_Materials[submesh] != renderer.Material)
				{
					submesh++;
					m_Materials.Add(renderer.Material);
					if (m_Triangles.Count <= submesh)
					{
						m_Triangles.Add(new List<int>());
					}
					m_Triangles[submesh].Clear();
				}
				int first = m_Vertices.Count;
				SpineCompactGeometry quad = geometry[renderer.MeshIndex];
				Color32 color = VertexColor(m_Colors[slot], renderer.AttachmentColor);
				List<int> triangles = m_Triangles[submesh];
				if (quad.Offsets != null)
				{
					AddRegion(quad, FindBone(renderer.BonePath), color);
					AddQuadTriangles(triangles, first);
				}
				else if (quad.BonePaths != null || (quad.Triangles != null && quad.Triangles.Length > 0))
				{
					AddMesh(quad, renderer, color, m_Deforms[slot]);
					for (int k = 0; k < quad.Triangles.Length; k++) triangles.Add(first + quad.Triangles[k]);
				}
				else
				{
					AddLegacyQuad(quad, renderer, color);
					AddQuadTriangles(triangles, first);
				}
				m_Drawn.Add(renderer);
			}
			m_Mesh.Clear();
			m_Mesh.SetVertices(m_Vertices);
			m_Mesh.SetUVs(0, m_Uvs);
			m_Mesh.SetColors(m_VertexColors);
			m_Mesh.subMeshCount = submesh + 1;
			for (int i = 0; i <= submesh; i++)
			{
				m_Mesh.SetTriangles(m_Triangles[i], i, false);
			}
			m_Mesh.RecalculateBounds();
			if (m_Filter.sharedMesh != m_Mesh)
			{
				m_Filter.sharedMesh = m_Mesh;
			}
			bool materialsChanged = m_SharedMaterials.Length != m_Materials.Count;
			for (int i = 0; !materialsChanged && i < m_Materials.Count; i++)
			{
				materialsChanged = m_SharedMaterials[i] != m_Materials[i];
			}
			if (materialsChanged)
			{
				m_SharedMaterials = m_Materials.ToArray();
				m_MeshRenderer.sharedMaterials = m_SharedMaterials;
			}
		}

		/// <summary>
		/// RegionAttachment.ComputeWorldVertices on the raw offsets, written in
		/// FillVerts' vertex order (corners 1, 4, 2, 3); the baked UVs are in the
		/// same order.
		/// </summary>
		private void AddRegion(SpineCompactGeometry quad, BoneState bone, Color32 color)
		{
			float skeletonX = 0f;
			float skeletonY = 0f;
			float offsetX = skeletonX + bone.WorldX;
			float offsetY = skeletonY + bone.WorldY;
			float boneA = bone.A;
			float boneB = bone.B;
			float boneC = bone.C;
			float boneD = bone.D;
			float[] offsets = quad.Offsets;
			float x1 = offsets[0] * boneA + offsets[1] * boneB + offsetX;
			float y1 = offsets[0] * boneC + offsets[1] * boneD + offsetY;
			float x2 = offsets[SecondPointX] * boneA + offsets[SecondPointY] * boneB + offsetX;
			float y2 = offsets[SecondPointX] * boneC + offsets[SecondPointY] * boneD + offsetY;
			float x3 = offsets[ThirdPointX] * boneA + offsets[ThirdPointY] * boneB + offsetX;
			float y3 = offsets[ThirdPointX] * boneC + offsets[ThirdPointY] * boneD + offsetY;
			float x4 = offsets[FourthPointX] * boneA + offsets[FourthPointY] * boneB + offsetX;
			float y4 = offsets[FourthPointX] * boneC + offsets[FourthPointY] * boneD + offsetY;
			m_Vertices.Add(new Vector3(x1, y1, 0f));
			m_Vertices.Add(new Vector3(x4, y4, 0f));
			m_Vertices.Add(new Vector3(x2, y2, 0f));
			m_Vertices.Add(new Vector3(x3, y3, 0f));
			for (int k = 0; k < CornerCount; k++)
			{
				m_Uvs.Add(quad.UVs[k]);
				m_VertexColors.Add(color);
			}
		}

		/// <summary>
		/// VertexAttachment.ComputeWorldVertices: an unweighted mesh
		/// on its slot's bone, or each weighted vertex summed from the skeleton
		/// origin with one expression per bone, as Spine does.
		/// </summary>
		private void AddMesh(SpineCompactGeometry mesh, SpineBakedRenderer renderer, Color32 color, SpineCompactExposedList<float> deform)
		{
			float skeletonX = 0f;
			float skeletonY = 0f;
			float[] deformed = deform != null && deform.Count > 0 ? deform.Items : null;
			if (mesh.BonePaths == null)
			{
				BoneState bone = FindBone(renderer.BonePath);
				float offsetX = skeletonX;
				float offsetY = skeletonY;
				offsetX += bone.WorldX;
				offsetY += bone.WorldY;
				float boneA = bone.A;
				float boneB = bone.B;
				float boneC = bone.C;
				float boneD = bone.D;
				Vector3[] vertices = mesh.Vertices;
				for (int k = 0; k < vertices.Length; k++)
				{
					float deformedX = deformed == null ? vertices[k].x : deformed[k * 2];
					float deformedY = deformed == null ? vertices[k].y : deformed[k * 2 + 1];
					m_Vertices.Add(new Vector3(deformedX * boneA + deformedY * boneB + offsetX, deformedX * boneC + deformedY * boneD + offsetY, 0f));
					m_Uvs.Add(mesh.UVs[k]);
					m_VertexColors.Add(color);
				}
				return;
			}
			BoneState[][] bones = WeightedBones(mesh);
			int deformIndex = 0;
			for (int k = 0; k < bones.Length; k++)
			{
				float worldX = skeletonX;
				float worldY = skeletonY;
				BoneState[] vertexBones = bones[k];
				Vector2[] offsets = mesh.BoneOffsets[k];
				float[] weights = mesh.BoneWeights[k];
				for (int j = 0; j < vertexBones.Length; j++)
				{
					BoneState vertexBone = vertexBones[j];
					float offsetX = offsets[j].x;
					float offsetY = offsets[j].y;
					if (deformed != null)
					{
						offsetX += deformed[deformIndex++];
						offsetY += deformed[deformIndex++];
					}
					float weight = weights[j];
					worldX += (offsetX * vertexBone.A + offsetY * vertexBone.B + vertexBone.WorldX) * weight;
					worldY += (offsetX * vertexBone.C + offsetY * vertexBone.D + vertexBone.WorldY) * weight;
				}
				m_Vertices.Add(new Vector3(worldX, worldY, 0f));
				m_Uvs.Add(mesh.UVs[k]);
				m_VertexColors.Add(color);
			}
		}

		private BoneState[][] WeightedBones(SpineCompactGeometry mesh)
		{
			if (!m_WeightedBones.TryGetValue(mesh, out BoneState[][] bones))
			{
				bones = new BoneState[mesh.BonePaths.Length][];
				for (int k = 0; k < bones.Length; k++)
				{
					bones[k] = new BoneState[mesh.BonePaths[k].Length];
					for (int j = 0; j < bones[k].Length; j++)
					{
						bones[k][j] = FindBone(mesh.BonePaths[k][j]) ?? throw new InvalidOperationException("Baked Spine skeleton " + m_Root.name + " has no bone " + mesh.BonePaths[k][j] + " for a weighted mesh.");
					}
				}
				m_WeightedBones[mesh] = bones;
			}
			return bones;
		}

		/// <summary>The loot wheel pilot's region: a unit quad placed by the renderer's Transform.</summary>
		private void AddLegacyQuad(SpineCompactGeometry quad, SpineBakedRenderer renderer, Color32 color)
		{
			Matrix4x4 toMesh;
			// A renderer under no bone is placed by its own transform.
			if (!string.IsNullOrEmpty(renderer.BonePath) && m_Bones.TryGetValue(renderer.BonePath, out BoneState slotBone))
			{
				toMesh = BoneMatrix(slotBone) * Matrix4x4.TRS(renderer.transform.localPosition, renderer.transform.localRotation, renderer.transform.localScale);
			}
			else
			{
				toMesh = m_Root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
			}
			for (int k = 0; k < CornerCount; k++)
			{
				Vector3 vertex = toMesh.MultiplyPoint3x4(quad.Vertices[k]);
				vertex.z = 0f;
				m_Vertices.Add(vertex);
				m_Uvs.Add(quad.UVs[k]);
				m_VertexColors.Add(color);
			}
		}

		/// <summary>ArraysMeshGenerator.FillTriangles for a region.</summary>
		private static void AddQuadTriangles(List<int> triangles, int first)
		{
			triangles.Add(first);
			triangles.Add(first + 2);
			triangles.Add(first + 1);
			triangles.Add(first + 2);
			triangles.Add(first + (CornerCount - 1));
			triangles.Add(first + 1);
		}

		/// <summary>
		/// ArraysMeshGenerator.FillVerts with pmaVertexColors (every source
		/// SkeletonRenderer used it) and a white skeleton colour.
		/// </summary>
		public static Color32 VertexColor(Color slot, Color attachment)
		{
			var color = new Color32(0, 0, 0, 0);
			color.a = (byte)((float)byte.MaxValue * slot.a * attachment.a);
			color.r = (byte)(slot.r * attachment.r * (float)color.a);
			color.g = (byte)(slot.g * attachment.g * (float)color.a);
			color.b = (byte)(slot.b * attachment.b * (float)color.a);
			return color;
		}

		public void DestroyMesh()
		{
			if (m_Mesh == null)
			{
				return;
			}
			if (m_Filter != null && m_Filter.sharedMesh == m_Mesh)
			{
				m_Filter.sharedMesh = null;
			}
			if (Application.isPlaying)
			{
				UnityEngine.Object.Destroy(m_Mesh);
			}
			else
			{
				UnityEngine.Object.DestroyImmediate(m_Mesh);
			}
			m_Mesh = null;
		}

		private BoneState Bone(string path)
		{
			if (m_Bones.TryGetValue(path, out BoneState bone))
			{
				return bone;
			}
			Transform transform = Find(path);
			if (transform == null)
			{
				return null;
			}
			bone = new BoneState
			{
				Transform = transform,
				Position = transform.localPosition,
				Rotation = transform.localRotation.eulerAngles.z,
				Scale = transform.localScale,
			};
			m_Bones[path] = bone;
			return bone;
		}

		private void ApplyBone(SpineCompactClipData clip, SpineCompactBoneTrack track, float time, float alpha)
		{
			BoneState bone = Bone(track.Path);
			if (bone == null || track.Times == null || track.Times.Length == 0 || time < track.Times[0])
			{
				return;
			}
			if (track.Kind == RotateBoneTrack)
			{
				float[] times = track.Times;
				int last = times.Length - 1;
				float delta;
				if (time >= times[last])
				{
					delta = track.DataRotation + track.X[last] - bone.Rotation;
				}
				else
				{
					int index = Frame(times, time);
					float rotation = track.X[index];
					float nextTime = times[index + 1];
					float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, 1f - (time - nextTime) / (times[index] - nextTime));
					delta = track.X[index + 1] - rotation;
					while (delta > HalfTurnDegrees)
					{
						delta -= FullTurnDegrees;
					}
					while (delta < -HalfTurnDegrees)
					{
						delta += FullTurnDegrees;
					}
					delta = track.DataRotation + (rotation + delta * curve) - bone.Rotation;
				}
				while (delta > HalfTurnDegrees)
				{
					delta -= FullTurnDegrees;
				}
				while (delta < -HalfTurnDegrees)
				{
					delta += FullTurnDegrees;
				}
				bone.Rotation += delta * alpha;
				bone.RotationDirty = true;
			}
			else if (track.Kind == ScaleBoneTrack)
			{
				// ScaleTimeline blends the interpolated target in the same expression.
				float[] times = track.Times;
				int last = times.Length - 1;
				if (time >= times[last])
				{
					bone.Scale.x += (track.DataScaleX * track.X[last] - bone.Scale.x) * alpha;
					bone.Scale.y += (track.DataScaleY * track.Y[last] - bone.Scale.y) * alpha;
				}
				else
				{
					int index = Frame(times, time);
					float x = track.X[index];
					float y = track.Y[index];
					float nextTime = times[index + 1];
					float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, 1f - (time - nextTime) / (times[index] - nextTime));
					bone.Scale.x += (track.DataScaleX * (x + (track.X[index + 1] - x) * curve) - bone.Scale.x) * alpha;
					bone.Scale.y += (track.DataScaleY * (y + (track.Y[index + 1] - y) * curve) - bone.Scale.y) * alpha;
				}
				bone.ScaleDirty = true;
			}
			else if (track.Kind == ShearBoneTrack)
			{
				// ShearTimeline.Apply: each axis adds its own setup shear (DataX,
				// DataY) to the parenthesised interpolation, in one expression.
				float[] times = track.Times;
				int last = times.Length - 1;
				if (time >= times[last])
				{
					bone.ShearX += (track.DataX + track.X[last] - bone.ShearX) * alpha;
					bone.ShearY += (track.DataY + track.Y[last] - bone.ShearY) * alpha;
					return;
				}
				int index = Frame(times, time);
				float x = track.X[index];
				float y = track.Y[index];
				float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, Percent(times, index, time));
				bone.ShearX += (track.DataX + (x + (track.X[index + 1] - x) * curve) - bone.ShearX) * alpha;
				bone.ShearY += (track.DataY + (y + (track.Y[index + 1] - y) * curve) - bone.ShearY) * alpha;
			}
			else
			{
				// TranslateTimeline adds setup and key before the interpolated delta.
				float[] times = track.Times;
				int last = times.Length - 1;
				if (time >= times[last])
				{
					bone.Position.x += (track.DataX + track.X[last] - bone.Position.x) * alpha;
					bone.Position.y += (track.DataY + track.Y[last] - bone.Position.y) * alpha;
				}
				else
				{
					int index = Frame(times, time);
					float x = track.X[index];
					float y = track.Y[index];
					float nextTime = times[index + 1];
					float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, 1f - (time - nextTime) / (times[index] - nextTime));
					bone.Position.x += (track.DataX + x + (track.X[index + 1] - x) * curve - bone.Position.x) * alpha;
					bone.Position.y += (track.DataY + y + (track.Y[index + 1] - y) * curve - bone.Position.y) * alpha;
				}
				bone.PositionDirty = true;
			}
		}

		private void ApplyFollower(SpineCompactClipData clip, SpineCompactFollowerTrack track, float time, float alpha)
		{
			if (track.Times == null || track.Times.Length == 0 || time < track.Times[0])
			{
				return;
			}
			if (!m_FollowerStates.TryGetValue(track.Path, out FollowerState state))
			{
				Transform missing = Find(track.Path);
				if (missing == null)
				{
					return;
				}
				state = new FollowerState
				{
					X = missing.localPosition.x,
					Y = missing.localPosition.y,
					Rotation = missing.localRotation.eulerAngles.z,
					ScaleX = missing.localScale.x,
					ScaleY = missing.localScale.y,
					ScaleZ = missing.localScale.z
				};
				m_FollowerStates[track.Path] = state;
			}
			if (track.HasX || track.HasY)
			{
				// Keep Spine's complete expression here. Materialising a rounded
				// target first loses the one ULP that the real timeline preserves
				// while subtracting the current bone value.
				if (time >= track.Times[track.Times.Length - 1])
				{
					state.X += (track.DataX + track.X[track.X.Length - 1] - state.X) * alpha;
					state.Y += (track.DataY + track.Y[track.Y.Length - 1] - state.Y) * alpha;
				}
				else
				{
					int index = Frame(track.Times, time);
					float percent = Percent(track.Times, index, time);
					float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, percent);
					state.X += (track.DataX + track.X[index] + (track.X[index + 1] - track.X[index]) * curve - state.X) * alpha;
					state.Y += (track.DataY + track.Y[index] + (track.Y[index + 1] - track.Y[index]) * curve - state.Y) * alpha;
				}
			}
			if (track.HasScaleX || track.HasScaleY)
			{
				if (time >= track.Times[track.Times.Length - 1])
				{
					state.ScaleX += (track.DataScaleX * track.X[track.X.Length - 1] - state.ScaleX) * alpha;
					state.ScaleY += (track.DataScaleY * track.Y[track.Y.Length - 1] - state.ScaleY) * alpha;
				}
				else
				{
					int index = Frame(track.Times, time);
					float percent = Percent(track.Times, index, time);
					float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, percent);
					state.ScaleX += (track.DataScaleX * (track.X[index] + (track.X[index + 1] - track.X[index]) * curve) - state.ScaleX) * alpha;
					state.ScaleY += (track.DataScaleY * (track.Y[index] + (track.Y[index + 1] - track.Y[index]) * curve) - state.ScaleY) * alpha;
				}
			}
			if (track.HasScaleZ)
			{
				state.ScaleZ = track.DataScaleZ;
			}
			if (track.HasRotation)
			{
				float target = track.DataRotation + EvaluateAngle(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
				float delta = target - state.Rotation;
				while (delta > HalfTurnDegrees)
				{
					delta -= FullTurnDegrees;
				}
				while (delta < -HalfTurnDegrees)
				{
					delta += FullTurnDegrees;
				}
				state.Rotation += delta * alpha;
			}
		}

		/// <summary>AttachmentTimeline.Apply: the key resolves through the skins; alpha does not apply.</summary>
		private void ApplyAttachment(SpineCompactSlotTrack track, float time)
		{
			float[] times = track.Times;
			if (time < times[0])
			{
				return;
			}
			int index = time >= times[times.Length - 1] ? times.Length - 1 : Frame(times, time);
			string attachmentName = track.AttachmentNames[index];
			SetAttachment(track.SlotIndex, attachmentName != null ? GetAttachment(track.SlotIndex, attachmentName) : null);
		}

		private void ApplyDeform(SpineCompactClipData clip, SpineCompactDeformTrack track, float time, float alpha)
		{
			SpineBakedRenderer renderer = m_Attachments[track.SlotIndex]?.Renderer;
			if (renderer == null || Array.IndexOf(track.MeshIndices, renderer.MeshIndex) < 0 || time < track.Times[0]) return;
			SpineCompactExposedList<float> deform = m_Deforms[track.SlotIndex] ??= new SpineCompactExposedList<float>();
			int count = track.Vertices[0].Length;
			// Spine forces a full write only for this slot and this timeline.
			if (deform.Count != count) alpha = 1f;
			if (deform.Items.Length < count) Array.Resize(ref deform.Items, count);
			deform.Count = count;
			float[] values = deform.Items;
			int last = track.Times.Length - 1;
			if (time >= track.Times[last])
			{
				float[] end = track.Vertices[last];
				if (alpha < 1f)
				{
					for (int i = 0; i < count; i++) values[i] = values[i] + (end[i] - values[i]) * alpha;
				}
				else
				{
					Array.Copy(end, values, count);
				}
				return;
			}
			int frame = Frame(track.Times, time);
			float[] start = track.Vertices[frame];
			float[] next = track.Vertices[frame + 1];
			float curve = CurvePercent(track.CurveTypes[frame], track.CurveOffsets[frame], clip.CurveCatalog, Percent(track.Times, frame, time));
			if (alpha < 1f)
			{
				for (int i = 0; i < count; i++) values[i] = values[i] + (start[i] + (next[i] - start[i]) * curve - values[i]) * alpha;
			}
			else
			{
				for (int i = 0; i < count; i++) values[i] = start[i] + (next[i] - start[i]) * curve;
			}
		}

		/// <summary>ColorTimeline.Apply on the slot's float colour.</summary>
		private void ApplyColor(SpineCompactClipData clip, SpineCompactColorTrack track, float time, float alpha)
		{
			float[] times = track.Times;
			if (time < times[0])
			{
				return;
			}
			Color color;
			if (time >= times[times.Length - 1])
			{
				color = track.Colors[times.Length - 1];
			}
			else
			{
				int index = Frame(times, time);
				Color previous = track.Colors[index];
				Color next = track.Colors[index + 1];
				float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, Percent(times, index, time));
				color = new Color(
					previous.r + (next.r - previous.r) * curve,
					previous.g + (next.g - previous.g) * curve,
					previous.b + (next.b - previous.b) * curve,
					previous.a + (next.a - previous.a) * curve);
			}
			Color slot = m_Colors[track.SlotIndex];
			if (alpha < 1f)
			{
				slot.r += (color.r - slot.r) * alpha;
				slot.g += (color.g - slot.g) * alpha;
				slot.b += (color.b - slot.b) * alpha;
				slot.a += (color.a - slot.a) * alpha;
			}
			else
			{
				slot = color;
			}
			m_Colors[track.SlotIndex] = slot;
		}

		/// <summary>DrawOrderTimeline.Apply: alpha does not apply to the draw order.</summary>
		private void ApplyDrawOrder(SpineCompactDrawOrderTrack track, float time)
		{
			float[] times = track.Times;
			if (time < times[0])
			{
				return;
			}
			int index = time >= times[times.Length - 1] ? times.Length - 1 : Frame(times, time);
			int[] order = track.Orders[index];
			if (order == null)
			{
				for (int i = 0; i < m_DrawOrder.Length; i++)
				{
					m_DrawOrder[i] = i;
				}
			}
			else
			{
				for (int i = 0; i < order.Length; i++)
				{
					m_DrawOrder[i] = order[i];
				}
			}
		}

		/// <summary>EventTimeline.Apply: (lastTime, time], wrapping once when lastTime > time.</summary>
		private static void ApplyEvents(SpineCompactClipData clip, float[] frames, float lastTime, float time, SpineCompactExposedList<SpineCompactEvent> fired)
		{
			int count = frames.Length;
			if (lastTime > time)
			{
				ApplyEvents(clip, frames, lastTime, (float)int.MaxValue, fired);
				lastTime = -1f;
			}
			else if (lastTime >= frames[count - 1])
			{
				return;
			}
			if (time < frames[0])
			{
				return;
			}
			int index;
			if (lastTime < frames[0])
			{
				index = 0;
			}
			else
			{
				index = Frame(frames, lastTime) + 1;
				float frame = frames[index];
				while (index > 0 && frames[index - 1] == frame)
				{
					index--;
				}
			}
			while (index < count && time >= frames[index])
			{
				fired.Add(clip.Events[index]);
				index++;
			}
		}

		private float[] EventTimes(SpineCompactClipData clip)
		{
			if (!m_EventTimes.TryGetValue(clip, out float[] times))
			{
				times = new float[clip.Events.Length];
				for (int i = 0; i < times.Length; i++)
				{
					times[i] = clip.Events[i].Time;
				}
				m_EventTimes[clip] = times;
			}
			return times;
		}

		/// <summary>
		/// CurveTimeline.GetCurvePercent with the same table layout and float order.
		/// </summary>
		private static float CurvePercent(byte type, int offset, float[] catalog, float percent)
		{
			percent = Mathf.Clamp01(percent);
			if (type == 0)
			{
				return percent;
			}
			if (type == 1)
			{
				return 0f;
			}
			int index = offset * CurveTableStride;
			float curveType = catalog[index];
			if (curveType == 0f)
			{
				return percent;
			}
			if (curveType == 1f)
			{
				return 0f;
			}
			index++;
			float currentPercent = 0f;
			int startIndex = index;
			int endIndex = index + (CurveTableStride - 1);
			while (index < endIndex)
			{
				currentPercent = catalog[index];
				if (currentPercent >= percent)
				{
					float previousPercent;
					float previousValue;
					if (index == startIndex)
					{
						previousPercent = 0f;
						previousValue = 0f;
					}
					else
					{
						previousPercent = catalog[index - 2];
						previousValue = catalog[index - 1];
					}
					return previousValue + (catalog[index + 1] - previousValue) * (percent - previousPercent) / (currentPercent - previousPercent);
				}
				index += 2;
			}
			float lastValue = catalog[index - 1];
			return lastValue + (1f - lastValue) * (percent - currentPercent) / (1f - currentPercent);
		}

		private static float EvaluateAngle(float[] times, float[] values, byte[] types, int[] offsets, float[] catalog, float time)
		{
			if (time >= times[times.Length - 1])
			{
				return values[times.Length - 1];
			}
			int index = Frame(times, time);
			float percent = Percent(times, index, time);
			float curve = CurvePercent(types[index], offsets[index], catalog, percent);
			float delta = values[index + 1] - values[index];
			while (delta > HalfTurnDegrees)
			{
				delta -= FullTurnDegrees;
			}
			while (delta < -HalfTurnDegrees)
			{
				delta += FullTurnDegrees;
			}
			return values[index] + delta * curve;
		}

		private static float Percent(float[] times, int index, float time)
		{
			return 1f - (time - times[index + 1]) / (times[index] - times[index + 1]);
		}

		/// <summary>The index of the last key at or before time, matching Spine's interval test.</summary>
		private static int Frame(float[] times, float time)
		{
			int low = 0;
			int high = times.Length;
			while (low < high)
			{
				int middle = (low + high) >> 1;
				if (times[middle] <= time)
				{
					low = middle + 1;
				}
				else
				{
					high = middle;
				}
			}
			return low - 1;
		}

		private BoneState FindBone(string path)
		{
			// Null for a path without a bone: the callers decide what that means.
			return m_Bones.TryGetValue(path, out BoneState bone) ? bone : null;
		}

		private Transform Find(string path)
		{
			// Null for a path without a transform: the callers decide what that means.
			return m_Transforms.TryGetValue(path, out Transform transform) ? transform : null;
		}

		private static string AnimationPath(Transform root, Transform transform)
		{
			if (transform == root)
			{
				return string.Empty;
			}
			string path = transform.name;
			for (Transform parent = transform.parent; parent != null && parent != root; parent = parent.parent)
			{
				path = parent.name + "/" + path;
			}
			return path;
		}

		/// <summary>The player's own slot renderers; a nested player owns its subtree.</summary>
		public static SpineBakedRenderer[] CollectOwnRenderers(Transform root)
		{
			var renderers = new List<SpineBakedRenderer>();
			foreach (Transform child in OwnDescendants(root))
			{
				SpineBakedRenderer renderer = child.GetComponent<SpineBakedRenderer>();
				if (renderer != null) renderers.Add(renderer);
			}
			return renderers.ToArray();
		}

		private static IEnumerable<Transform> OwnDescendants(Transform root)
		{
			var stack = new Stack<Transform>();
			for (int i = root.childCount - 1; i >= 0; i--)
			{
				stack.Push(root.GetChild(i));
			}
			while (stack.Count > 0)
			{
				Transform current = stack.Pop();
				if (current.GetComponent<SpineCompactPlayback>() != null)
				{
					continue;
				}
				yield return current;
				for (int i = current.childCount - 1; i >= 0; i--)
				{
					stack.Push(current.GetChild(i));
				}
			}
		}
	}
}
