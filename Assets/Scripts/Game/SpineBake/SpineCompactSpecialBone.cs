using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.SpineBake
{
	/// <summary>
	/// Marks a Spine bone whose inheritRotation/inheritScale differs from the
	/// defaults. Mesh vertices come from the compact skeleton's Spine world
	/// matrices; Unity Transforms still use the bone's local values, as
	/// SkeletonUtilityBone Follow did.
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class SpineCompactSpecialBone : MonoBehaviour
	{
		public bool InheritRotation = true;

		public bool InheritScale = true;

		[FormerlySerializedAs("ShearX")]
		[SerializeField]
		private float m_shearX;

		[FormerlySerializedAs("ShearY")]
		[SerializeField]
		private float m_shearY;
	}
}
