using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Store
{
	public class VirtualProductInfo
	{
		public VirtualProductInfo(string newProductID, string newLocalizationKey, CurrencyType newCurrencyType, int newPrice, Dictionary<string, string> newRewards)
		{
			productID = newProductID;
			localizationKey = newLocalizationKey;
			currencyType = newCurrencyType;
			price = newPrice;
			rewards = newRewards;
		}

		public VirtualProductInfo(Dictionary<string, object> hash)
		{
			productID = (string)GetValue(hash, "productID");
			localizationKey = (string)GetValue(hash, "localizationKey");
			price = int.Parse((string)GetValue(hash, "price"));
			rewards = ToRewards(GetValue(hash, "rewards"));
			string currencyName = (string)GetValue(hash, "currencyType");
			if (Enum.IsDefined(typeof(CurrencyType), currencyName))
			{
				currencyType = (CurrencyType)Enum.Parse(typeof(CurrencyType), currencyName);
			}
		}

		public Dictionary<string, object> ToDictionary()
		{
			return new Dictionary<string, object>
			{
				{
					"productID",
					productID
				},
				{
					"localizationKey",
					localizationKey
				},
				{
					"currencyType",
					currencyType.ToString()
				},
				{
					"price",
					price.ToString()
				},
				{
					"rewards",
					rewards
				}
			};
		}

		private static object GetValue(Dictionary<string, object> data, string key)
		{
			object value;
			if (!data.TryGetValue(key, out value))
			{
				Debug.LogError("VirtualProductInfo: no '" + key + "' field");
				return null;
			}
			return value;
		}

		private static Dictionary<string, string> ToRewards(object value)
		{
			IDictionary source = value as IDictionary;
			if (source == null)
			{
				return null;
			}
			Dictionary<string, string> rewards = new Dictionary<string, string>(source.Count);
			foreach (DictionaryEntry entry in source)
			{
				// The old Hashtable cast values to string only where a reward was used, so an
				// unused non-string value must not stop the whole catalog from loading.
				rewards.Add((string)entry.Key, entry.Value as string);
			}
			return rewards;
		}

		public override string ToString()
		{
			return string.Format(string.Concat(new string[]
			{
				"[VirtualProductInfo] ",
				productID,
				", ",
				localizationKey,
				", ",
				currencyType.ToString(),
				", ",
				price.ToString()
			}), new object[0]);
		}

		public string productID;

		public string localizationKey;

		public CurrencyType currencyType;

		public int price;

		public Dictionary<string, string> rewards;

		public enum RewardType
		{
			Magnet,
			Turbo,
			Glue,
			Nightvision,
			Blueprint
		}
	}
}
