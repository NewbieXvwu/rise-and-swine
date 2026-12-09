using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	[Serializable]
	public struct DailyReward
	{
		[FormerlySerializedAs("prize")]
		[SerializeField]
		public PrizeType Prize;

		[FormerlySerializedAs("prizeCount")]
		[SerializeField]
		public int PrizeCount;
	}
}
