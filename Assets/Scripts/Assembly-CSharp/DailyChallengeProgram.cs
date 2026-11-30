using System;
using System.Collections.Generic;
using System.IO;

public class DailyChallengeProgram
{
	public DailyChallengeProgram()
	{
		specialDays = new Dictionary<DateTime, LootCrateType[]>();
		defaultProgram = new Dictionary<DayOfWeek, LootCrateType[]>();
		specialDaysJson = new SecureJsonManager("specialdays");
		defaultProgramJson = new SecureJsonManager("defaultdailyprogram");
		specialDaysJson.Initialize(new Action<string>(OnSpecialDaysLoaded));
		defaultProgramJson.Initialize(new Action<string>(OnDefaultProgramLoaded));
	}

	public bool Initialized
	{
		get
		{
			return specialDaysInitialized && defaultProgramInitialized;
		}
	}

	private void OnSpecialDaysLoaded(string data)
	{
		specialDaysInitialized = LoadSpecialDays(data);
	}

	private void OnDefaultProgramLoaded(string data)
	{
		defaultProgramInitialized = LoadDefaultProgram(data);
	}

	private bool LoadSpecialDays(string rawData)
	{
		if (string.IsNullOrEmpty(rawData))
		{
			return true;
		}
		Dictionary<string, object> data;
		if (DecodeJson(rawData, out data))
		{
			specialDays = new Dictionary<DateTime, LootCrateType[]>();
			foreach (KeyValuePair<string, object> pair in data)
			{
				DateTime key = new DateTime(long.Parse(pair.Key));
				List<object> values = pair.Value as List<object>;
				LootCrateType[] array = new LootCrateType[values.Count];
				for (int i = 0; i < values.Count; i++)
				{
					array[i] = (LootCrateType)Convert.ChangeType(values[i], typeof(int));
				}
				specialDays.Add(key, array);
			}
			return true;
		}
		return false;
	}

	private bool LoadDefaultProgram(string rawData)
	{
		Dictionary<string, object> data;
		if (DecodeJson(rawData, out data))
		{
			defaultProgram = new Dictionary<DayOfWeek, LootCrateType[]>();
			foreach (KeyValuePair<string, object> pair in data)
			{
				DayOfWeek key = (DayOfWeek)int.Parse(pair.Key);
				List<object> values = pair.Value as List<object>;
				LootCrateType[] array = new LootCrateType[values.Count];
				for (int i = 0; i < values.Count; i++)
				{
					array[i] = (LootCrateType)Convert.ChangeType(values[i], typeof(int));
				}
				defaultProgram.Add(key, array);
			}
			return true;
		}
		return false;
	}

	private bool DecodeJson(string rawData, out Dictionary<string, object> data)
	{
		bool result;
		try
		{
			data = JsonValue.DecodeObject(rawData);
			result = true;
		}
		catch
		{
			data = null;
			result = false;
		}
		return result;
	}

	private bool LoadData(string path, out Dictionary<string, object> data)
	{
		if (!File.Exists(path))
		{
			data = null;
			return false;
		}
		StreamReader streamReader = null;
		bool result;
		try
		{
			streamReader = new StreamReader(path);
			string json = streamReader.ReadToEnd();
			data = JsonValue.DecodeObject(json);
			result = true;
		}
		catch
		{
			data = null;
			result = false;
		}
		finally
		{
			if (streamReader != null)
			{
				streamReader.Dispose();
			}
		}
		return result;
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

	private const string SPECIAL_DAYS_JSON = "specialdays.json";

	private const string DEFAULT_PROGRAM_JSON = "defaultdailyprogram.json";

	private SecureJsonManager specialDaysJson;

	private SecureJsonManager defaultProgramJson;

	private Dictionary<DateTime, LootCrateType[]> specialDays;

	private Dictionary<DayOfWeek, LootCrateType[]> defaultProgram;

	private bool specialDaysInitialized;

	private bool defaultProgramInitialized;
}
