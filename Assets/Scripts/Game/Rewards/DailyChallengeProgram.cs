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
			m_specialDays = new Dictionary<DateTime, LootCrateType[]>();
			m_defaultProgram = new Dictionary<DayOfWeek, LootCrateType[]>();
			m_specialDaysJson = new SecureJsonManager("specialdays");
			m_defaultProgramJson = new SecureJsonManager("defaultdailyprogram");
			m_specialDaysJson.Initialize(new Action<object>(OnSpecialDaysLoaded));
			m_defaultProgramJson.Initialize(new Action<object>(OnDefaultProgramLoaded));
		}

		public bool Initialized
		{
			get
			{
				return m_specialDaysInitialized && m_defaultProgramInitialized;
			}
		}

		private void OnSpecialDaysLoaded(object data)
		{
			m_specialDaysInitialized = LoadSpecialDays(data);
		}

		private void OnDefaultProgramLoaded(object data)
		{
			m_defaultProgramInitialized = LoadDefaultProgram(data);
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
				m_specialDays = new Dictionary<DateTime, LootCrateType[]>();
				foreach (KeyValuePair<string, object> dayEntry in data)
				{
					DateTime key = new DateTime(long.Parse(dayEntry.Key));
					List<object> crateValues = dayEntry.Value as List<object>;
					LootCrateType[] crateTypes = new LootCrateType[crateValues.Count];
					for (int i = 0; i < crateValues.Count; i++)
					{
						crateTypes[i] = (LootCrateType)Convert.ChangeType(crateValues[i], typeof(int));
					}
					m_specialDays.Add(key, crateTypes);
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
				m_defaultProgram = new Dictionary<DayOfWeek, LootCrateType[]>();
				foreach (KeyValuePair<string, object> dayEntry in data)
				{
					DayOfWeek key = (DayOfWeek)int.Parse(dayEntry.Key);
					List<object> crateValues = dayEntry.Value as List<object>;
					LootCrateType[] crateTypes = new LootCrateType[crateValues.Count];
					for (int i = 0; i < crateValues.Count; i++)
					{
						crateTypes[i] = (LootCrateType)Convert.ChangeType(crateValues[i], typeof(int));
					}
					m_defaultProgram.Add(key, crateTypes);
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
			if (m_specialDays.ContainsKey(date) && index >= 0 && index < m_specialDays[date].Length)
			{
				return m_specialDays[date][index];
			}
			if (m_defaultProgram.ContainsKey(date.DayOfWeek) && index >= 0 && index < m_defaultProgram[date.DayOfWeek].Length)
			{
				return m_defaultProgram[date.DayOfWeek][index];
			}
			return LootCrateType.Wood;
		}

		private SecureJsonManager m_specialDaysJson;

		private SecureJsonManager m_defaultProgramJson;

		private Dictionary<DateTime, LootCrateType[]> m_specialDays;

		private Dictionary<DayOfWeek, LootCrateType[]> m_defaultProgram;

		private bool m_specialDaysInitialized;

		private bool m_defaultProgramInitialized;
	}
}
