using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.SpineBake
{
	/// <summary>
	/// Consumer-side SkeletonUtilityBone Override data. The component sits on the
	/// bone it drives; <see cref="Source"/> is the Transform the original Override
	/// follower read (the game moves that one, not the bone). The compact skeleton
	/// reads it before its world-transform pass, as SkeletonUtility does in
	/// UpdateLocal.
	/// </summary>
	public sealed class SpineCompactBoneOverride : MonoBehaviour
	{
		/// <summary>The SkeletonUtilityBone Override Transform; the bone itself when null.</summary>
		public Transform Source;

		public bool Position;
		public bool Rotation;
		public bool Scale;
		[Range(0f, 1f)] public float Alpha = 1f;
		public Transform ParentReference;
		[FormerlySerializedAs("FlipX")]
		[SerializeField]
		private bool m_flipX;
		public bool FlipX => m_flipX;
	}
}
