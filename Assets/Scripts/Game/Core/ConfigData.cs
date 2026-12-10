using System;
using System.Collections.Generic;

namespace RiseAndSwine.Core
{
	/// <summary>One table of the game configuration: string values by key.</summary>
	public class ConfigData
	{
		public ConfigData(string configId)
		{
			this.configId = configId;
			keys = new List<string>();
			values = new List<string>();
		}

		public ConfigData(string configId, Dictionary<string, object> data)
		{
			this.configId = configId;
			keys = new List<string>();
			values = new List<string>();
			foreach (KeyValuePair<string, object> pair in data)
			{
				keys.Add(pair.Key);
				values.Add((string)pair.Value);
			}
		}

		public string ConfigID
		{
			get
			{
				return configId;
			}
			set
			{
				configId = value;
			}
		}

		public int Count
		{
			get
			{
				return keys.Count;
			}
		}

		public string[] Keys
		{
			get
			{
				return keys.ToArray();
			}
		}

		public string[] Values
		{
			get
			{
				return values.ToArray();
			}
		}

		public string this[string key]
		{
			get
			{
				if (keys.Contains(key))
				{
					return values[keys.IndexOf(key)];
				}
				throw new KeyNotFoundException("Key not found");
			}
			set
			{
				if (keys.Contains(key))
				{
					values[keys.IndexOf(key)] = value;
					return;
				}
				throw new KeyNotFoundException("Key not found");
			}
		}

		public bool HasKey(string key)
		{
			return keys != null && keys.Contains(key);
		}

		public void AddValue(string key, string value)
		{
			if (keys.Contains(key))
			{
				throw new ArgumentException("Key already exists");
			}
			keys.Add(key);
			values.Add(value);
		}

		public void RemoveValue(string key)
		{
			if (!keys.Contains(key))
			{
				throw new KeyNotFoundException("Key not found");
			}
			int index = keys.IndexOf(key);
			keys.RemoveAt(index);
			values.RemoveAt(index);
		}

		public void ReplaceKey(string oldKey, string newKey)
		{
			if (keys.Contains(oldKey))
			{
				keys[keys.IndexOf(oldKey)] = newKey;
			}
		}

		public Dictionary<string, string> ToDictionary()
		{
			Dictionary<string, string> dictionary = new Dictionary<string, string>(keys.Count);
			for (int i = 0; i < keys.Count; i++)
			{
				dictionary.Add(keys[i], values[i]);
			}
			return dictionary;
		}

		private string configId;

		private List<string> keys;

		private List<string> values;
	}
}
