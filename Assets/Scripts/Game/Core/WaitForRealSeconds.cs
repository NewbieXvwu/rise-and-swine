using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>Waits for a number of real seconds in a coroutine, whatever Time.timeScale is.</summary>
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
