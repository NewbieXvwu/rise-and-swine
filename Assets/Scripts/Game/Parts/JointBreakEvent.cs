using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>Forwards Unity's OnJointBreak message of its GameObject to a callback.</summary>
	public class JointBreakEvent : MonoBehaviour
	{
		private void OnJointBreak(float breakForce)
		{
			if (onJointBreak != null)
			{
				onJointBreak(this);
			}
		}

		public JointBreak onJointBreak;

		/// <summary>Called when a joint on the object breaks.</summary>
		public delegate void JointBreak(JointBreakEvent sender);
	}
}
