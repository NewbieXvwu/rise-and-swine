using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	[Serializable]
	public class DailyRewardBundle
	{
		public List<DailyReward> GetRewards(int level)
		{
			if (m_isBundle)
			{
				return rewards;
			}
			// Use Unity's original seeded sequence so the selected reward stays the same.
			var random = new GameplayRandom(RewardSystem.RandomSeed(level));
			int rewardIndex = random.Range(0, rewards.Count);
			return new List<DailyReward>
			{
				rewards[rewardIndex]
			};
		}

		[FormerlySerializedAs("isBundle")]
		[SerializeField]
		private bool m_isBundle;

		[SerializeField]
		private List<DailyReward> rewards;
	}
}
