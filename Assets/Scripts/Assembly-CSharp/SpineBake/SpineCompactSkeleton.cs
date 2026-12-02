using System;
using System.Collections.Generic;
using UnityEngine;

// The pose of one baked rig: what Spine 3.4 keeps in a Skeleton. Bones are the
// native Transform hierarchy under the player; slots keep the attachment name,
// the float RGBA colour and the draw order. Apply is Animation.Apply/Mix: it
// evaluates the baked timelines with the runtime's interval search, curve
// table and float order, and writes only what a timeline keys, so anything a
// clip does not touch keeps its last value (SetAnimation never resets it).
//
// Bone values live here, as on Spine's Bone, and reach the Transforms only in
// UpdateTransforms, which the player calls after AnimationState.Apply has
// dispatched the events, as SkeletonUtility updated its followers after Apply.
// An event listener therefore sees last frame's Transforms, as before. Ear
// tracks (ElPorkado) need the face's world matrix, so a clip with ear tracks
// writes the bones before its ear step.
//
// UpdateMesh is SkeletonRenderer.LateUpdate: one mesh on the source
// MeshRenderer, one quad per drawn slot in draw order, a new submesh where the
// material changes, vertex colours from FillVerts. Sorting against other
// objects, tie-breaks and consumers toggling that MeshRenderer therefore work
// exactly as with the source skeleton.
public sealed class SpineCompactSkeleton
{
	private sealed class BoneState
	{
		public Transform Transform;
		public BoneState Parent;
		public string ParentPath;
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
		public SpineCompactConstraint Data;
		public BoneState[] Bones;
		public BoneState Target;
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
		public readonly float[] Segments = new float[10];
	}

	private readonly Transform m_Root;

	private readonly SpineCompactClipData m_SetupClip;

	private readonly Dictionary<string, Transform> m_Transforms = new Dictionary<string, Transform>(StringComparer.Ordinal);
	private readonly Dictionary<string, SpineCompactBoneOverride> m_Overrides = new Dictionary<string, SpineCompactBoneOverride>(StringComparer.Ordinal);

	private readonly Dictionary<string, BoneState> m_Bones = new Dictionary<string, BoneState>(StringComparer.Ordinal);

	private readonly List<ConstraintState> m_Constraints = new List<ConstraintState>();
	private readonly HashSet<int> m_PathSlots = new HashSet<int>();

	private readonly List<BoneState> m_BoneOrder = new List<BoneState>();

	private readonly Dictionary<string, FollowerState> m_FollowerStates = new Dictionary<string, FollowerState>(StringComparer.Ordinal);

	private readonly SpineBakedRenderer[] m_Renderers;

	private readonly Dictionary<string, SpineBakedRenderer>[] m_BySlot;

	private readonly string[] m_SetupAttachments;

	private readonly Color[] m_SetupColors;

	private readonly string[] m_Attachments;

	private readonly Color[] m_Colors;

	private readonly int[] m_DrawOrder;

	private readonly Dictionary<SpineCompactClipData, float[]> m_EventTimes = new Dictionary<SpineCompactClipData, float[]>();

	private readonly MeshFilter m_Filter;

	private readonly MeshRenderer m_MeshRenderer;

	private readonly List<SpineBakedRenderer> m_Drawn = new List<SpineBakedRenderer>();

	private readonly List<Vector3> m_Vertices = new List<Vector3>();

	private readonly List<Vector2> m_Uvs = new List<Vector2>();

	private readonly List<Color32> m_VertexColors = new List<Color32>();

	private readonly List<List<int>> m_Triangles = new List<List<int>>();

	private readonly List<Material> m_Materials = new List<Material>();

	private Material[] m_SharedMaterials = Array.Empty<Material>();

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
		foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
		{
			string path = AnimationPath(root, child);
			m_Transforms[path] = child;
			SpineCompactBoneOverride over = child.GetComponent<SpineCompactBoneOverride>();
			if (over != null) m_Overrides[path] = over;
		}
		m_Filter = root.GetComponent<MeshFilter>();
		m_MeshRenderer = root.GetComponent<MeshRenderer>();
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
		m_BySlot = new Dictionary<string, SpineBakedRenderer>[slotCount];
		m_SetupAttachments = new string[slotCount];
		m_SetupColors = new Color[slotCount];
		for (int i = 0; i < slotCount; i++)
		{
			m_BySlot[i] = new Dictionary<string, SpineBakedRenderer>(StringComparer.Ordinal);
			m_SetupColors[i] = Color.white;
		}
		foreach (SpineBakedRenderer renderer in m_Renderers)
		{
			m_BySlot[renderer.SlotIndex][renderer.AttachmentName ?? string.Empty] = renderer;
			m_SetupColors[renderer.SlotIndex] = renderer.SlotColor;
			if (renderer.SetupEnabled)
			{
				m_SetupAttachments[renderer.SlotIndex] = renderer.AttachmentName;
			}
		}
		m_Attachments = new string[slotCount];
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
			};
			m_Bones[setup.Path] = bone;
			m_BoneOrder.Add(bone);
		}
		foreach (BoneState bone in m_BoneOrder)
		{
			bone.Parent = m_Bones.TryGetValue(bone.ParentPath, out BoneState parent) ? parent : null;
		}
		BuildConstraints();
		if (writeSetupPose)
		{
			SetToSetupPose();
		}
		else
		{
			SetBonesToSetupPose(false);
			SetSlotsToSetupPose();
		}
	}

	public int SlotCount => m_Attachments.Length;

	/// <summary>The baked setup pose, in Spine bone order.</summary>
	public IReadOnlyList<SpineCompactBoneSetup> Setup => m_SetupClip.Setup;

	public IReadOnlyList<SpineBakedRenderer> Renderers => m_Renderers;

	/// <summary>The renderers drawn by the last UpdateMesh, in draw order; quad i is vertices 4i to 4i+3.</summary>
	public IReadOnlyList<SpineBakedRenderer> Drawn => m_Drawn;

	public Mesh Mesh => m_Mesh;

	/// <summary>The slot's current attachment name, or null when the slot is empty.</summary>
	public string GetAttachment(int slotIndex) => m_Attachments[slotIndex];

	public Color GetSlotColor(int slotIndex) => m_Colors[slotIndex];

	/// <summary>Slot indices from back to front.</summary>
	public IReadOnlyList<int> DrawOrder => m_DrawOrder;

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
			m_Constraints.Add(state);
			if (source.Kind == 1)
			{
				m_PathSlots.Add(source.TargetSlotIndex);
				m_SetupAttachments[source.TargetSlotIndex] = source.PathName;
			}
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
		foreach (ConstraintState constraint in m_Constraints)
		{
			if (constraint.Data.Kind == 2)
			{
				constraint.Mix = constraint.Data.Mix;
				constraint.BendDirection = constraint.Data.BendDirection;
			}
			else if (constraint.Data.Kind == 0)
			{
				constraint.RotateMix = constraint.Data.RotateMix;
				constraint.TranslateMix = constraint.Data.TranslateMix;
				constraint.ScaleMix = constraint.Data.ScaleMix;
				constraint.ShearMix = constraint.Data.ShearMix;
			}
			else
			{
				constraint.Position = constraint.Data.Position;
				constraint.Spacing = constraint.Data.Spacing;
				constraint.RotateMix = constraint.Data.RotateMix;
				constraint.TranslateMix = constraint.Data.TranslateMix;
			}
		}
		UpdateBoneMatrices();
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

	public void SetSlotsToSetupPose()
	{
		for (int i = 0; i < m_Attachments.Length; i++)
		{
			m_Attachments[i] = m_SetupAttachments[i];
			m_Colors[i] = m_SetupColors[i];
			m_DrawOrder[i] = i;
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
		if (clip.Ears.Length > 0)
		{
			UpdateBoneTransforms();
		}
		for (int i = 0; i < clip.Ears.Length; i++)
		{
			ApplyEar(clip, clip.Ears[i], time, alpha);
		}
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
			if (!m_Bones.TryGetValue(pair.Key, out BoneState bone) || bone.Transform == null) continue;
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
		UpdateBoneMatrices();
		if (m_SetupClip.Ears.Length > 0)
		{
			// Legacy pilot clip: keep its old Transform path bit-identical.
			foreach (BoneState bone in m_BoneOrder)
			{
				if (bone.PositionDirty) bone.Transform.localPosition = bone.Position;
				if (bone.RotationDirty) bone.Transform.localRotation = Quaternion.Euler(0f, 0f, bone.AppliedRotation);
				if (bone.ScaleDirty) bone.Transform.localScale = bone.Scale;
				bone.PositionDirty = bone.RotationDirty = bone.ScaleDirty = false;
			}
			return;
		}
		foreach (BoneState bone in m_BoneOrder)
		{
			if (!bone.PositionDirty && !bone.RotationDirty && !bone.ScaleDirty)
			{
				Vector3 unchanged = bone.Transform.localScale;
				bone.Transform.localScale = new Vector3(unchanged.x, unchanged.y, bone.WorldSignX);
				continue;
			}
			// SkeletonUtilityBone Follow mode: position is the bone's local
			// x/y; a non-inheriting rotation is written in world space and the
			// z scale carries WorldSignX (the collider under a negative-scale
			// follower depends on it).
			bone.Transform.localPosition = bone.Position;
			if (bone.InheritRotation)
			{
				bone.Transform.localRotation = Quaternion.Euler(0f, 0f, bone.Rotation);
			}
			else
			{
				bone.Transform.rotation = Quaternion.Euler(0f, 0f, m_Root.rotation.eulerAngles.z + Spine.MathUtils.Atan2(bone.C, bone.A) * 57.2957764f);
			}
			bone.Transform.localScale = new Vector3(bone.Scale.x, bone.Scale.y, bone.WorldSignX);
			bone.PositionDirty = bone.RotationDirty = bone.ScaleDirty = false;
		}
	}

	private void UpdateBoneMatrices()
	{
		for (int i = 0; i < m_BoneOrder.Count; i++)
		{
			UpdateBoneMatrix(m_BoneOrder[i]);
		}
		ApplyConstraints();
	}

	private void UpdateBoneMatrix(BoneState bone) => UpdateBoneMatrix(bone, bone.Rotation);

	private void UpdateBoneMatrix(BoneState bone, float rotation)
	{
			float x = bone.Position.x;
			float y = bone.Position.y;
			float scaleX = bone.Scale.x;
			float scaleY = bone.Scale.y;
			float shearX = bone.ShearX;
			float shearY = bone.ShearY;
			bone.AppliedRotation = rotation;
			float degrees = rotation + 90f + shearY;
			float num = Spine.MathUtils.CosDeg(rotation + shearX) * scaleX;
			float num2 = Spine.MathUtils.CosDeg(degrees) * scaleY;
			float num3 = Spine.MathUtils.SinDeg(rotation + shearX) * scaleX;
			float num4 = Spine.MathUtils.SinDeg(degrees) * scaleY;
			BoneState parent = bone.Parent;
			if (parent == null)
			{
				bone.A = num;
				bone.B = num2;
				bone.C = num3;
				bone.D = num4;
				bone.WorldX = x;
				bone.WorldY = y;
				bone.WorldSignX = (float)Math.Sign(scaleX);
				return;
			}
			float num5 = parent.A;
			float num6 = parent.B;
			float num7 = parent.C;
			float num8 = parent.D;
			bone.WorldX = num5 * x + num6 * y + parent.WorldX;
			bone.WorldY = num7 * x + num8 * y + parent.WorldY;
			bone.WorldSignX = parent.WorldSignX * (float)Math.Sign(scaleX);
			if (bone.InheritRotation && bone.InheritScale)
			{
				bone.A = num5 * num + num6 * num3;
				bone.B = num5 * num2 + num6 * num4;
				bone.C = num7 * num + num8 * num3;
				bone.D = num7 * num2 + num8 * num4;
			}
			else if (bone.InheritRotation)
			{
				num5 = 1f;
				num6 = 0f;
				num7 = 0f;
				num8 = 1f;
				BoneState ancestor = parent;
				do
				{
					float cos = Spine.MathUtils.CosDeg(ancestor.AppliedRotation);
					float sin = Spine.MathUtils.SinDeg(ancestor.AppliedRotation);
					float num11 = num5 * cos + num6 * sin;
					num6 = num6 * cos - num5 * sin;
					num5 = num11;
					num11 = num7 * cos + num8 * sin;
					num8 = num8 * cos - num7 * sin;
					num7 = num11;
					if (!ancestor.InheritRotation) break;
					ancestor = ancestor.Parent;
				}
				while (ancestor != null);
				bone.A = num5 * num + num6 * num3;
				bone.B = num5 * num2 + num6 * num4;
				bone.C = num7 * num + num8 * num3;
				bone.D = num7 * num2 + num8 * num4;
			}
			else if (bone.InheritScale)
			{
				num5 = 1f;
				num6 = 0f;
				num7 = 0f;
				num8 = 1f;
				BoneState ancestor = parent;
				do
				{
					float cos = Spine.MathUtils.CosDeg(ancestor.AppliedRotation);
					float sin = Spine.MathUtils.SinDeg(ancestor.AppliedRotation);
					float ancestorScaleX = ancestor.Scale.x;
					float ancestorScaleY = ancestor.Scale.y;
					float num16 = cos * ancestorScaleX;
					float num17 = sin * ancestorScaleY;
					float num18 = sin * ancestorScaleX;
					float num19 = cos * ancestorScaleY;
					float num20 = num5 * num16 + num6 * num18;
					num6 = num6 * num19 - num5 * num17;
					num5 = num20;
					num20 = num7 * num16 + num8 * num18;
					num8 = num8 * num19 - num7 * num17;
					num7 = num20;
					if (ancestorScaleX >= 0f) sin = -sin;
					num20 = num5 * cos + num6 * sin;
					num6 = num6 * cos - num5 * sin;
					num5 = num20;
					num20 = num7 * cos + num8 * sin;
					num8 = num8 * cos - num7 * sin;
					num7 = num20;
					if (!ancestor.InheritScale) break;
					ancestor = ancestor.Parent;
				}
				while (ancestor != null);
				bone.A = num5 * num + num6 * num3;
				bone.B = num5 * num2 + num6 * num4;
				bone.C = num7 * num + num8 * num3;
				bone.D = num7 * num2 + num8 * num4;
			}
			else
			{
				bone.A = num;
				bone.B = num2;
				bone.C = num3;
				bone.D = num4;
			}

		}
	private void ApplyConstraints()
	{
		for (int i = 0; i < m_Constraints.Count; i++)
		{
			ConstraintState constraint = m_Constraints[i];
			if (constraint.Data.Kind == 0) ApplyTransformConstraint(constraint);
			else if (constraint.Data.Kind == 1) ApplyPathConstraint(constraint);
			else ApplyIkConstraint(constraint);
			for (int b = 0; b < m_BoneOrder.Count; b++)
			{
				if (IsDescendantOf(m_BoneOrder[b], constraint.Bones)) UpdateBoneMatrix(m_BoneOrder[b]);
			}
		}
	}

	private static bool IsDescendantOf(BoneState bone, BoneState[] ancestors)
	{
		BoneState parent = bone.Parent;
		while (parent != null)
		{
			for (int i = 0; i < ancestors.Length; i++)
			{
				if (parent == ancestors[i]) return true;
			}
			parent = parent.Parent;
		}
		return false;
	}

	/// <summary>IkConstraint.Apply for the one-bone form used by the workshop rigs.</summary>
	private void ApplyIkConstraint(ConstraintState constraint)
	{
		if (constraint.Bones.Length != 1)
		{
			throw new InvalidOperationException("IK constraints with " + constraint.Bones.Length + " bones are not baked yet.");
		}
		if (constraint.Mix == 0f) return;
		BoneState bone = constraint.Bones[0];
		BoneState parent = bone.Parent;
		float det = 1f / (parent.A * parent.D - parent.B * parent.C);
		float tx = constraint.Target.WorldX - parent.WorldX;
		float ty = constraint.Target.WorldY - parent.WorldY;
		float x = (tx * parent.D - ty * parent.B) * det - bone.Position.x;
		float y = (ty * parent.A - tx * parent.C) * det - bone.Position.y;
		float delta = Spine.MathUtils.Atan2(y, x) * 57.2957764f - bone.ShearX - bone.Rotation;
		if (bone.Scale.x < 0f) delta += 180f;
		if (delta > 180f) delta -= 360f;
		else if (delta < -180f) delta += 360f;
		UpdateBoneMatrix(bone, bone.Rotation + delta * constraint.Mix);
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
				float rotation = (float)Math.Atan2(c, a) - (float)Math.Atan2(c2, a2) + data.OffsetRotation * 0.0174532924f;
				if (rotation > 3.14159274f) rotation -= 6.28318548f;
				else if (rotation < -3.14159274f) rotation += 6.28318548f;
				rotation *= rotateMix;
				float cos = Spine.MathUtils.Cos(rotation);
				float sin = Spine.MathUtils.Sin(rotation);
				bone.A = cos * a2 - sin * c2;
				bone.B = cos * b2 - sin * d2;
				bone.C = sin * a2 + cos * c2;
				bone.D = sin * b2 + cos * d2;
			}
			if (translateMix > 0f)
			{
				float worldX = data.OffsetX * target.A + data.OffsetY * target.B + target.WorldX;
				float worldY = data.OffsetX * target.C + data.OffsetY * target.D + target.WorldY;
				bone.WorldX += (worldX - bone.WorldX) * translateMix;
				bone.WorldY += (worldY - bone.WorldY) * translateMix;
			}
			if (scaleMix > 0f)
			{
				float length = (float)Math.Sqrt(bone.A * bone.A + bone.C * bone.C);
				float targetLength = (float)Math.Sqrt(a * a + c * c);
				float scale = length <= 1E-05f ? 0f : (length + (targetLength - length + data.OffsetScaleX) * scaleMix) / length;
				bone.A *= scale;
				bone.C *= scale;
				length = (float)Math.Sqrt(bone.B * bone.B + bone.D * bone.D);
				targetLength = (float)Math.Sqrt(b * b + d * d);
				scale = length <= 1E-05f ? 0f : (length + (targetLength - length + data.OffsetScaleY) * scaleMix) / length;
				bone.B *= scale;
				bone.D *= scale;
			}
			if (shearMix > 0f)
			{
				float b2 = bone.B;
				float d2 = bone.D;
				float angle = Spine.MathUtils.Atan2(d2, b2);
				float delta = Spine.MathUtils.Atan2(d, b) - Spine.MathUtils.Atan2(c, a) - (angle - Spine.MathUtils.Atan2(bone.C, bone.A));
				if (delta > 3.14159274f) delta -= 6.28318548f;
				else if (delta < -3.14159274f) delta += 6.28318548f;
				delta = angle + (delta + data.OffsetShearY * 0.0174532924f) * shearMix;
				float length = (float)Math.Sqrt(b2 * b2 + d2 * d2);
				bone.B = Spine.MathUtils.Cos(delta) * length;
				bone.D = Spine.MathUtils.Sin(delta) * length;
			}
		}
	}

	/// <summary>PathConstraint.Update and ComputeWorldPositions, exactly as Spine 3.4 applies them.</summary>
	private void ApplyPathConstraint(ConstraintState constraint)
	{
		SpineCompactConstraint data = constraint.Data;
		if (data.PathVertices == null || data.PathVertices.Length == 0) return;
		float rotateMix = constraint.RotateMix;
		float translateMix = constraint.TranslateMix;
		bool translate = translateMix > 0f;
		bool rotate = rotateMix > 0f;
		if (!translate && !rotate) return;
		bool lengthSpacing = data.SpacingMode == 0;
		bool tangent = data.RotateMode == 0;
		bool chainScale = data.RotateMode == 2;
		int count = constraint.Bones.Length;
		int spacesCount = tangent ? count : count + 1;
		Resize(ref constraint.Spaces, spacesCount);
		float[] lengths = null;
		float spacing = constraint.Spacing;
		if (chainScale || lengthSpacing)
		{
			if (chainScale) lengths = Resize(ref constraint.Lengths, count);
			for (int i = 0; i < spacesCount - 1; i++)
			{
				BoneState bone = constraint.Bones[i];
				float length = bone.Scale.x;
				float x = length * bone.A;
				float y = length * bone.C;
				length = (float)Math.Sqrt(x * x + y * y);
				if (chainScale) lengths[i] = length;
				constraint.Spaces[i + 1] = lengthSpacing ? Math.Max(0f, length + spacing) : spacing;
			}
		}
		else
		{
			for (int i = 1; i < spacesCount; i++) constraint.Spaces[i] = spacing;
		}
				float[] positions = ComputeWorldPositions(constraint, spacesCount, tangent, data.PositionMode == 1, data.SpacingMode == 2);
		float offsetRotation = data.OffsetRotation;
		bool chain = data.RotateMode == 1 && offsetRotation == 0f;
		int k = 0;
		int p = 3;
		while (k < count)
		{
			BoneState bone = constraint.Bones[k];
			bone.WorldX += (positions[0] - bone.WorldX) * translateMix;
			bone.WorldY += (positions[1] - bone.WorldY) * translateMix;
			float nextX = positions[p];
			float nextY = positions[p + 1];
			float dx = nextX - positions[0];
			float dy = nextY - positions[1];
			if (chainScale)
			{
				float original = lengths[k];
				if (original != 0f)
				{
					float scale = ((float)Math.Sqrt(dx * dx + dy * dy) / original - 1f) * rotateMix + 1f;
					bone.A *= scale;
					bone.C *= scale;
				}
			}
			positions[0] = nextX;
			positions[1] = nextY;
			if (rotate)
			{
				float a = bone.A;
				float b = bone.B;
				float c = bone.C;
				float d = bone.D;
				float angle;
				if (tangent) angle = positions[p - 1];
				else if (constraint.Spaces[k + 1] == 0f) angle = positions[p + 2];
				else angle = Spine.MathUtils.Atan2(dy, dx);
				angle -= Spine.MathUtils.Atan2(c, a) - offsetRotation * 0.0174532924f;
				float cos;
				float sin;
				if (chain)
				{
					cos = Spine.MathUtils.Cos(angle);
					sin = Spine.MathUtils.Sin(angle);
					float length = bone.Scale.x;
					positions[0] += (length * (cos * a - sin * c) - dx) * rotateMix;
					positions[1] += (length * (sin * a + cos * c) - dy) * rotateMix;
				}
				if (angle > 3.14159274f) angle -= 6.28318548f;
				else if (angle < -3.14159274f) angle += 6.28318548f;
				angle *= rotateMix;
				cos = Spine.MathUtils.Cos(angle);
				sin = Spine.MathUtils.Sin(angle);
				bone.A = cos * a - sin * c;
				bone.B = cos * b - sin * d;
				bone.C = sin * a + cos * c;
				bone.D = sin * b + cos * d;
			}
			k++;
			p += 3;
		}
			}

	private float[] ComputeWorldPositions(ConstraintState constraint, int spacesCount, bool tangents, bool percentPosition, bool percentSpacing)
	{
		SpineCompactConstraint data = constraint.Data;
		float position = constraint.Position;
		float[] spaces = constraint.Spaces;
		float[] positions = Resize(ref constraint.Positions, spacesCount * 3 + 2);
		bool closed = data.PathClosed;
		int worldLength = data.PathVertices.Length;
		int segments = worldLength / 6;
		int current = -1;
		float total;
		float[] world;
		if (!data.PathConstantSpeed)
		{
			float[] lengths = data.PathLengths;
			segments -= closed ? 1 : 2;
			total = lengths[segments];
			if (percentPosition) position *= total;
			if (percentSpacing)
			{
				for (int s = 0; s < spacesCount; s++) spaces[s] *= total;
			}
			world = Resize(ref constraint.World, 8);
			int i = 0;
			int output = 0;
			int previous = 0;
			while (i < spacesCount)
			{
				float value = spaces[i];
				position += value;
				float p = position;
				if (closed)
				{
					p %= total;
					if (p < 0f) p += total;
					previous = 0;
				}
				else if (p < 0f)
				{
					if (current != -2)
					{
						current = -2;
						GetPathWorldVertices(constraint, 2, 4, world, 0);
					}
					AddBeforePosition(p, world, 0, positions, output);
					i++;
					output += 3;
					continue;
				}
				else if (p > total)
				{
					if (current != -3)
					{
						current = -3;
						GetPathWorldVertices(constraint, worldLength - 6, 4, world, 0);
					}
					AddAfterPosition(p - total, world, 0, positions, output);
					i++;
					output += 3;
					continue;
				}
				float end;
				for (;;)
				{
					end = lengths[previous];
					if (p <= end) break;
					previous++;
				}
				if (previous == 0) p /= end;
				else
				{
					float start = lengths[previous - 1];
					p = (p - start) / (end - start);
				}
				if (previous != current)
				{
					current = previous;
					if (closed && previous == segments)
					{
						GetPathWorldVertices(constraint, worldLength - 4, 4, world, 0);
						GetPathWorldVertices(constraint, 0, 4, world, 4);
					}
					else GetPathWorldVertices(constraint, previous * 6 + 2, 8, world, 0);
				}
				AddCurvePosition(p, world[0], world[1], world[2], world[3], world[4], world[5], world[6], world[7], positions, output, tangents || (i > 0 && value == 0f));
				i++;
				output += 3;
			}
			return positions;
		}
		if (closed)
		{
			worldLength += 2;
			world = Resize(ref constraint.World, worldLength);
			GetPathWorldVertices(constraint, 2, worldLength - 4, world, 0);
			GetPathWorldVertices(constraint, 0, 2, world, worldLength - 4);
			world[worldLength - 2] = world[0];
			world[worldLength - 1] = world[1];
		}
		else
		{
			segments--;
			worldLength -= 2;
			world = Resize(ref constraint.World, worldLength);
			GetPathWorldVertices(constraint, 2, worldLength, world, 0);
		}
		float[] curves = Resize(ref constraint.Curves, segments);
		total = 0f;
		float x1 = world[0];
		float y1 = world[1];
		float cx1 = 0f, cy1 = 0f, cx2 = 0f, cy2 = 0f, x2 = 0f, y2 = 0f;
		int k = 0;
		int w = 2;
		while (k < segments)
		{
			cx1 = world[w];
			cy1 = world[w + 1];
			cx2 = world[w + 2];
			cy2 = world[w + 3];
			x2 = world[w + 4];
			y2 = world[w + 5];
			float bx = (x1 - cx1 * 2f + cx2) * 0.1875f;
			float by = (y1 - cy1 * 2f + cy2) * 0.1875f;
			float ax = ((cx1 - cx2) * 3f - x1 + x2) * 0.09375f;
			float ay = ((cy1 - cy2) * 3f - y1 + y2) * 0.09375f;
			float dx = bx * 2f + ax;
			float dy = by * 2f + ay;
			float d1x = (cx1 - x1) * 0.75f + bx + ax * 0.166666672f;
			float d1y = (cy1 - y1) * 0.75f + by + ay * 0.166666672f;
			total += (float)Math.Sqrt(d1x * d1x + d1y * d1y);
			d1x += dx; d1y += dy; dx += ax; dy += ay;
			total += (float)Math.Sqrt(d1x * d1x + d1y * d1y);
			d1x += dx; d1y += dy;
			total += (float)Math.Sqrt(d1x * d1x + d1y * d1y);
			d1x += dx + ax; d1y += dy + ay;
			total += (float)Math.Sqrt(d1x * d1x + d1y * d1y);
			curves[k] = total;
			x1 = x2; y1 = y2;
			k++;
			w += 6;
		}
		if (percentPosition) position *= total;
		if (percentSpacing)
		{
			for (int i = 0; i < spacesCount; i++) spaces[i] *= total;
		}
		float[] segmentsArray = constraint.Segments;
		float segmentTotal = 0f;
		int m = 0;
		int output2 = 0;
		int previous2 = 0;
		while (m < spacesCount)
		{
			position += spaces[m];
			float p = position;
			if (closed)
			{
				p %= total;
				if (p < 0f) p += total;
				previous2 = 0;
			}
			else if (p < 0f)
			{
				AddBeforePosition(p, world, 0, positions, output2);
				m++;
				output2 += 3;
				continue;
			}
			else if (p > total)
			{
				AddAfterPosition(p - total, world, worldLength - 4, positions, output2);
				m++;
				output2 += 3;
				continue;
			}
			float end;
			for (;;)
			{
				end = curves[previous2];
				if (p <= end) break;
				previous2++;
			}
			if (previous2 == 0) p /= end;
			else
			{
				float start = curves[previous2 - 1];
				p = (p - start) / (end - start);
			}
			if (previous2 != current)
			{
				current = previous2;
				int n = previous2 * 6;
				x1 = world[n]; y1 = world[n + 1];
				cx1 = world[n + 2]; cy1 = world[n + 3];
				cx2 = world[n + 4]; cy2 = world[n + 5];
				x2 = world[n + 6]; y2 = world[n + 7];
				float bx = (x1 - cx1 * 2f + cx2) * 0.03f;
				float by = (y1 - cy1 * 2f + cy2) * 0.03f;
				float ax = ((cx1 - cx2) * 3f - x1 + x2) * 0.006f;
				float ay = ((cy1 - cy2) * 3f - y1 + y2) * 0.006f;
				float dx = bx * 2f + ax;
				float dy = by * 2f + ay;
				float d1x = (cx1 - x1) * 0.3f + bx + ax * 0.166666672f;
				float d1y = (cy1 - y1) * 0.3f + by + ay * 0.166666672f;
				segmentTotal = (float)Math.Sqrt(d1x * d1x + d1y * d1y);
				segmentsArray[0] = segmentTotal;
				for (n = 1; n < 8; n++)
				{
					d1x += dx; d1y += dy; dx += ax; dy += ay;
					segmentTotal += (float)Math.Sqrt(d1x * d1x + d1y * d1y);
					segmentsArray[n] = segmentTotal;
				}
				d1x += dx; d1y += dy;
				segmentTotal += (float)Math.Sqrt(d1x * d1x + d1y * d1y);
				segmentsArray[8] = segmentTotal;
				d1x += dx + ax; d1y += dy + ay;
				segmentTotal += (float)Math.Sqrt(d1x * d1x + d1y * d1y);
				segmentsArray[9] = segmentTotal;
			}
			p *= segmentTotal;
			int segment = 0;
			for (;;)
			{
				end = segmentsArray[segment];
				if (p <= end) break;
				segment++;
			}
			if (segment == 0) p /= end;
			else
			{
				float start = segmentsArray[segment - 1];
				p = (float)segment + (p - start) / (end - start);
			}
			AddCurvePosition(p * 0.1f, x1, y1, cx1, cy1, cx2, cy2, x2, y2, positions, output2, tangents || (m > 0 && spaces[m] == 0f));
			m++;
			output2 += 3;
		}
		return positions;
	}

	private void GetPathWorldVertices(ConstraintState constraint, int start, int count, float[] output, int offset)
	{
		BoneState bone = constraint.Target;
		float[] vertices = constraint.Data.PathVertices;
		for (int i = offset; i < offset + count; i += 2)
		{
			float x = vertices[start];
			float y = vertices[start + 1];
			output[i] = x * bone.A + y * bone.B + bone.WorldX;
			output[i + 1] = x * bone.C + y * bone.D + bone.WorldY;
			start += 2;
		}
	}

	private static void AddBeforePosition(float p, float[] temp, int i, float[] output, int o)
	{
		float x1 = temp[i];
		float y1 = temp[i + 1];
		float x2 = temp[i + 2] - x1;
		float y2 = temp[i + 3] - y1;
		float angle = Spine.MathUtils.Atan2(y2, x2);
		output[o] = x1 + p * Spine.MathUtils.Cos(angle);
		output[o + 1] = y1 + p * Spine.MathUtils.Sin(angle);
		output[o + 2] = angle;
	}

	private static void AddAfterPosition(float p, float[] temp, int i, float[] output, int o)
	{
		float x1 = temp[i + 2];
		float y1 = temp[i + 3];
		float x2 = x1 - temp[i];
		float y2 = y1 - temp[i + 1];
		float angle = Spine.MathUtils.Atan2(y2, x2);
		output[o] = x1 + p * Spine.MathUtils.Cos(angle);
		output[o + 1] = y1 + p * Spine.MathUtils.Sin(angle);
		output[o + 2] = angle;
	}

	private static void AddCurvePosition(float p, float x1, float y1, float cx1, float cy1, float cx2, float cy2, float x2, float y2, float[] output, int o, bool tangents)
	{
		if (p == 0f) p = 0.0001f;
		float p2 = p * p;
		float p3 = p2 * p;
		float q = 1f - p;
		float q2 = q * q;
		float q3 = q2 * q;
		float qp = q * p;
		float qp3 = qp * 3f;
		float qp3q = q * qp3;
		float qp3p = qp3 * p;
		float x = x1 * q3 + cx1 * qp3q + cx2 * qp3p + x2 * p3;
		float y = y1 * q3 + cy1 * qp3q + cy2 * qp3p + y2 * p3;
		output[o] = x;
		output[o + 1] = y;
		if (tangents) output[o + 2] = (float)Math.Atan2(y - (y1 * q2 + cy1 * qp * 2f + cy2 * p2), x - (x1 * q2 + cx1 * qp * 2f + cx2 * p2));
	}

	private static float[] Resize(ref float[] array, int size)
	{
		if (array == null || array.Length < size) array = new float[size];
		return array;
	}

	private void ApplyConstraintTracks(SpineCompactClipData clip, float time, float alpha)
	{
		if (clip.ConstraintTracks == null || clip.ConstraintTracks.Length == 0) return;
		for (int t = 0; t < clip.ConstraintTracks.Length; t++)
		{
			SpineCompactConstraintTrack track = clip.ConstraintTracks[t];
			if (track.ConstraintIndex < 0 || track.ConstraintIndex >= m_Constraints.Count) continue;
			ConstraintState constraint = m_Constraints[track.ConstraintIndex];
			if (!ConstraintValue(track, 0, clip.CurveCatalog, time, out float rotate)) continue;
			if (track.Kind == 0)
			{
				ConstraintValue(track, 1, clip.CurveCatalog, time, out float translate);
				ConstraintValue(track, 2, clip.CurveCatalog, time, out float scale);
				ConstraintValue(track, 3, clip.CurveCatalog, time, out float shear);
				constraint.RotateMix += (rotate - constraint.RotateMix) * alpha;
				constraint.TranslateMix += (translate - constraint.TranslateMix) * alpha;
				constraint.ScaleMix += (scale - constraint.ScaleMix) * alpha;
				constraint.ShearMix += (shear - constraint.ShearMix) * alpha;
			}
			else if (track.Kind == 4)
			{
				ConstraintValue(track, 1, clip.CurveCatalog, time, out float bend);
				constraint.Mix += (rotate - constraint.Mix) * alpha;
				constraint.BendDirection = (int)bend;
			}
			else if (track.Kind == 1) constraint.Position += (rotate - constraint.Position) * alpha;
			else if (track.Kind == 2) constraint.Spacing += (rotate - constraint.Spacing) * alpha;
			else
			{
				ConstraintValue(track, 1, clip.CurveCatalog, time, out float translate);
				constraint.RotateMix += (rotate - constraint.RotateMix) * alpha;
				constraint.TranslateMix += (translate - constraint.TranslateMix) * alpha;
			}
		}
	}

	private static bool ConstraintValue(SpineCompactConstraintTrack track, int channel, float[] catalog, float time, out float value)
	{
		value = 0f;
		if (track.Times == null || track.Times.Length == 0 || time < track.Times[0]) return false;
		int stride = track.Kind == 0 ? 4 : (track.Kind == 3 || track.Kind == 4 ? 2 : 1);
		int last = track.Times.Length - 1;
		if (time >= track.Times[last]) value = track.Values[last * stride + channel];
		else
		{
			int index = Frame(track.Times, time);
			float percent = Percent(track.Times, index, time);
			float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], catalog, percent);
			float from = track.Values[index * stride + channel];
			float to = track.Values[(index + 1) * stride + channel];
			value = from + (to - from) * curve;
		}
		return true;
	}

	/// <summary>The baked bone's world matrix, for parity against Spine's constrained bones.</summary>
	public bool GetBoneWorld(string path, out float a, out float b, out float c, out float d, out float worldX, out float worldY)
	{
		if (!m_Bones.TryGetValue(path, out BoneState bone))
		{
			foreach (KeyValuePair<string, BoneState> pair in m_Bones)
			{
				if (pair.Key.EndsWith("/" + path, StringComparison.Ordinal)) { bone = pair.Value; break; }
			}
		}
		if (bone != null)
		{
			a = bone.A;
			b = bone.B;
			c = bone.C;
			d = bone.D;
			worldX = bone.WorldX;
			worldY = bone.WorldY;
			return true;
		}
		a = b = c = d = worldX = worldY = 0f;
		return false;
	}

	public string DebugBone(string path)
	{
		if (!m_Bones.TryGetValue(path, out BoneState b))
		{
			foreach (KeyValuePair<string, BoneState> pair in m_Bones)
			{
				if (pair.Key.EndsWith("/" + path, StringComparison.Ordinal) || pair.Key == path) { path = pair.Key; b = pair.Value; goto found; }
			}
			return path + "=missing";
		}
		found:
		return path + " x=" + b.Position.x + " y=" + b.Position.y + " rot=" + b.Rotation + " sx=" + b.Scale.x + " sy=" + b.Scale.y + " shx=" + b.ShearX + " shy=" + b.ShearY + " ir=" + b.InheritRotation + " is=" + b.InheritScale;
	}

	private Matrix4x4 BoneMatrix(BoneState bone)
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
		Matrix4x4 toRoot = m_Root.worldToLocalMatrix;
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
			if (m_PathSlots.Contains(slot)) continue;
			string attachment = m_Attachments[slot];
			if (attachment == null)
			{
				continue;
			}
			if (!m_BySlot[slot].TryGetValue(attachment, out SpineBakedRenderer renderer))
			{
				Debug.LogError("Baked Spine skeleton " + m_Root.name + " has no renderer for attachment " + attachment + " of slot " + slot + ".", m_Root);
				continue;
			}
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
			if (quad.BonePaths != null || (quad.Triangles != null && quad.Triangles.Length > 0))
			{
				for (int k = 0; k < quad.Vertices.Length; k++)
				{
					Vector3 vertex;
					if (quad.BonePaths == null)
					{
						vertex = BoneMatrix(FindBone(renderer.BonePath)).MultiplyPoint3x4(quad.Vertices[k]);
					}
					else
					{
						vertex = Vector3.zero;
						for (int j = 0; j < quad.BonePaths[k].Length; j++)
						{
							BoneState bone = FindBone(quad.BonePaths[k][j]);
							Vector3 local = new Vector3(quad.BoneOffsets[k][j].x, quad.BoneOffsets[k][j].y, 0f);
							vertex += BoneMatrix(bone).MultiplyPoint3x4(local) * quad.BoneWeights[k][j];
						}
					}
					vertex.z = 0f;
					m_Vertices.Add(vertex);
					m_Uvs.Add(quad.UVs[k]);
					m_VertexColors.Add(color);
				}
				for (int k = 0; k < quad.Triangles.Length; k++) triangles.Add(first + quad.Triangles[k]);
			}
			else
			{
				Matrix4x4 toMesh;
				if (!string.IsNullOrEmpty(renderer.BonePath) && m_Bones.TryGetValue(renderer.BonePath, out BoneState slotBone))
				{
					toMesh = BoneMatrix(slotBone) * Matrix4x4.TRS(renderer.transform.localPosition, renderer.transform.localRotation, renderer.transform.localScale);
				}
				else
				{
					toMesh = toRoot * renderer.transform.localToWorldMatrix;
				}
				for (int k = 0; k < 4; k++)
				{
					Vector3 vertex = toMesh.MultiplyPoint3x4(quad.Vertices[k]);
					vertex.z = 0f;
					m_Vertices.Add(vertex);
					m_Uvs.Add(quad.UVs[k]);
					m_VertexColors.Add(color);
				}
				triangles.Add(first);
				triangles.Add(first + 2);
				triangles.Add(first + 1);
				triangles.Add(first + 2);
				triangles.Add(first + 3);
				triangles.Add(first + 1);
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

	/// <summary>World-space corners of a slot's quad, in the mesh's vertex order.</summary>
	public Vector3[] GetWorldVertices(SpineBakedRenderer renderer)
	{
		SpineCompactGeometry quad = m_SetupClip.Geometry[renderer.MeshIndex];
		var vertices = new Vector3[4];
		for (int k = 0; k < 4; k++)
		{
			vertices[k] = renderer.transform.TransformPoint(quad.Vertices[k]);
		}
		return vertices;
	}

	/// <summary>
	/// ArraysMeshGenerator.FillVerts with pmaVertexColors (every source
	/// SkeletonRenderer used it) and a white skeleton colour.
	/// </summary>
	public static Color32 VertexColor(Color slot, Color attachment)
	{
		var color = new Color32(0, 0, 0, 0);
		color.a = (byte)(255f * slot.a * attachment.a);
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
		if (track.Kind == 1)
		{
			float target = track.DataRotation + EvaluateAngle(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
			float delta = target - bone.Rotation;
			while (delta > 180f)
			{
				delta -= 360f;
			}
			while (delta < -180f)
			{
				delta += 360f;
			}
			bone.Rotation += delta * alpha;
			bone.RotationDirty = true;
		}
		else if (track.Kind == 2)
		{
			// Keep the data-scale multiply in the same expression as the curve
			// interpolation. Splitting it through Evaluate changes the last bit
			// because the compiler can no longer fuse the interpolation.
			float targetX = EvaluateScaled(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time, track.DataScaleX);
			float targetY = EvaluateScaled(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time, track.DataScaleY);
			bone.Scale.x += (targetX - bone.Scale.x) * alpha;
			bone.Scale.y += (targetY - bone.Scale.y) * alpha;
			bone.ScaleDirty = true;
		}
		else if (track.Kind == 3)
		{
			float target = track.DataX + Evaluate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
			bone.ShearX += (target - bone.ShearX) * alpha;
		}
		else if (track.Kind == 4)
		{
			float target = track.DataX + Evaluate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
			bone.ShearY += (target - bone.ShearY) * alpha;
		}
		else
		{
			float targetX = EvaluateTranslate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time, track.DataX);
			float targetY = EvaluateTranslate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time, track.DataY);
			bone.Position.x += (targetX - bone.Position.x) * alpha;
			bone.Position.y += (targetY - bone.Position.y) * alpha;
			bone.PositionDirty = true;
		}
	}

	private void ApplyEar(SpineCompactClipData clip, SpineCompactEarTrack track, float time, float alpha)
	{
		Transform ear = Find(track.Path);
		Transform face = Find(track.FacePath);
		if (ear == null || face == null || track.Times == null || track.Times.Length == 0 || time < track.Times[0])
		{
			return;
		}
		if (track.Kind == 0)
		{
			float x = EvaluateTranslate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time, track.DataX);
			float y = EvaluateTranslate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time, track.DataY);
			Vector3 world = face.TransformPoint(new Vector3(x, y, 0f));
			Vector3 targetPosition = ear.parent != null ? ear.parent.InverseTransformPoint(world) : world;
			if (alpha >= 1f)
			{
				ear.localPosition = targetPosition;
			}
			else
			{
				ear.localPosition += (targetPosition - ear.localPosition) * alpha;
			}
		}
		else if (track.Kind == 1)
		{
			float chain = 0f;
			for (int i = 0; i < track.RotationChain.Length; i++)
			{
				if (m_Bones.TryGetValue(track.RotationChain[i], out BoneState ancestor))
				{
					chain += ancestor.Rotation;
				}
			}
			float local = track.DataRotation + EvaluateAngle(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
			float target = chain + local;
			float current = m_Bones.TryGetValue(track.Path, out BoneState earBone) ? earBone.Rotation : ear.localRotation.eulerAngles.z;
			float delta = target - current;
			while (delta > 180f) delta -= 360f;
			while (delta < -180f) delta += 360f;
			ear.localRotation = Quaternion.Euler(0f, 0f, current + delta * alpha);
		}
		else
		{
			float x = track.DataScaleX * Evaluate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
			float y = track.DataScaleY * Evaluate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
			Vector3 targetScale = new Vector3(x, y, 1f);
			ear.localScale = alpha >= 1f ? targetScale : ear.localScale + (targetScale - ear.localScale) * alpha;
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
			while (delta > 180f)
			{
				delta -= 360f;
			}
			while (delta < -180f)
			{
				delta += 360f;
			}
			state.Rotation += delta * alpha;
		}
	}

	/// <summary>AttachmentTimeline.Apply: alpha does not apply to attachments.</summary>

	private void ApplyAttachment(SpineCompactSlotTrack track, float time)
	{
		float[] times = track.Times;
		if (time < times[0])
		{
			return;
		}
		int index = time >= times[times.Length - 1] ? times.Length - 1 : Frame(times, time);
		m_Attachments[track.SlotIndex] = track.AttachmentNames[index];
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
			ApplyEvents(clip, frames, lastTime, 2.14748365E+09f, fired);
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
		int i = offset * 19;
		float num = catalog[i];
		if (num == 0f)
		{
			return percent;
		}
		if (num == 1f)
		{
			return 0f;
		}
		i++;
		float num2 = 0f;
		int num3 = i;
		int num4 = i + 18;
		while (i < num4)
		{
			num2 = catalog[i];
			if (num2 >= percent)
			{
				float num5;
				float num6;
				if (i == num3)
				{
					num5 = 0f;
					num6 = 0f;
				}
				else
				{
					num5 = catalog[i - 2];
					num6 = catalog[i - 1];
				}
				return num6 + (catalog[i + 1] - num6) * (percent - num5) / (num2 - num5);
			}
			i += 2;
		}
		float num7 = catalog[i - 1];
		return num7 + (1f - num7) * (percent - num2) / (1f - num2);
	}

	private static float EvaluateScaled(float[] times, float[] values, byte[] types, int[] offsets, float[] catalog, float time, float dataScale)
	{
		if (time < times[0])
		{
			return dataScale * values[0];
		}
		int index = Frame(times, time);
		if (index + 1 >= times.Length)
		{
			return dataScale * values[times.Length - 1];
		}
		float percent = Percent(times, index, time);
		float curve = CurvePercent(types[index], offsets[index], catalog, percent);
		return dataScale * (values[index] + (values[index + 1] - values[index]) * curve);
	}

	private static float Evaluate(float[] times, float[] values, byte[] types, int[] offsets, float[] catalog, float time)
	{
		if (time < times[0])
		{
			return values[0];
		}
		int index = Frame(times, time);
		if (index + 1 >= times.Length)
		{
			return values[times.Length - 1];
		}
		float percent = Percent(times, index, time);
		float curve = CurvePercent(types[index], offsets[index], catalog, percent);
		return values[index] + (values[index + 1] - values[index]) * curve;
	}

	private static float EvaluateTranslate(float[] times, float[] values, byte[] types, int[] offsets, float[] catalog, float time, float data)
	{
		if (time >= times[times.Length - 1])
		{
			return data + values[times.Length - 1];
		}
		int index = Frame(times, time);
		float percent = Percent(times, index, time);
		float curve = CurvePercent(types[index], offsets[index], catalog, percent);
		return (data + values[index]) + (values[index + 1] - values[index]) * curve;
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
		while (delta > 180f)
		{
			delta -= 360f;
		}
		while (delta < -180f)
		{
			delta += 360f;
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
		return m_Bones.TryGetValue(path, out BoneState bone) ? bone : null;
	}

	private Transform Find(string path)
	{
		if (m_Transforms.TryGetValue(path, out Transform transform))
		{
			return transform;
		}
		transform = m_Root.Find(path);
		if (transform != null)
		{
			m_Transforms[path] = transform;
		}
		return transform;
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
			SpineBakedRenderer renderer = current.GetComponent<SpineBakedRenderer>();
			if (renderer != null)
			{
				renderers.Add(renderer);
			}
			for (int i = current.childCount - 1; i >= 0; i--)
			{
				stack.Push(current.GetChild(i));
			}
		}
		return renderers.ToArray();
	}

}
