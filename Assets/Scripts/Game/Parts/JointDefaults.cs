using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>Adds joints the way Unity 2018 did.</summary>
	// Unity 6 places the anchor of a joint added to an object with a MeshRenderer at
	// the top of the mesh bounds. Unity 2018, which the game's physics was built on,
	// starts every new joint at the object's origin, and the contraption joints only
	// stay stable from there. Joints the game creates at runtime start from that state.
	public static class JointDefaults
	{
		public static T AddJoint<T>(this GameObject gameObject) where T : Joint
		{
			return JointDefaults.ResetAnchor(gameObject.AddComponent<T>());
		}

		public static T ResetAnchor<T>(T joint) where T : Joint
		{
			joint.anchor = Vector3.zero;
			return joint;
		}
	}
}
