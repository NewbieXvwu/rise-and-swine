using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class PredefinedRewards : Singleton<PredefinedRewards>
	{
		public bool Initialized
		{
			get
			{
				return initialized;
			}
		}

		public bool AllRewardsGiven
		{
			get
			{
				return RewardsGiven >= rewardsAmount;
			}
		}

		private bool FirstRewardGiven
		{
			get
			{
				return GameProgress.GetBool(ProgressKeys.PredefinedFirstRewardGiven, false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool(ProgressKeys.PredefinedFirstRewardGiven, value, GameProgress.Location.Local);
			}
		}

		private int RewardsGiven
		{
			get
			{
				return GameProgress.GetInt(ProgressKeys.PredefinedRewardsGiven, 0, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetInt(ProgressKeys.PredefinedRewardsGiven, value, GameProgress.Location.Local);
			}
		}

		private void Awake()
		{
			SetAsPersistant();
			if (Singleton<GameConfigurationManager>.Instance.HasData)
			{
				Initialize();
			}
			else
			{
				GameConfigurationManager instance = Singleton<GameConfigurationManager>.Instance;
				instance.OnHasData += new Action(Initialize);
			}
		}

		private void Initialize()
		{
			rewards = new List<ResourceId>();
			Dictionary<string, string> values = Singleton<GameConfigurationManager>.Instance.GetValues("first_predefined_reward");
			Dictionary<string, string> values2 = Singleton<GameConfigurationManager>.Instance.GetValues("predefined_rewards");
			// The app config names the rewards as BasePart.PartType members,
			// parsed as they always were (Enum.Parse also takes a number and a
			// comma separated list), then turned into IDs. A value no table
			// row has (MAX, an undefined number) has no ID: LegacyPartIds logs
			// an error and gives None, which has no skins, so it is never given.
			if (values.ContainsKey("reward"))
			{
				object obj;
				if (!TryParse(typeof(BasePart.PartType), values["reward"], out obj))
				{
					return;
				}
				firstReward = LegacyPartIds.ToId((BasePart.PartType)obj);
			}
			if (values2.ContainsKey("amount") && int.TryParse(values2["amount"], out rewardsAmount))
			{
				for (int i = 0; i < rewardsAmount; i++)
				{
					if (!values2.ContainsKey("reward_" + i.ToString()))
					{
						return;
					}
					object obj2;
					if (!TryParse(typeof(BasePart.PartType), values2["reward_" + i.ToString()], out obj2))
					{
						return;
					}
					ResourceId part = LegacyPartIds.ToId((BasePart.PartType)obj2);
					if (!GetRewardGiven(part))
					{
						rewards.Add(part);
					}
				}
			}
			initialized = true;
		}

		private bool TryParse(Type type, string value, out object target)
		{
			target = null;
			try
			{
				target = Enum.Parse(type, value);
				return target != null;
			}
			catch (ArgumentException ex)
			{
				if (ex is ArgumentNullException)
				{
				}
			}
			return false;
		}

		public bool GetReward(BasePart.PartTier tier, out BasePart part)
		{
			part = null;
			if (rewards != null && rewards.Count > 0)
			{
				int num = UnityEngine.Random.Range(0, rewards.Count);
				int num2 = num;
				do
				{
					num++;
					if (num >= rewards.Count)
					{
						num = 0;
					}
					ResourceId partId = (!FirstRewardGiven) ? firstReward : rewards[num];
					List<BasePart> customParts = CustomizationManager.GetCustomParts(partId, tier, true);
					if (customParts.Count > 0)
					{
						int num3 = UnityEngine.Random.Range(0, customParts.Count);
						int num4 = num3;
						do
						{
							num3++;
							if (num3 >= customParts.Count)
							{
								num3 = 0;
							}
							if (customParts[num3].craftable)
							{
								part = customParts[num3];
								if (FirstRewardGiven)
								{
									SetRewardGiven(partId, true);
								}
								else
								{
									FirstRewardGiven = true;
								}
								num = num2;
								num3 = num4;
							}
						}
						while (num3 != num4);
					}
				}
				while (num != num2);
			}
			return part != null;
		}

		public static PredefinedRewards Create()
		{
			if (Singleton<PredefinedRewards>.Instance == null)
			{
				GameObject gameObject = new GameObject("PredefinedRewards (Singleton)");
				return gameObject.AddComponent<PredefinedRewards>();
			}
			return Singleton<PredefinedRewards>.Instance;
		}

		private bool GetRewardGiven(ResourceId part)
		{
			return GameProgress.GetBool(ProgressKeys.PredefinedRewardGiven(LegacyPartIds.SaveName(part)), false, GameProgress.Location.Local, null);
		}

		private void SetRewardGiven(ResourceId part, bool given)
		{
			if (given && rewards.Contains(part))
			{
				rewards.Remove(part);
			}
			if (given)
			{
				RewardsGiven++;
			}
			GameProgress.SetBool(ProgressKeys.PredefinedRewardGiven(LegacyPartIds.SaveName(part)), given, GameProgress.Location.Local);
		}

		private ResourceId firstReward;

		private List<ResourceId> rewards;

		private bool initialized;

		private int rewardsAmount;
	}
}
