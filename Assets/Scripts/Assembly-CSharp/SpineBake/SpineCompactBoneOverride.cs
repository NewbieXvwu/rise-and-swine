using UnityEngine;

/// <summary>
/// Consumer-side SkeletonUtilityBone Override data. The compact skeleton reads
/// the original Transform before its world-transform pass, as SkeletonUtility
/// does in UpdateLocal.
/// </summary>
public sealed class SpineCompactBoneOverride : MonoBehaviour
{
	public bool Position;
	public bool Rotation;
	public bool Scale;
	[Range(0f, 1f)] public float Alpha = 1f;
	public Transform ParentReference;
	public bool FlipX;
}
