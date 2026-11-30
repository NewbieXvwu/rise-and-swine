using System;
using UnityEngine;


[Serializable]
public sealed class SpineCompactClipData
{
	public string Name;
	public float Duration;
	public bool Loop;
	public SpineCompactBoneSetup[] Setup;
	public SpineCompactBoneTrack[] Bones;
	public SpineCompactEarTrack[] Ears;
	public SpineCompactFollowerTrack[] Followers;
	public SpineCompactSlotTrack[] Slots;
	public SpineCompactColorTrack[] Colors;
	public SpineCompactTransformSetup[] FollowerSetup;
	public float[] CurveCatalog;
	public SpineCompactGeometry[] Geometry;
	public SpineCompactEvent[] Events;
}

[Serializable]
public sealed class SpineCompactBoneSetup
{
	public string Path;
	public Vector3 Position;
	public float Rotation;
	public Vector3 Scale;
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

[Serializable]
public sealed class SpineCompactSlotTrack
{
	public int SlotIndex;
	public float[] Times;
	public string[] AttachmentNames;
}

[Serializable]
public sealed class SpineCompactColorTrack
{
	public int SlotIndex;
	public float[] Times;
	public Color32[] Colors;
	public byte[] CurveTypes;
	public int[] CurveOffsets;
	public float[] Curves;
}

[Serializable]
public sealed class SpineCompactEvent
{
	public float Time;
	public string Name;
	public int Int;
	public float Float;
	public string String;
}

[Serializable]
public sealed class SpineCompactGeometry
{
	public Vector3[] Vertices;
	public Vector2[] UVs;
}

[Serializable]
public sealed class SpineCompactTransformSetup
{
	public string Path;
	public Vector3 Position;
	public Quaternion Rotation;
	public Vector3 Scale;
}
