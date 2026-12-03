#if UNITY_EDITOR
using Spine.Unity;
using UnityEngine;

public sealed class SpineCutoverReferenceProbe : MonoBehaviour
{
	public Behaviour Player;
	public SkeletonAnimation LegacyPlayer;
}
#endif
