using System;
using System.Collections;
using UnityEngine;

public class SecureJsonManager
{
	public SecureJsonManager(string newFileName)
	{
		this.fileName = newFileName;
	}

	public void Initialize(Action<string> onDataLoaded)
	{
        string rawAppConfig = Resources.Load<TextAsset>("rawAppConfig").text;
        IDictionary config = MiniJSON.jsonDecode(rawAppConfig) as IDictionary;
        string key = this.fileName;
        if (config.Contains(key))
        {
            if (onDataLoaded != null)
            {
                onDataLoaded(MiniJSON.jsonEncode(config[key]));
            }
        }
    }

	protected string fileName;
}
