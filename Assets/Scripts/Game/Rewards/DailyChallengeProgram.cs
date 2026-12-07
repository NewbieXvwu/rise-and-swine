using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Online;

namespace RiseAndSwine.Rewards
{
	public class DailyChallengeProgram
	{
		public DailyChallengeProgram()
		{
			specialDays = new Dictionary<DateTime, LootCrateType[]>();
			defaultProgram = new Dictionary<DayOfWeek, LootCrateType[]>();
			specialDaysJson = new SecureJsonManager("specialdays");
			defaultProgramJson = new SecureJsonManager("defaultdailyprogram");
			specialDaysJson.Initialize(new Action<object>(OnSpecialDaysLoaded));
			defaultProgramJson.Initialize(new Action<object>(OnDefaultProgramLoaded));
		}

		public bool Initialized
		{
			get
			{
				return specialDaysInitialized && defaultProgramInitialized;
			}
		}

		private void OnSpecialDaysLoaded(object data)
		{
			specialDaysInitialized = LoadSpecialDays(data);
		}

		private void OnDefaultProgramLoaded(object data)
		{
			defaultProgramInitialized = LoadDefaultProgram(data);
		}

		private bool LoadSpecialDays(object rawData)
		{
			if (rawData == null)
			{
				return true;
			}
			Dictionary<string, object> data;
			if (DecodeJson(rawData, out data))
			{
				specialDays = new Dictionary<DateTime, LootCrateType[]>();
				foreach (KeyValuePair<string, object> dayEntry in data)
				{
					DateTime key = new DateTime(long.Parse(dayEntry.Key));
					List<object> crateValues = dayEntry.Value as List<object>;
					LootCrateType[] crateTypes = new LootCrateType[crateValues.Count];
					for (int i = 0; i < crateValues.Count; i++)
					{
						crateTypes[i] = (LootCrateType)Convert.ChangeType(crateValues[i], typeof(int));
					}
					specialDays.Add(key, crateTypes);
				}
				return true;
			}
			return false;
		}

		private bool LoadDefaultProgram(object rawData)
		{
			if (rawData == null)
			{
				return true;
			}
			Dictionary<string, object> data;
			if (DecodeJson(rawData, out data))
			{
				defaultProgram = new Dictionary<DayOfWeek, LootCrateType[]>();
				foreach (KeyValuePair<string, object> dayEntry in data)
				{
					DayOfWeek key = (DayOfWeek)int.Parse(dayEntry.Key);
					List<object> crateValues = dayEntry.Value as List<object>;
					LootCrateType[] crateTypes = new LootCrateType[crateValues.Count];
					for (int i = 0; i < crateValues.Count; i++)
					{
						crateTypes[i] = (LootCrateType)Convert.ChangeType(crateValues[i], typeof(int));
					}
					defaultProgram.Add(key, crateTypes);
				}
				return true;
			}
			return false;
		}

		private bool DecodeJson(object rawData, out Dictionary<string, object> data)
		{
			bool decoded;
			try
			{
				data = JsonValue.ToDictionary(rawData);
				decoded = true;
			}
			catch
			{
				data = null;
				decoded = false;
			}
			return decoded;
		}

		public LootCrateType GetLootCrateType(DateTime date, int index)
		{
			if (specialDays.ContainsKey(date) && index >= 0 && index < specialDays[date].Length)
			{
				return specialDays[date][index];
			}
			if (defaultProgram.ContainsKey(date.DayOfWeek) && index >= 0 && index < defaultProgram[date.DayOfWeek].Length)
			{
				return defaultProgram[date.DayOfWeek][index];
			}
			return LootCrateType.Wood;
		}

		private SecureJsonManager specialDaysJson;

		private SecureJsonManager defaultProgramJson;

		private Dictionary<DateTime, LootCrateType[]> specialDays;

		private Dictionary<DayOfWeek, LootCrateType[]> defaultProgram;

		private bool specialDaysInitialized;

		private bool defaultProgramInitialized;
	}
}
