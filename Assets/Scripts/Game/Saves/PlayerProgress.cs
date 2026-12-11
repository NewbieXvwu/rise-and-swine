using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Rewards;

namespace RiseAndSwine.Saves
{
	/// <summary>The player's level and experience, including experience earned but not yet counted (PendingExperience).</summary>
	public class PlayerProgress : Singleton<PlayerProgress>
	{
		public bool Initialized { get; private set; }

		public int Level { get; private set; }

		public int Experience { get; private set; }

		public int PendingExperience { get; private set; }

		public int MaxLevel { get; private set; }

		public bool LevelUpPending
		{
			get
			{
				return PendingExperience >= 0;
			}
		}

		public int ExperienceToNextLevel
		{
			get
			{
				if (experienceTable == null)
				{
					return Experience;
				}
				if (experienceTable.ContainsKey(Level + 1))
				{
					return experienceTable[Level + 1];
				}
				if (experienceTable.ContainsKey(MaxLevel))
				{
					return experienceTable[MaxLevel];
				}
				return Experience;
			}
		}

		private void Awake()
		{
			SetAsPersistant();
			LoadData();
			EventManager.Connect(this, new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
		}

		private void OnPlayerChanged(PlayerChangedEvent data)
		{
			LoadData();
		}

		private void Start()
		{
			if (Singleton<GameConfigurationManager>.Instance.HasData)
			{
				UpdateExperienceTable();
			}
			else
			{
				GameConfigurationManager configurationManager = Singleton<GameConfigurationManager>.Instance;
				configurationManager.OnHasData += new Action(UpdateExperienceTable);
			}
		}

		public void Initialize(int level, int experience, int pendingExperience)
		{
			Level = level;
			Experience = experience;
			PendingExperience = pendingExperience;
			SaveData();
			UpdateExperienceTable();
			FirePlayerProgressEvent();
		}

		// The fixture reloads GameProgress between attempts; this resident
		// singleton must read the fresh values too, or XP from one attempt is
		// written into the next attempt's Progress.dat.
		internal void ReloadForReplay()
		{
			LoadData();
		}

		private void LoadData()
		{
			PendingExperience = GameProgress.GetInt(ProgressKeys.PlayerPendingExperience, -1, GameProgress.Location.Local, null);
			Experience = GameProgress.GetInt(ProgressKeys.PlayerExperience, 0, GameProgress.Location.Local, null);
			Level = GameProgress.GetInt(ProgressKeys.PlayerLevel, 1, GameProgress.Location.Local, null);
			FirePlayerProgressEvent();
		}

		private void SaveData()
		{
			GameProgress.SetInt(ProgressKeys.PlayerLevel, Level, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.PlayerExperience, Experience, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.PlayerPendingExperience, PendingExperience, GameProgress.Location.Local);
		}

		private void UpdateExperienceTable()
		{
			GameConfigurationManager configurationManager = Singleton<GameConfigurationManager>.Instance;
			configurationManager.OnHasData -= new Action(UpdateExperienceTable);
			ConfigData experienceTableConfig = Singleton<GameConfigurationManager>.Instance.GetConfig("player_experience_table");
			if (experienceTableConfig == null || experienceTableConfig.Count == 0)
			{
				return;
			}
			MaxLevel = 0;
			experienceTable = new Dictionary<int, int>();
			for (int i = 0; i < experienceTableConfig.Count; i++)
			{
				int levelNumber;
				int requiredExperience;
				if (int.TryParse(experienceTableConfig.Keys[i], out levelNumber) && int.TryParse(experienceTableConfig.Values[i], out requiredExperience))
				{
					if (!experienceTable.ContainsKey(levelNumber))
					{
						experienceTable.Add(levelNumber, requiredExperience);
					}
					if (levelNumber > MaxLevel)
					{
						MaxLevel = levelNumber;
					}
				}
			}
			if (PlayerProgress.pendingExperienceTypes != null && PlayerProgress.pendingExperienceTypes.Count > 0)
			{
				foreach (KeyValuePair<ExperienceType, int> pendingExperienceEntry in PlayerProgress.pendingExperienceTypes)
				{
					for (int j = 0; j < pendingExperienceEntry.Value; j++)
					{
						AddExperience(pendingExperienceEntry.Key);
					}
				}
			}
			FirePlayerProgressEvent();
		}

		public void FirePlayerProgressEvent()
		{
			AddExperience(PlayerProgress.ExperienceType.UnknownSource);
		}

		public int AddExperience(ExperienceType experienceType)
		{
			int gainedExperience = ExperienceCount(experienceType);
			AddExperience(gainedExperience);
			SendFlurryExperienceGained(gainedExperience, experienceType);
			return gainedExperience;
		}

		public int AddExperience(ExperienceType[] experienceType)
		{
			int totalExperience = 0;
			for (int i = 0; i < experienceType.Length; i++)
			{
				totalExperience += AddExperience(experienceType[i]);
			}
			return totalExperience;
		}

		private int ExperienceCount(ExperienceType experienceType)
		{
			int experienceAmount = 0;
			if (experienceType == PlayerProgress.ExperienceType.UnknownSource)
			{
				return experienceAmount;
			}
			if (Singleton<GameConfigurationManager>.Instance.HasData && Singleton<GameConfigurationManager>.Instance.HasConfig("player_experience_types"))
			{
				string key = experienceType.ToString();
				ConfigData experienceTypesConfig = Singleton<GameConfigurationManager>.Instance.GetConfig("player_experience_types");
				int configuredAmount;
				if (experienceTypesConfig.HasKey(key) && int.TryParse(experienceTypesConfig[key], out configuredAmount))
				{
					experienceAmount = configuredAmount;
				}
			}
			if (Singleton<DoubleRewardManager>.IsInstantiated() && Singleton<DoubleRewardManager>.Instance.HasDoubleReward)
			{
				return experienceAmount * 2;
			}
			return experienceAmount;
		}

		public void CheckLevelUp()
		{
			if (LevelUpPending)
			{
				int pendingExperience = PendingExperience;
				PendingExperience = -1;
				Level++;
				EventManager.Send(new LevelUpEvent(Level));
				AddExperience(pendingExperience);
				SendFlurryLevelUpGained();
			}
		}

		private void AddExperience(int amount)
		{
			int experienceToNextLevel = ExperienceToNextLevel;
			if (LevelUpPending)
			{
				PendingExperience += amount;
			}
			else
			{
				Experience += amount;
				if (experienceTable != null && Experience >= experienceToNextLevel)
				{
					PendingExperience = Experience - experienceToNextLevel;
					Experience = 0;
				}
			}
			SaveData();
			int displayedExperience = Experience;
			if (LevelUpPending)
			{
				displayedExperience = experienceToNextLevel;
			}
			EventManager.Send(new PlayerProgressEvent(Level, displayedExperience, experienceToNextLevel, PendingExperience));
		}

		public static void AddPendingExperience(Dictionary<ExperienceType, int> experiences)
		{
			if (PlayerProgress.pendingExperienceTypes == null)
			{
				PlayerProgress.pendingExperienceTypes = new Dictionary<ExperienceType, int>();
			}
			foreach (KeyValuePair<ExperienceType, int> pendingExperienceEntry in experiences)
			{
				if (pendingExperienceEntry.Value > 0)
				{
					if (PlayerProgress.pendingExperienceTypes.ContainsKey(pendingExperienceEntry.Key))
					{
						Dictionary<ExperienceType, int> existingExperiences = PlayerProgress.pendingExperienceTypes;
						ExperienceType experienceType = pendingExperienceEntry.Key;
						existingExperiences[experienceType] = existingExperiences[experienceType] + pendingExperienceEntry.Value;
					}
					else
					{
						PlayerProgress.pendingExperienceTypes.Add(pendingExperienceEntry.Key, pendingExperienceEntry.Value);
					}
				}
			}
		}

		private void SendFlurryExperienceGained(int amount, ExperienceType typeOfGain)
		{
		}

		private void SendFlurryLevelUpGained()
		{
		}

		private Dictionary<int, int> experienceTable;

		public const string EXPERIENCE_KEY = "player_experience";

		public const string PENDING_EXPERIENCE_KEY = "player_pending_experience";

		public const string LEVEL_KEY = "player_level";

		// Without a domain reload, put back what the type initializer set.
		[UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			PlayerProgress.pendingExperienceTypes = null;
		}

		private static Dictionary<ExperienceType, int> pendingExperienceTypes;

		/// <summary>Where experience comes from. The save and the app config use the member names and numbers: never rename or renumber.</summary>
		[Flags]
		public enum ExperienceType
		{
			UnknownSource = -1,
			LevelComplete1Star = 0,
			LevelComplete2Star = 1,
			LevelComplete3Star = 2,
			JokerLevelComplete1Star = 3,
			JokerLevelComplete2Star = 4,
			JokerLevelComplete3Star = 5,
			StarBoxCollectedSandbox = 6,
			PartBoxCollectedSandbox = 7,
			KingBurp = 8,
			HiddenSkullFound = 9,
			AllHiddenSkullsFound = 10,
			HiddenStatueFound = 11,
			AllHiddenStatuesFound = 12,
			CommonPartCrafted = 13,
			RarePartCrafted = 14,
			EpicPartCrafted = 15,
			NewCommonPartViewed = 16,
			NewRarePartViewed = 17,
			NewEpicPartViewed = 18,
			EveryplayVideoShared = 19,
			WinCakeRace = 20,
			LoseCakeRace = 21,
			DailyLootCrateCollected1st = 22,
			DailyLootCrateCollected2nd = 23,
			DailyLootCrateCollected3rd = 24,
			LegendaryPartCrafted = 25,
			NewLegendaryPartViewed = 26
		}
	}
}
