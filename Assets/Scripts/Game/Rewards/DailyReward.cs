using System;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	[Serializable]
	public struct DailyReward
	{
		[SerializeField]
		public PrizeType prize;

		[SerializeField]
		public int prizeCount;
	}
}
