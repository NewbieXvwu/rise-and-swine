using System;
using System.Collections.Generic;
using System.IO;

public class DailyChallengeProgram
{
	public DailyChallengeProgram()
	{
		this.specialDays = new Dictionary<DateTime, LootCrateType[]>();
		this.defaultProgram = new Dictionary<DayOfWeek, LootCrateType[]>();
		this.specialDaysJson = new SecureJsonManager("specialdays");
		this.defaultProgramJson = new SecureJsonManager("defaultdailyprogram");
		this.specialDaysJson.Initialize(new Action<string>(this.OnSpecialDaysLoaded));
		this.defaultProgramJson.Initialize(new Action<string>(this.OnDefaultProgramLoaded));
	}

	public bool Initialized
	{
		get
		{
			return this.specialDaysInitialized && this.defaultProgramInitialized;
		}
	}

	private void OnSpecialDaysLoaded(string data)
	{
		this.specialDaysInitialized = this.LoadSpecialDays(data);
	}

	private void OnDefaultProgramLoaded(string data)
	{
		this.defaultProgramInitialized = this.LoadDefaultProgram(data);
	}

	private bool LoadSpecialDays(string rawData)
	{
		if (string.IsNullOrEmpty(rawData))
		{
			return true;
		}
		Dictionary<string, object> data;
		if (this.DecodeJson(rawData, out data))
		{
			this.specialDays = new Dictionary<DateTime, LootCrateType[]>();
			foreach (KeyValuePair<string, object> pair in data)
			{
				DateTime key = new DateTime(long.Parse(pair.Key));
				List<object> values = pair.Value as List<object>;
				LootCrateType[] array = new LootCrateType[values.Count];
				for (int i = 0; i < values.Count; i++)
				{
					array[i] = (LootCrateType)Convert.ChangeType(values[i], typeof(int));
				}
				this.specialDays.Add(key, array);
			}
			return true;
		}
		return false;
	}

	private bool LoadDefaultProgram(string rawData)
	{
		Dictionary<string, object> data;
		if (this.DecodeJson(rawData, out data))
		{
			this.defaultProgram = new Dictionary<DayOfWeek, LootCrateType[]>();
			foreach (KeyValuePair<string, object> pair in data)
			{
				DayOfWeek key = (DayOfWeek)int.Parse(pair.Key);
				List<object> values = pair.Value as List<object>;
				LootCrateType[] array = new LootCrateType[values.Count];
				for (int i = 0; i < values.Count; i++)
				{
					array[i] = (LootCrateType)Convert.ChangeType(values[i], typeof(int));
				}
				this.defaultProgram.Add(key, array);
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
		if (this.specialDays.ContainsKey(date) && index >= 0 && index < this.specialDays[date].Length)
		{
			return this.specialDays[date][index];
		}
		if (this.defaultProgram.ContainsKey(date.DayOfWeek) && index >= 0 && index < this.defaultProgram[date.DayOfWeek].Length)
		{
			return this.defaultProgram[date.DayOfWeek][index];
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
