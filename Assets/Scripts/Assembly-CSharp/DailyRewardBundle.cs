using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class DailyRewardBundle
{
	public List<DailyReward> GetRewards(int level)
	{
		if (this.isBundle)
		{
			return this.rewards;
		}
		// Use Unity's original seeded sequence so the selected reward stays the same.
		var random = new GameplayRandom(RewardSystem.RandomSeed(level));
		int index = random.Range(0, this.rewards.Count);
		return new List<DailyReward>
		{
			this.rewards[index]
		};
	}

	[SerializeField]
	private bool isBundle;

	[SerializeField]
	private List<DailyReward> rewards;
}
