using System;
using System.Collections;
using System.Collections.Generic;

public class VirtualProductInfo
{
	public VirtualProductInfo(string newProductID, string newLocalizationKey, IapManager.CurrencyType newCurrencyType, int newPrice, Dictionary<string, string> newRewards)
	{
		this.productID = newProductID;
		this.localizationKey = newLocalizationKey;
		this.currencyType = newCurrencyType;
		this.price = newPrice;
		this.rewards = newRewards;
	}

	public VirtualProductInfo(Dictionary<string, object> hash)
	{
		this.productID = (string)GetValue(hash, "productID");
		this.localizationKey = (string)GetValue(hash, "localizationKey");
		this.price = int.Parse((string)GetValue(hash, "price"));
		this.rewards = ToRewards(GetValue(hash, "rewards"));
		string currencyName = (string)GetValue(hash, "currencyType");
		if (Enum.IsDefined(typeof(IapManager.CurrencyType), currencyName))
		{
			this.currencyType = (IapManager.CurrencyType)Enum.Parse(typeof(IapManager.CurrencyType), currencyName);
		}
	}

	public Dictionary<string, object> ToDictionary()
	{
		return new Dictionary<string, object>
		{
			{
				"productID",
				this.productID
			},
			{
				"localizationKey",
				this.localizationKey
			},
			{
				"currencyType",
				this.currencyType.ToString()
			},
			{
				"price",
				this.price.ToString()
			},
			{
				"rewards",
				this.rewards
			}
		};
	}

	private static object GetValue(Dictionary<string, object> data, string key)
	{
		object value;
		return data.TryGetValue(key, out value) ? value : null;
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
			this.productID,
			", ",
			this.localizationKey,
			", ",
			this.currencyType.ToString(),
			", ",
			this.price.ToString()
		}), new object[0]);
	}

	public string productID;

	public string localizationKey;

	public IapManager.CurrencyType currencyType;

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
