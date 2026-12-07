using System;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Online
{
	public class SecureJsonManager
	{
		public SecureJsonManager(string newFileName)
		{
			fileName = newFileName;
		}

		public void Initialize(Action<object> onDataLoaded)
		{
			string rawAppConfig = Resources.Load<TextAsset>("rawAppConfig").text;
			if (AppConfigJson.TryReadSection(rawAppConfig, fileName, out object section) && onDataLoaded != null)
			{
				onDataLoaded(section);
			}
		}

		protected string fileName;
	}
}
