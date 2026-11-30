using System;
using UnityEngine;

public class SecureJsonManager
{
	public SecureJsonManager(string newFileName)
	{
		fileName = newFileName;
	}

	public void Initialize(Action<object> onDataLoaded)
	{
		string rawAppConfig = Resources.Load<TextAsset>("rawAppConfig").text;
		object section = AppConfigJson.ReadSection(rawAppConfig, fileName);
		if (section != null && onDataLoaded != null)
		{
			onDataLoaded(section);
		}
	}

	protected string fileName;
}
