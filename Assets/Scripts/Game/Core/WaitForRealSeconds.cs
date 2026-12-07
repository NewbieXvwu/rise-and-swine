using UnityEngine;

namespace RiseAndSwine.Core
{
	public class WaitForRealSeconds : CustomYieldInstruction
	{
		public WaitForRealSeconds(float time)
		{
			endTime = Time.realtimeSinceStartup + time;
		}

		public override bool keepWaiting
		{
			get
			{
				return Time.realtimeSinceStartup < endTime;
			}
		}

		private float endTime;
	}
}
