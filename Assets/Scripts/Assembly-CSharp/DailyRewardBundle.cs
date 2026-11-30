using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class DailyRewardBundle
{
	public List<DailyReward> GetRewards(int level)
	{
		if (isBundle)
		{
			return rewards;
		}
		// Use Unity's original seeded sequence so the selected reward stays the same.
		var random = new GameplayRandom(RewardSystem.RandomSeed(level));
		int index = random.Range(0, rewards.Count);
		return new List<DailyReward>
		{
			rewards[index]
		};
	}

	[SerializeField]
	private bool isBundle;

	[SerializeField]
	private List<DailyReward> rewards;
}
