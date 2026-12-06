using UnityEngine;

namespace RiseAndSwine.Parts
{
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

		public delegate void JointBreak(JointBreakEvent sender);
	}
}
