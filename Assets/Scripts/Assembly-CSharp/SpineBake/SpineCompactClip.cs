using System;
using UnityEngine;

// One baked Spine 3.4 animation. Each array holds the source timelines of one
// kind with Spine's own key times, values and curve types, so playback can
// evaluate them with the runtime's interval search and float order. Whether a
// clip loops is not part of the clip: as in Spine, the track entry decides.
[Serializable]
public sealed class SpineCompactClipData
{
	public string Name;
	public float Duration;
	/// <summary>Number of slots in the source skeleton; draw orders index them.</summary>
	public int SlotCount;
	public SpineCompactBoneSetup[] Setup;
	public SpineCompactBoneTrack[] Bones;
	public SpineCompactEarTrack[] Ears;
	public SpineCompactFollowerTrack[] Followers;
	public SpineCompactSlotTrack[] Slots;
	public SpineCompactColorTrack[] Colors;
	/// <summary>The animation's draw-order timeline, or null when it has none.</summary>
	public SpineCompactDrawOrderTrack DrawOrder;
	public SpineCompactTransformSetup[] FollowerSetup;
	public float[] CurveCatalog;
	public SpineCompactGeometry[] Geometry;
	/// <summary>The event timeline's keys in the source order.</summary>
	public SpineCompactEvent[] Events;
}

[Serializable]
public sealed class SpineCompactBoneSetup
{
	public string Path;
	public Vector3 Position;
	public float Rotation;
	public Vector3 Scale;
	public bool InheritRotation = true;
	public bool InheritScale = true;
	public float ShearX;
	public float ShearY;
}

[Serializable]
public sealed class SpineCompactBoneTrack
{
	public string Path;
	/// <summary>0 = position, 1 = rotation (degrees), 2 = scale.</summary>
	public int Kind;
	public float DataX;
	public float DataY;
	public float DataRotation;
	public float DataScaleX;
	public float DataScaleY;
	public float[] Times;
	public float[] X;
	public float[] Y;
	public byte[] CurveTypes;
	public int[] CurveOffsets;
	public float[] Curves;
}

[Serializable]
public sealed class SpineCompactEarTrack
{
	public string Path;
	public string FacePath;
	public string[] RotationChain;
	public int Kind;
	public float DataX;
	public float DataY;
	public float DataRotation;
	public float DataScaleX;
	public float DataScaleY;
	public float[] Times;
	public float[] X;
	public float[] Y;
	public byte[] CurveTypes;
	public int[] CurveOffsets;
}

[Serializable]
public sealed class SpineCompactFollowerTrack
{
	public string Path;
	public bool HasX;
	public bool HasY;
	public bool HasRotation;
	public bool HasScaleX;
	public bool HasScaleY;
	public bool HasScaleZ;
	public float DataX;
	public float DataY;
	public float DataRotation;
	public float DataScaleX;
	public float DataScaleY;
	public float DataScaleZ;
	public float[] Times;
	public float[] X;
	public float[] Y;
	public float[] Rotation;
	public float[] ScaleX;
	public float[] ScaleY;
	public float[] ScaleZ;
	public byte[] CurveTypes;
	public int[] CurveOffsets;
	public float[] Curves;
}

/// <summary>
/// An attachment timeline. The baker resolves each key through the skin, as
/// Skeleton.GetAttachment does, so a name is the attachment's own name (the
/// renderer's AttachmentName) and null means the slot is empty.
/// </summary>
[Serializable]
public sealed class SpineCompactSlotTrack
{
	public int SlotIndex;
	public float[] Times;
	public string[] AttachmentNames;
}

/// <summary>A slot colour timeline: the slot's own RGBA keys as floats.</summary>
[Serializable]
public sealed class SpineCompactColorTrack
{
	public int SlotIndex;
	public float[] Times;
	public Color[] Colors;
	public byte[] CurveTypes;
	public int[] CurveOffsets;
	public float[] Curves;
}

/// <summary>A draw-order timeline: per key the slot index at each draw position, or null for the setup order.</summary>
[Serializable]
public sealed class SpineCompactDrawOrderTrack
{
	public float[] Times;
	// SpineCompactFormat packs it; Unity cannot serialize a jagged array.
	[NonSerialized]
	public int[][] Orders;
}

[Serializable]
public sealed class SpineCompactEvent
{
	public float Time;
	public string Name;
	public int Int;
	public float Float;
	/// <summary>Null when neither the key nor the event data sets a string, as in SkeletonJson.</summary>
	public string String;
}

[Serializable]
public sealed class SpineCompactGeometry
{
	public Vector3[] Vertices;
	public Vector2[] UVs;
	public int[] Triangles;
	public string[][] BonePaths;
	public float[][] BoneWeights;
	public Vector2[][] BoneOffsets;
}

[Serializable]
public sealed class SpineCompactTransformSetup
{
	public string Path;
	public Vector3 Position;
	public Quaternion Rotation;
	public Vector3 Scale;
}
