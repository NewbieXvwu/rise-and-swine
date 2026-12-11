using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;

namespace RiseAndSwine.Store
{
	public class CustomizationManager
	{
		public static void UnlockPart(BasePart part, string unlockType)
		{
			if (CustomizationManager.IsPartUnlocked(part))
			{
				return;
			}
			CustomizationManager.cachedUnlockedPartCount = -1;
			GameProgress.SetBool(ProgressKeys.CustomPartUnlocked(part.name), true, GameProgress.Location.Local);
			CustomizationManager.SetPartNew(part, true);
			CustomizationManager.SetPartUsed(part, false);
			if (CustomizationManager.OnPartUnlocked != null)
			{
				CustomizationManager.OnPartUnlocked(part);
			}
		}

		public static bool IsPartUnlocked(BasePart part)
		{
			return GameProgress.GetBool(ProgressKeys.CustomPartUnlocked(part.name), false, GameProgress.Location.Local, null);
		}

		public static bool HasNewParts()
		{
			return GameProgress.GetInt(ProgressKeys.NewParts, 0, GameProgress.Location.Local, null) > 0;
		}

		public static int NewPartCount()
		{
			return GameProgress.GetInt(ProgressKeys.NewParts, 0, GameProgress.Location.Local, null);
		}

		public static void SetPartNew(BasePart part, bool isNew)
		{
			string key = ProgressKeys.CustomPartNew(part.name);
			if (isNew && !GameProgress.HasKey(key, GameProgress.Location.Local, null))
			{
				GameProgress.SetBool(key, isNew, GameProgress.Location.Local);
				GameProgress.SetInt(ProgressKeys.NewParts, GameProgress.GetInt(ProgressKeys.NewParts, 0, GameProgress.Location.Local, null) + 1, GameProgress.Location.Local);
			}
			else if (!isNew && GameProgress.HasKey(key, GameProgress.Location.Local, null) && GameProgress.GetBool(key, false, GameProgress.Location.Local, null))
			{
				GameProgress.SetBool(key, isNew, GameProgress.Location.Local);
				GameProgress.SetInt(ProgressKeys.NewParts, GameProgress.GetInt(ProgressKeys.NewParts, 0, GameProgress.Location.Local, null) - 1, GameProgress.Location.Local);
			}
		}

		public static bool IsPartNew(BasePart part)
		{
			string key = ProgressKeys.CustomPartNew(part.name);
			return GameProgress.GetBool(key, false, GameProgress.Location.Local, null);
		}

		public static bool IsPartUsed(BasePart part)
		{
			string key = ProgressKeys.CustomPartUsed(part.name);
			return GameProgress.GetBool(key, false, GameProgress.Location.Local, null);
		}

		public static void SetPartUsed(BasePart part, bool used)
		{
			string key = ProgressKeys.CustomPartUsed(part.name);
			if (!used && !GameProgress.HasKey(key, GameProgress.Location.Local, null))
			{
				GameProgress.SetBool(key, used, GameProgress.Location.Local);
			}
			else if (used && !GameProgress.GetBool(key, false, GameProgress.Location.Local, null))
			{
				GameProgress.SetBool(key, used, GameProgress.Location.Local);
				PlayerProgress.ExperienceType experienceType = PlayerProgress.ExperienceType.NewCommonPartViewed;
				if (part.m_partTier == BasePart.PartTier.Rare)
				{
					experienceType = PlayerProgress.ExperienceType.NewRarePartViewed;
				}
				else if (part.m_partTier == BasePart.PartTier.Epic)
				{
					experienceType = PlayerProgress.ExperienceType.NewEpicPartViewed;
				}
				else if (part.m_partTier == BasePart.PartTier.Legendary)
				{
					experienceType = PlayerProgress.ExperienceType.NewLegendaryPartViewed;
				}
				Singleton<PlayerProgress>.Instance.AddExperience(experienceType);
			}
		}

		private static bool HasPartFlags(BasePart part, PartFlags flags)
		{
			if (part == null)
			{
				return false;
			}
			PartFlags partFlags = CustomizationManager.PartFlags.None;
			if (!CustomizationManager.IsPartUnlocked(part))
			{
				partFlags |= CustomizationManager.PartFlags.Locked;
			}
			if (part.craftable)
			{
				partFlags |= CustomizationManager.PartFlags.Craftable;
			}
			if (part.lootCrateReward)
			{
				partFlags |= CustomizationManager.PartFlags.Rewardable;
			}
			return (partFlags & flags) == flags;
		}

		public static int GetUnlockedPartCount(bool useTier = false, BasePart.PartTier tier = BasePart.PartTier.Common)
		{
			int unlockedCount = 0;
			if (!useTier)
			{
				unlockedCount = CustomizationManager.cachedUnlockedPartCount;
			}
			if (unlockedCount < 0 || useTier)
			{
				unlockedCount = 0;
				List<CustomPartInfo> customParts = WPFMonoBehaviour.gameData.m_customParts;
				for (int i = 0; i < customParts.Count; i++)
				{
					if (customParts[i] != null && customParts[i].PartList != null && customParts[i].PartList.Count != 0)
					{
						for (int j = 0; j < customParts[i].PartList.Count; j++)
						{
							if (CustomizationManager.IsPartUnlocked(customParts[i].PartList[j]) && (!useTier || (useTier && customParts[i].PartList[j].m_partTier == tier)))
							{
								unlockedCount++;
							}
						}
					}
				}
			}
			if (!useTier)
			{
				CustomizationManager.cachedUnlockedPartCount = unlockedCount;
			}
			return unlockedCount;
		}

		public static int GetTotalPartCountForTier(BasePart.PartTier tier)
		{
			int tierPartCount = CustomizationManager.cachedPartTierCount[(int)tier];
			if (tierPartCount < 0)
			{
				tierPartCount = CustomizationManager.GetAllTierParts(tier, CustomizationManager.PartFlags.None).Count;
			}
			return tierPartCount;
		}

		public static List<BasePart> GetAllTierParts(BasePart.PartTier tier, PartFlags flags = CustomizationManager.PartFlags.None)
		{
			List<BasePart> parts = new List<BasePart>();
			if (tier == BasePart.PartTier.Regular)
			{
				for (int i = 0; i < WPFMonoBehaviour.gameData.m_parts.Count; i++)
				{
					if (flags == CustomizationManager.PartFlags.None)
					{
						parts.Add(WPFMonoBehaviour.gameData.m_parts[i].GetComponent<BasePart>());
					}
				}
			}
			else
			{
				List<CustomPartInfo> customParts = WPFMonoBehaviour.gameData.m_customParts;
				for (int j = 0; j < customParts.Count; j++)
				{
					if (customParts[j] != null && customParts[j].PartList != null && customParts[j].PartList.Count != 0)
					{
						for (int k = 0; k < customParts[j].PartList.Count; k++)
						{
							if (customParts[j].PartList[k].m_partTier == tier && CustomizationManager.HasPartFlags(customParts[j].PartList[k], flags))
							{
								parts.Add(customParts[j].PartList[k]);
							}
						}
					}
				}
			}
			return parts;
		}

		public static List<BasePart> GetCustomParts(ResourceId part, BasePart.PartTier tier, bool onlyLocked = false)
		{
			List<BasePart> parts = new List<BasePart>();
			List<CustomPartInfo> customParts = WPFMonoBehaviour.gameData.m_customParts;
			for (int i = 0; i < customParts.Count; i++)
			{
				if (customParts[i].Id == part)
				{
					for (int j = 0; j < customParts[i].PartList.Count; j++)
					{
						if (customParts[i].PartList[j].m_partTier == tier)
						{
							if (onlyLocked && !CustomizationManager.IsPartUnlocked(customParts[i].PartList[j]))
							{
								parts.Add(customParts[i].PartList[j]);
							}
							else if (!onlyLocked)
							{
								parts.Add(customParts[i].PartList[j]);
							}
						}
					}
					break;
				}
			}
			return parts;
		}

		public static List<BasePart> GetCustomParts(ResourceId part, bool onlyLocked = false)
		{
			List<BasePart> parts = new List<BasePart>();
			List<CustomPartInfo> customParts = WPFMonoBehaviour.gameData.m_customParts;
			for (int i = 0; i < customParts.Count; i++)
			{
				if (customParts[i].Id == part)
				{
					for (int j = 0; j < customParts[i].PartList.Count; j++)
					{
						if (onlyLocked && !CustomizationManager.IsPartUnlocked(customParts[i].PartList[j]))
						{
							parts.Add(customParts[i].PartList[j]);
						}
						else if (!onlyLocked)
						{
							parts.Add(customParts[i].PartList[j]);
						}
					}
					break;
				}
			}
			return parts;
		}

		public static int CustomizationCount(BasePart.PartTier tier, PartFlags flags = CustomizationManager.PartFlags.None)
		{
			int count = 0;
			List<CustomPartInfo> customParts = WPFMonoBehaviour.gameData.m_customParts;
			for (int i = 0; i < customParts.Count; i++)
			{
				if (customParts[i] != null && customParts[i].PartList != null && customParts[i].PartList.Count != 0)
				{
					for (int j = 0; j < customParts[i].PartList.Count; j++)
					{
						if (customParts[i].PartList[j].m_partTier == tier && CustomizationManager.HasPartFlags(customParts[i].PartList[j], flags))
						{
							count++;
						}
					}
				}
			}
			return count;
		}

		public static BasePart GetRandomLootCrateRewardPartFromTier(BasePart.PartTier tier, bool onlyLocked = false)
		{
			BasePart predefinedPart;
			if (!Singleton<PredefinedRewards>.Instance.AllRewardsGiven && Singleton<PredefinedRewards>.Instance.GetReward(tier, out predefinedPart))
			{
				return predefinedPart;
			}
			List<BasePart> allTierParts = CustomizationManager.GetAllTierParts(tier, (!onlyLocked) ? CustomizationManager.PartFlags.None : CustomizationManager.PartFlags.Locked);
			if (allTierParts.Count == 0)
			{
				return null;
			}
			int index = UnityEngine.Random.Range(0, allTierParts.Count);
			int startIndex = index;
			while (!allTierParts[index].lootCrateReward)
			{
				index++;
				if (index >= allTierParts.Count)
				{
					index = 0;
				}
				if (startIndex == index)
				{
					return null;
				}
			}
			return allTierParts[index];
		}

		public static BasePart GetRandomCraftablePartFromTier(BasePart.PartTier tier, bool onlyLocked = false)
		{
			BasePart predefinedPart;
			if (!Singleton<PredefinedRewards>.Instance.AllRewardsGiven && Singleton<PredefinedRewards>.Instance.GetReward(tier, out predefinedPart))
			{
				return predefinedPart;
			}
			List<BasePart> allTierParts = CustomizationManager.GetAllTierParts(tier, (!onlyLocked) ? CustomizationManager.PartFlags.None : CustomizationManager.PartFlags.Locked);
			if (allTierParts.Count == 0)
			{
				return null;
			}
			int index = UnityEngine.Random.Range(0, allTierParts.Count);
			int startIndex = index;
			while (!allTierParts[index].craftable)
			{
				index++;
				if (index >= allTierParts.Count)
				{
					index = 0;
				}
				if (startIndex == index)
				{
					return null;
				}
			}
			return allTierParts[index];
		}

		public static BasePart GetRandomPartFromTier(BasePart.PartTier tier, bool onlyLocked = false)
		{
			List<BasePart> allTierParts = CustomizationManager.GetAllTierParts(tier, (!onlyLocked) ? CustomizationManager.PartFlags.None : CustomizationManager.PartFlags.Locked);
			if (allTierParts.Count == 0)
			{
				return null;
			}
			int index = UnityEngine.Random.Range(0, allTierParts.Count);
			return allTierParts[index];
		}

		public static void SetLastUsedPartIndex(ResourceId part, int index)
		{
			UserSettings.SetInt(SettingsKeys.LastUsedCustomPart(LegacyPartIds.SaveName(part)), index);
		}

		public static int GetLastUsedPartIndex(ResourceId part)
		{
			return UserSettings.GetInt(SettingsKeys.LastUsedCustomPart(LegacyPartIds.SaveName(part)), 0);
		}

		// The key of an enum value, for MAX, which has no ID: the save
		// operation trace of the part samples reads it for every enum value.
		public static int GetLastUsedPartIndex(BasePart.PartType partType)
		{
			return UserSettings.GetInt(SettingsKeys.LastUsedCustomPart(LegacyPartIds.SaveName(partType)), 0);
		}

		public static Action<BasePart> OnPartUnlocked;

		// Without a domain reload, put back what the type initializer set.
		[UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			CustomizationManager.cachedUnlockedPartCount = -1;
		}

		private static int cachedUnlockedPartCount = -1;

		private static int[] cachedPartTierCount = new int[]
		{
			-1,
			-1,
			-1,
			-1
		};

		[Flags]
		public enum PartFlags
		{
			None = 0,
			Locked = 1,
			Craftable = 2,
			Rewardable = 4
		}
	}
}
