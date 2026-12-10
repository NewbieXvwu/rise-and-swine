using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;

namespace RiseAndSwine.Store
{
	public static class AlienCustomizationManager
	{
		private const int Price = 3000;

		static AlienCustomizationManager()
		{
			if (Singleton<GameConfigurationManager>.Instance.HasData)
			{
				Initialize();
			}
			else
			{
				GameConfigurationManager configManager = Singleton<GameConfigurationManager>.Instance;
				Delegate dataHandler = configManager.OnHasData;
				configManager.OnHasData = (Action)Delegate.Combine(dataHandler, new Action(Initialize));
			}
		}

		public static bool Initialized
		{
			get
			{
				return s_initialized;
			}
		}

		public static bool HasCraftableItems
		{
			get
			{
				return UnlockablesLeft() > 0;
			}
		}

		private static void Initialize()
		{
			if (s_initialized)
			{
				return;
			}
			s_unlockOrder = new List<BasePart>();
			ConfigData craftOrderConfig = Singleton<GameConfigurationManager>.Instance.GetConfig("alien_part_craft_order");
			List<BasePart> allTierParts = CustomizationManager.GetAllTierParts(BasePart.PartTier.Legendary, CustomizationManager.PartFlags.Craftable);
			if (craftOrderConfig == null)
			{
				return;
			}
			for (int i = 0; i < craftOrderConfig.Count; i++)
			{
				string key = i.ToString();
				if (craftOrderConfig.HasKey(key))
				{
					string partName = craftOrderConfig[key];
					for (int j = 0; j < allTierParts.Count; j++)
					{
						if (allTierParts[j].name == partName)
						{
							s_unlockOrder.Add(allTierParts[j]);
							break;
						}
					}
				}
			}
			s_initialized = true;
		}

		public static bool GetNextUnlockable(out BasePart part)
		{
			part = null;
			if (!s_initialized)
			{
				return false;
			}
			for (int i = 0; i < s_unlockOrder.Count; i++)
			{
				if (!CustomizationManager.IsPartUnlocked(s_unlockOrder[i]))
				{
					part = s_unlockOrder[i];
					break;
				}
			}
			return part != null;
		}

		public static int UnlockablesLeft()
		{
			int unlockableCount = 0;
			if (!s_initialized)
			{
				return 0;
			}
			for (int i = 0; i < s_unlockOrder.Count; i++)
			{
				if (!CustomizationManager.IsPartUnlocked(s_unlockOrder[i]))
				{
					unlockableCount++;
				}
			}
			return unlockableCount;
		}

		public static int GetPrice()
		{
			return Price;
		}

		private static bool s_initialized;

		private static List<BasePart> s_unlockOrder;
	}
}
