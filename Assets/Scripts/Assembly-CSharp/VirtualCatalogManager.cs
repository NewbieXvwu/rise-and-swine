using System;
using System.Collections.Generic;
using System.Text;

public class VirtualCatalogManager : Singleton<VirtualCatalogManager>
{
    public static event Action onVirtualProductListParsed;

    public bool HasCatalog
    {
        get
        {
            return this.hasCatalog;
        }
    }

    private void Awake()
    {
        base.SetAsPersistant();
        this.hasCatalog = false;
        this.secureJson = new SecureJsonManager("virtualcatalog");
        this.secureJson.Initialize(new Action<string>(this.OnDataLoaded));
    }

    private void OnDataLoaded(string rawData)
    {
        this.virtualCatalogDictionary = new Dictionary<string, VirtualProductInfo>();
        Dictionary<string, object> data = JsonValue.DecodeObject(rawData);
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
                        if (!this.virtualCatalogDictionary.ContainsKey(key))
                        {
                            VirtualProductInfo value = new VirtualProductInfo(product);
                            this.virtualCatalogDictionary.Add(key, value);
                        }
                    }
                }
                this.hasCatalog = true;
                if (VirtualCatalogManager.onVirtualProductListParsed != null)
                {
                    VirtualCatalogManager.onVirtualProductListParsed();
                }
            }
        }
    }

    public int GetProductPrice(IapManager.InAppPurchaseItemType itemType)
    {
        string productIdByItem = Singleton<IapManager>.Instance.GetProductIdByItem(itemType);
        if (string.IsNullOrEmpty(productIdByItem))
        {
            return -1;
        }
        string key = productIdByItem.Substring(productIdByItem.LastIndexOf(".") + 1);
        if (this.virtualCatalogDictionary != null && this.virtualCatalogDictionary.ContainsKey(key))
        {
            return this.virtualCatalogDictionary[key].price;
        }
        return -1;
    }

    public string GetProductLocalizationKey(IapManager.InAppPurchaseItemType itemType)
    {
        string text = Singleton<IapManager>.Instance.GetProductIdByItem(itemType);
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }
        text = text.Substring(text.LastIndexOf(".") + 1);
        if (this.virtualCatalogDictionary != null && this.virtualCatalogDictionary.ContainsKey(text))
        {
            return this.virtualCatalogDictionary[text].localizationKey;
        }
        return string.Empty;
    }

    public int GetProductPrice(string id)
    {
        if (this.virtualCatalogDictionary != null && this.virtualCatalogDictionary.ContainsKey(id))
        {
            return this.virtualCatalogDictionary[id].price;
        }
        return -1;
    }

    public Dictionary<string, string> GetProductRewards(IapManager.InAppPurchaseItemType itemType)
    {
        string productIdByItem = Singleton<IapManager>.Instance.GetProductIdByItem(itemType);
        if (string.IsNullOrEmpty(productIdByItem))
        {
            return null;
        }
        string key = productIdByItem.Substring(productIdByItem.LastIndexOf(".") + 1);
        if (this.virtualCatalogDictionary != null && this.virtualCatalogDictionary.ContainsKey(key))
        {
            return this.virtualCatalogDictionary[key].rewards;
        }
        return null;
    }

    public int GetCustomRewardValue(string itemName, string customKey)
    {
        Dictionary<string, string> productRewards = this.GetProductRewards(itemName);
        int result;
        if (productRewards != null && productRewards.TryGetValue(customKey, out string reward) && int.TryParse(reward, out result))
        {
            return result;
        }
        return -1;
    }

    public int GetProductRewardCount(IapManager.InAppPurchaseItemType itemType)
    {
        Dictionary<string, string> productRewards = this.GetProductRewards(itemType);
        if (productRewards == null)
        {
            return 0;
        }
        return productRewards.Count;
    }

    public IapManager.BundleItem[] GetProductRewardsAsBundleItems(IapManager.InAppPurchaseItemType itemType)
    {
        Dictionary<string, string> productRewards = this.GetProductRewards(itemType);
        List<IapManager.BundleItem> list = new List<IapManager.BundleItem>();
        foreach (KeyValuePair<string, string> pair in productRewards)
        {
            if (Enum.IsDefined(typeof(IapManager.BundleItem.BundleItemType), pair.Key))
            {
                IapManager.BundleItem.BundleItemType type = (IapManager.BundleItem.BundleItemType)Enum.Parse(typeof(IapManager.BundleItem.BundleItemType), pair.Key);
                int count = int.Parse(pair.Value);
                list.Add(new IapManager.BundleItem(type, count));
            }
        }
        return list.ToArray();
    }

    public Dictionary<string, string> GetProductRewards(string id)
    {
        if (this.virtualCatalogDictionary != null && this.virtualCatalogDictionary.ContainsKey(id))
        {
            return this.virtualCatalogDictionary[id].rewards;
        }
        return null;
    }

    private void PrintDictionary(Dictionary<string, object> hash, int indentation, ref StringBuilder contents)
    {
        foreach (KeyValuePair<string, object> pair in hash)
        {
            if (indentation > 0)
            {
                contents.Append(' ', indentation * 3);
            }
            contents.Append(pair.Key + " : ");
            if (pair.Value is Dictionary<string, object>)
            {
                contents.Append('\n');
                this.PrintDictionary((Dictionary<string, object>)pair.Value, indentation + 1, ref contents);
            }
            else if (pair.Value is List<object>)
            {
                contents.Append('\n');
                foreach (object obj in (List<object>)pair.Value)
                {
                    if (obj is Dictionary<string, object>)
                    {
                        this.PrintDictionary((Dictionary<string, object>)obj, indentation + 1, ref contents);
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
