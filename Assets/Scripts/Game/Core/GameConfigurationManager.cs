using System;
using System.Collections.Generic;
using RiseAndSwine.Online;

namespace RiseAndSwine.Core
{
	/// <summary>Loads the game configuration (gameconfiguration) at startup and answers its values by table and key. HasData stays false until the file has been read.</summary>
	public class GameConfigurationManager : Singleton<GameConfigurationManager>
	{
		public bool HasData
		{
			get
			{
				return hasData;
			}
		}

		private void Awake()
		{
			SetAsPersistant();
			hasData = false;
			secureJson = new SecureJsonManager("gameconfiguration");
			secureJson.Initialize(new Action<object>(OnDataLoaded));
		}

		private void OnDestroy()
		{
			secureJson = null;
			config = null;
		}

		private void OnDataLoaded(object rawData)
		{
			config = new Dictionary<string, ConfigData>();
			Dictionary<string, object> data = JsonValue.ToDictionary(rawData);
			foreach (KeyValuePair<string, object> pair in data)
			{
				try
				{
					config.Add(pair.Key, new ConfigData(pair.Key, pair.Value as Dictionary<string, object>));
				}
				catch
				{
				}
			}
			hasData = true;
			if (OnHasData != null)
			{
				OnHasData();
			}
		}

		public Dictionary<string, string> GetValues(string itemKey)
		{
			if (config != null && config.ContainsKey(itemKey))
			{
				return config[itemKey].ToDictionary();
			}
			return null;
		}

		public T GetValue<T>(string itemKey, string valueKey)
		{
			if (config != null && config.ContainsKey(itemKey) && config[itemKey].HasKey(valueKey))
			{
				Type typeFromHandle = typeof(T);
				string text = config[itemKey][valueKey];
				if (typeFromHandle == typeof(int))
				{
					int intValue;
					if (int.TryParse(text, out intValue))
					{
						return (T)((object)Convert.ChangeType(intValue, typeof(T)));
					}
				}
				else if (typeFromHandle == typeof(string))
				{
					return (T)((object)Convert.ChangeType(text, typeof(T)));
				}
				else if (typeFromHandle == typeof(float))
				{
					float floatValue;
					if (float.TryParse(text, out floatValue))
					{
						return (T)((object)Convert.ChangeType(floatValue, typeof(T)));
					}
				}
				else if (typeFromHandle == typeof(bool))
				{
					if (text.ToLower() == "true")
					{
						return (T)((object)Convert.ChangeType(true, typeof(T)));
					}
					return default(T);
				}
			}
			return default(T);
		}

		public ConfigData GetConfig(string itemKey)
		{
			ConfigData configData;
			// A missing key is null: optional sections are checked with HasConfig first, and the rest of the callers decide.
			if (config != null && config.TryGetValue(itemKey, out configData))
			{
				return configData;
			}
			return null;
		}

		public bool HasValue(string itemKey, string valueKey)
		{
			return config != null && config.ContainsKey(itemKey) && config[itemKey].HasKey(valueKey);
		}

		public bool HasConfig(string itemKey)
		{
			return config != null && config.ContainsKey(itemKey);
		}

		public Action OnHasData;

		private Dictionary<string, ConfigData> config;

		private SecureJsonManager secureJson;

		private bool hasData;
	}
}
