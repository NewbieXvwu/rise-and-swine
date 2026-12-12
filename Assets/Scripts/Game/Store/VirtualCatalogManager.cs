using System;
using System.Collections.Generic;
using System.Text;
using RiseAndSwine.Core;
using RiseAndSwine.Online;

namespace RiseAndSwine.Store
{
	public class VirtualCatalogManager : Singleton<VirtualCatalogManager>
	{
		// The debug print indents each dictionary level by this many spaces.
		private const int IndentWidth = 3;

		// Without a domain reload, put back what the type initializer set.
		[UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			VirtualCatalogManager.onVirtualProductListParsed = null;
		}

		public static event Action onVirtualProductListParsed;

		public bool HasCatalog
		{
			get
			{
				return hasCatalog;
			}
		}

		private void Awake()
		{
			SetAsPersistant();
			hasCatalog = false;
			secureJson = new SecureJsonManager("virtualcatalog");
			secureJson.Initialize(new Action<object>(OnDataLoaded));
		}

		private void OnDataLoaded(object rawData)
		{
			virtualCatalogDictionary = new Dictionary<string, VirtualProductInfo>();
			Dictionary<string, object> data = JsonValue.ToDictionary(rawData);
			if (data != null)
			{
				if (data.ContainsKey("catalog"))
				{
					List<object> catalog = data["catalog"] as List<object>;
					foreach (object obj in catalog)
					{
						Dictionary<string, object> product = obj as Dictionary<string, object>;
						if (product.ContainsKey("productID"))
						{
							string key = (string)product["productID"];
							if (!virtualCatalogDictionary.ContainsKey(key))
							{
								VirtualProductInfo value = new VirtualProductInfo(product);
								virtualCatalogDictionary.Add(key, value);
							}
						}
					}
					hasCatalog = true;
					if (VirtualCatalogManager.onVirtualProductListParsed != null)
					{
						VirtualCatalogManager.onVirtualProductListParsed();
					}
				}
			}
		}

		public int GetProductPrice(ShopProduct itemType)
		{
			string catalogId = ShopManager.GetCatalogId(itemType);
			if (string.IsNullOrEmpty(catalogId))
			{
				return -1;
			}
			if (virtualCatalogDictionary != null && virtualCatalogDictionary.ContainsKey(catalogId))
			{
				return virtualCatalogDictionary[catalogId].price;
			}
			return -1;
		}

		public string GetProductLocalizationKey(ShopProduct itemType)
		{
			string catalogId = ShopManager.GetCatalogId(itemType);
			if (string.IsNullOrEmpty(catalogId))
			{
				return string.Empty;
			}
			if (virtualCatalogDictionary != null && virtualCatalogDictionary.ContainsKey(catalogId))
			{
				return virtualCatalogDictionary[catalogId].localizationKey;
			}
			return string.Empty;
		}

		public int GetProductPrice(string id)
		{
			if (virtualCatalogDictionary != null && virtualCatalogDictionary.ContainsKey(id))
			{
				return virtualCatalogDictionary[id].price;
			}
			return -1;
		}

		public Dictionary<string, string> GetProductRewards(ShopProduct itemType)
		{
			string catalogId = ShopManager.GetCatalogId(itemType);
			if (string.IsNullOrEmpty(catalogId))
			{
				return null;
			}
			if (virtualCatalogDictionary != null && virtualCatalogDictionary.ContainsKey(catalogId))
			{
				return virtualCatalogDictionary[catalogId].rewards;
			}
			return null;
		}

		public int GetCustomRewardValue(string itemName, string customKey)
		{
			Dictionary<string, string> productRewards = GetProductRewards(itemName);
			int result;
			// -1 when the product has no such reward.
			if (productRewards != null && productRewards.TryGetValue(customKey, out string reward) && int.TryParse(reward, out result))
			{
				return result;
			}
			return -1;
		}

		public int GetProductRewardCount(ShopProduct itemType)
		{
			Dictionary<string, string> productRewards = GetProductRewards(itemType);
			if (productRewards == null)
			{
				return 0;
			}
			return productRewards.Count;
		}

		public ShopBundleItem[] GetProductRewardsAsBundleItems(ShopProduct itemType)
		{
			Dictionary<string, string> productRewards = GetProductRewards(itemType);
			List<ShopBundleItem> list = new List<ShopBundleItem>();
			if (productRewards == null)
			{
				return list.ToArray();
			}
			foreach (KeyValuePair<string, string> pair in productRewards)
			{
				if (Enum.IsDefined(typeof(ShopBundleItem.BundleItemType), pair.Key))
				{
					ShopBundleItem.BundleItemType type = (ShopBundleItem.BundleItemType)Enum.Parse(typeof(ShopBundleItem.BundleItemType), pair.Key);
					int count = int.Parse(pair.Value);
					list.Add(new ShopBundleItem(type, count));
				}
			}
			return list.ToArray();
		}

		public Dictionary<string, string> GetProductRewards(string id)
		{
			if (virtualCatalogDictionary != null && virtualCatalogDictionary.ContainsKey(id))
			{
				return virtualCatalogDictionary[id].rewards;
			}
			return null;
		}

		private void PrintDictionary(Dictionary<string, object> hash, int indentation, ref StringBuilder contents)
		{
			foreach (KeyValuePair<string, object> pair in hash)
			{
				if (indentation > 0)
				{
					contents.Append(' ', indentation * IndentWidth);
				}
				contents.Append(pair.Key + " : ");
				if (pair.Value is Dictionary<string, object>)
				{
					contents.Append('\n');
					PrintDictionary((Dictionary<string, object>)pair.Value, indentation + 1, ref contents);
				}
				else if (pair.Value is List<object>)
				{
					contents.Append('\n');
					foreach (object obj in (List<object>)pair.Value)
					{
						if (obj is Dictionary<string, object>)
						{
							PrintDictionary((Dictionary<string, object>)obj, indentation + 1, ref contents);
						}
						contents.Append('\n');
					}
				}
				else
				{
					contents.Append(pair.Value.ToString());
					contents.Append('\n');
				}
			}
		}

		private Dictionary<string, VirtualProductInfo> virtualCatalogDictionary;

		private bool hasCatalog;

		private SecureJsonManager secureJson;
	}
}
