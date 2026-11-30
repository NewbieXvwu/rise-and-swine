using System;
using System.Collections.Generic;
using System.Globalization;
using Spine;
using Spine.Unity;
using UnityEngine;

/// <summary>
/// Options for one baked skeleton. The compact baker uses the checked-in
/// Spine 3.4.02 runtime as the reference only in the Editor.
/// </summary>
public sealed class SpineBakeOptions
{
	public string OutputFolder;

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
/// Shared Editor helpers for the compact baker. The sampled-affine path was
/// removed; only the geometry/colour/matrix helpers still used by
/// SpineCompactBaker live here.
/// </summary>
public static class SpineBaker
{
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
